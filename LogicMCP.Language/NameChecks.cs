namespace LogicMCP.Language;

// Check declarations and calls even in unused library cells and empty loops.
// Concrete index, width and driver checks belong to the compiler.
internal sealed class NameChecks(Design design, Budget budget)
{
    readonly Dictionary<string, List<string>> calls = [];
    readonly Dictionary<string, Use> instances = [];
    readonly HashSet<string> inputs = [];
    List<string> edges = [];
    public static void Validate(Design design, Budget budget)
    {
        var check = new NameChecks(design, budget);
        if (!design.Cells.TryGetValue(design.Top.Text, out var top))
            throw new UnknownTopException(design.Top);
        if (top.Parameters.Length != design.Parameters.Length)
            throw design.Top.Error($"TOP '{design.Top.Text}' expects {top.Parameters.Length} parameters but received {design.Parameters.Length}.");
        foreach (var cell in design.Cells.Values) check.CellNames(cell);
        HashSet<string> visiting = [], done = [];
        void Visit(string name)
        {
            if (!visiting.Add(name)) throw design.Cells[name].Name.Error("Recursive cell call involving " + name);
            if (visiting.Count > 96) throw new LimitException("expansion");
            if (done.Add(name)) foreach (var child in check.calls[name]) Visit(child);
            visiting.Remove(name);
        }
        foreach (string name in design.Cells.Keys) Visit(name);
    }

    static void Declare(HashSet<string> names, Token token)
    {
        if (!names.Add(token.Text)) throw token.Error($"Duplicate or shadowed name '{token.Text}'.");
    }
    void CellNames(Cell c)
    {
        edges = calls[c.Name.Text] = [];
        instances.Clear();
        inputs.Clear();
        HashSet<string> names = [];
        foreach (Token t in c.Parameters) Declare(names, t);
        foreach (var p in c.Inputs.Concat(c.Outputs))
            foreach (var d in p.Dimensions) Check(d, names);
        foreach (var p in c.Inputs.Concat(c.Outputs)) Declare(names, p.Name);
        foreach (var p in c.Inputs) inputs.Add(p.Name.Text);
        void Sites(Statement[] body, string[] indices)
        {
            foreach (var s in body)
            {
                if (s is Loop loop) Sites(loop.Body, [.. indices, loop.Name.Text]);
                if (s is not Use use) continue;
                Declare(names, use.Name);
                if (use.Instance.Dimensions.Any(e => e.Kind != Kind.Name) ||
                    !indices.SequenceEqual(use.Instance.Dimensions.Select(e => e.Text)))
                    throw use.Name.Error("A USE site needs exactly the enclosing indices in order.");
                instances.Add(use.Name.Text, use);
                Call(use.Cell, use.Arguments.Length, use.Parameters.Length, false);
            }
        }
        Sites(c.Body, []);
        Block(c.Body, names);
    }

    void Block(Statement[] body, HashSet<string> names)
    {
        foreach (var w in body.OfType<Wire>()) Declare(names, w.Name);
        foreach (var e in body.OfType<Equation>())
            if (e.Target.Dimensions.Length == 0) names.Add(e.Name.Text);
        foreach (var s in body)
        {
            switch (s)
            {
                case Wire w:
                    foreach (var d in w.Port.Dimensions) Check(d, names);
                    break;
                case Equation e:
                    if (!names.Contains(e.Name.Text) || inputs.Contains(e.Name.Text) || instances.ContainsKey(e.Name.Text))
                        throw e.Name.Error("Expected a writable signal. Declare indexed destinations with WIRE.");
                    foreach (var d in e.Target.Dimensions) Check(d, names);
                    Check(e.Value, names);
                    break;
                case Loop l:
                    var local = new HashSet<string>(names);
                    AddRange(l.Range, local);
                    Block(l.Body, local);
                    break;
                case Use u:
                    foreach (var e1 in u.Parameters.Concat(u.Arguments)) Check(e1, names);
                    break;
            }
        }
    }

    void Call(Token t, int count, int sizes, bool inline)
    {
        if (!design.Cells.TryGetValue(t.Text, out var c)) throw t.Error("Unknown cell " + t.Text);
        if (c.Inputs.Length != count || (sizes != 0 && sizes != c.Parameters.Length))
            throw t.Error($"Wrong number of arguments to {t.Text}.");
        if (inline && c.Outputs.Length != 1) throw t.Error("Use a named USE for multiple outputs.");
        edges.Add(t.Text);
    }
    void AddRange(RangeSpec r, HashSet<string> names)
    {
        Check(r.Low, names);
        Check(r.High, names);
        Declare(names, r.Index);
    }
    void Check(Expr e, HashSet<string> names)
    {
        budget.Tick();
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        if (e.Kind == Kind.Name && !names.Contains(e.Text)) throw e.Token.Error("Unknown name " + e.Text);
        if (e.Kind == Kind.Call && !Parser.Builtins.Contains(e.Text)) Call(e.Token, e.Args.Length, 0, true);
        if (e.Kind == Kind.Member)
        {
            var site = e.Args[0];
            while (site.Kind == Kind.Index) site = site.Args[0];
            if (site.Kind != Kind.Name || !instances.TryGetValue(site.Text, out var use) ||
                !design.Cells[use.Cell.Text].Outputs.Any(o => o.Name.Text == e.Text))
                throw e.Token.Error("Expected a named instance and one of its outputs.");
        }
        if (e.Ranges is { Length: > 0 })
        {
            names = new(names);
            foreach (var r in e.Ranges) AddRange(r, names);
        }
        foreach (var a in e.Args) Check(a, names);
    }
}
