using System.Numerics;
using LogicMCP.Language;
namespace LogicMCP.Core;

/// <summary>Elaborate one TOP into a hierarchical name table and a shared bit graph.</summary>
public sealed partial class Compiler
{
    readonly Design design;
    readonly Graph graph;
    readonly Operations ops;
    readonly Budget budget;
    readonly Queue<Action> work = [];
    int anonymous;

    Compiler(Design design, Budget budget)
    {
        this.design = design;
        this.budget = budget;
        graph = new(budget);
        ops = new(graph);
    }
    public static Network Compile(string source, IEnumerable<string>? libraries = null, Budget? budget = null)
    {
        budget ??= new();
        var d = Parser.Parse(source, libraries ?? [], budget);
        var compiler = new Compiler(d, budget);
        int[] sizes = d.Parameters.Select(p => Index(p, new Scope(""))).ToArray();
        compiler.Instantiate(d.Cells[d.Top.Text], sizes, d.Top.Text, null, true);
        while (compiler.work.TryDequeue(out var action))
        {
            budget.Tick();
            action();
        }
        return compiler.graph.Finish(d.Top.Text);
    }

    // Deferred references permit forward declarations. A recursive *shape*
    // dependency needs WIRE. Ordinary bit dependencies are checked much later.
    sealed class Deferred<T>(Token at, Func<T> factory) where T : class
    {
        T? value;
        bool busy;
        public T Get()
        {
            if (value != null) return value;
            if (busy) throw at.Error($"Circular inference of {at.Text}. Specify WIRE or explicit cell parameters.");
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            busy = true;
            return value = factory();
        }
    }
    sealed class Scope(string path, Scope? parent = null)
    {
        public readonly string Path = path;
        public readonly Scope? Parent = parent;
        public readonly Dictionary<string, int> Sizes = [];
        public readonly Dictionary<string, Deferred<Signal>> Signals = [];
        public readonly Dictionary<string, Deferred<Dictionary<string, Signal>>> Children = parent?.Children ?? [];
        public readonly string Root = parent?.Root ?? path;
        public int? Size(string key) => Sizes.TryGetValue(key, out int v) ? v : Parent?.Size(key);
        public Deferred<Signal>? Lookup(string key) => Signals.GetValueOrDefault(key) ?? Parent?.Lookup(key);
    }

    static BigInteger Static(Expr e, Scope scope)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        if (e.Kind == Kind.Name) return scope.Size(e.Text) ?? throw e.Token.Error("Expected a static parameter or loop index.");
        if (e.Kind == Kind.Literal) return e.Number();
        BigInteger a = Static(e.Args[0], scope);
        if (e.Text == "clog2") return a >= 1 ? (a - 1).GetBitLength() : throw e.Token.Error("clog2 requires a positive argument.");
        BigInteger b = Static(e.Args[1], scope);
        BigInteger n = e.Text switch { "+" => a + b, "-" => a - b, "*" => a * b, _ => throw e.Token.Error("Invalid size expression.") };
        if (n.GetBitLength() > 65536) throw new LimitException("expansion");
        return n;
    }
    static int Index(Expr e, Scope s, bool positive = false)
    {
        var n = Static(e, s);
        if (n < (positive ? 1 : 0)) throw e.Token.Error(positive ? "Dimension must be positive." : "Negative size, index or shift.");
        return n > int.MaxValue ? throw new LimitException("expansion") : (int)n;
    }
    static int[] Shape(Port port, Scope scope) => port.Dimensions.Length == 0 ? [1] :
        port.Dimensions.Select(x => Index(x, scope, true)).ToArray();

    IEnumerable<int> Indices(RangeSpec range, Scope scope)
    {
        var low = Static(range.Low, scope);
        var high = Static(range.High, scope);
        if (high < low) yield break;
        if (low < int.MinValue || high > int.MaxValue || high - low >= 2_000_000) throw new LimitException("expansion");
        for (long i = (long)low; i <= (long)high; i++)
        {
            budget.Tick();
            yield return (int)i;
        }
    }

    void Publish(Scope s, Token name, Signal value)
    {
        if (!s.Path.Contains(".$anon")) graph.Paths.Add(s.Path + "." + name.Text, value);
    }
    Signal Declare(Scope scope, Port port, bool input = false)
    {
        var t = port.Name;
        var pin = graph.Pins(Shape(port, scope), t, scope.Path + "." + t.Text, input);
        scope.Signals.Add(t.Text, new(t, () => pin));
        Publish(scope, t, pin);
        return pin;
    }
    Dictionary<string, Signal> Instantiate(Cell cell, int[] sizes, string path, Func<Value[]>? arguments, bool top = false)
    {
        budget.Tick();
        var scope = new Scope(path);
        for (int i = 0; i < sizes.Length; i++) scope.Sizes.Add(cell.Parameters[i].Text, sizes[i]);
        var ins = cell.Inputs.Select(p => Declare(scope, p, top)).ToArray();
        var outs = new Dictionary<string, Signal>();
        foreach (var port in cell.Outputs) outs.Add(port.Name.Text, Declare(scope, port));
        if (top)
        {
            for (int i = 0; i < ins.Length; i++) graph.Inputs.Add(cell.Inputs[i].Name.Text, ins[i]);
            foreach (var pair in outs) graph.Outputs.Add(pair.Key, pair.Value);
        }
        // Publish outputs before connecting inputs so a feedback path through
        // a child can be judged bit by bit, even if the equations run backwards.
        work.Enqueue(() =>
        {
            try
            {
                if (arguments != null)
                {
                    var args = arguments();
                    for (int i = 0; i < ins.Length; i++)
                    {
                        var at = cell.Inputs[i].Name;
                        graph.Drive(ins[i], args[i].Resolve(at, ins[i].Width), at);
                    }
                }
                Collect(scope, cell.Body);
            }
            catch (NetworkException error) { error.Instance ??= path; throw; }
        });
        return outs;
    }

    Dictionary<string, Signal> Call(Token name, Expr[] parameters, Expr[] arguments, Scope scope, string path)
    {
        var cell = design.Cells[name.Text];
        Value[]? values = null;
        Value[] Args() => values ??= arguments.Select(arg => Expression(arg, scope)).ToArray();
        int[] sizes = parameters.Select(p => Index(p, scope)).ToArray();
        if (sizes.Length == 0 && cell.Parameters.Length > 0)
        {
            var args = Args();
            sizes = cell.Parameters.Select(p => Infer(p, cell, args, name)).ToArray();
        }
        return Instantiate(cell, sizes, path, Args);
    }

    static int Infer(Token parameter, Cell cell, Value[] args, Token site)
    {
        List<Value> matches = [];
        for (int i = 0; i < args.Length; i++)
        {
            var dims = cell.Inputs[i].Dimensions;
            var arg = args[i];
            if (Math.Max(1, dims.Length) != arg.Shape.Length) throw site.Error("Array rank mismatch.");
            for (int j = 0; j < dims.Length; j++)
            {
                if (dims[j].Kind != Kind.Name || dims[j].Text != parameter.Text) continue;
                matches.Add(j == dims.Length - 1 ? arg : new([arg.Shape[j]], false, _ => throw new InvalidOperationException()));
            }
        }
        if (matches.Count == 0) throw site.Error($"Cannot infer {parameter.Text}. Supply explicit parameters with USE.");
        return Value.Common(matches, site).Width;
    }

    void Collect(Scope scope, Statement[] body)
    {
        foreach (var wire in body.OfType<Wire>()) Declare(scope, wire.Port);
        HashSet<Equation> inferred = new(ReferenceEqualityComparer.Instance);
        foreach (var eq in body.OfType<Equation>())
        {
            var name = eq.Name;
            if (scope.Size(name.Text) != null) throw name.Error("Cannot drive a static name.");
            if (eq.Target.Dimensions.Length != 0 || scope.Lookup(name.Text) != null) continue;
            inferred.Add(eq);
            scope.Signals.Add(name.Text, new(name, () =>
            {
                Signal value = Expression(eq.Value, scope).Resolve(name);
                var dest = graph.Pins(value.Shape, name, scope.Path + "." + name.Text);
                graph.Drive(dest, value, name);
                Publish(scope, name, dest);
                return dest;
            }));
        }
        int loopId = 0;
        foreach (var statement in body)
        {
            budget.Tick();
            if (statement is Loop loop)
            {
                foreach (int i in Indices(loop.Range, scope))
                {
                    var inner = new Scope($"{scope.Path}.$for{loopId}[{i}]", scope);
                    inner.Sizes.Add(loop.Name.Text, i);
                    Collect(inner, loop.Body);
                }
                loopId++;
            }
            if (statement is Use use)
            {
                var id = use.Name.Text + string.Concat(use.Instance.Dimensions.Select(x => $"[{Static(x, scope)}]"));
                var site = new Deferred<Dictionary<string, Signal>>(use.Name, () =>
                    Call(use.Cell, use.Parameters, use.Arguments, scope, scope.Root + "." + id));
                if (!scope.Children.TryAdd(id, site)) throw use.Name.Error("Duplicate instance " + id);
                work.Enqueue(() => site.Get());
            }
            if (statement is Equation eq)
            {
                work.Enqueue(() =>
                {
                    try
                    {
                        var dest = scope.Lookup(eq.Name.Text)?.Get() ?? throw eq.Name.Error("Missing WIRE.");
                        if (inferred.Contains(eq)) return;
                        foreach (var index in eq.Target.Dimensions) dest = Select(dest, index, scope);
                        graph.Drive(dest, Expression(eq.Value, scope).Resolve(eq.Name, dest.Width), eq.Name);
                    }
                    catch (NetworkException error) { error.Instance ??= scope.Path; throw; }
                });
            }
        }
    }
}
