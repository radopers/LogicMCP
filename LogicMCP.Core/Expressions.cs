using System.Numerics;
using LogicMCP.Language;
namespace LogicMCP.Core;

public sealed partial class Compiler
{
    static Signal Select(Signal signal, Expr index, Scope scope)
    {
        int i = Index(index, scope);
        if (i >= signal.Shape[0]) throw index.Token.Error($"Index {i} exceeds {signal.Shape[0] - 1}.");
        return signal.Element(i);
    }

    static Value Literal(BigInteger n, Token at)
    {
        if (n < 0) throw at.Error("A word literal cannot be negative.");
        int min = Math.Max(1, Budget.Bound(n.GetBitLength()));
        return new([min], true, w =>
        {
            var bits = new int[Budget.Bound(w)];
            var bytes = n.ToByteArray(true);
            for (int i = 0; i < min; i++) bits[i] = (bytes[i / 8] >> (i % 8)) & 1;
            return Signal.Word(bits);
        });
    }

    Value Expression(Expr e, Scope scope)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        budget.Tick();
        var at = e.Token;
        Value Arg(int i) => Expression(e.Args[i], scope);
        switch (e.Kind)
        {
            case Kind.Literal: return Literal(e.Number(), at);
            case Kind.Name:
                if (scope.Size(e.Text) is int n) return Literal(n, at);
                return Value.Fixed(scope.Lookup(e.Text)?.Get() ?? throw at.Error("Unknown signal " + e.Text));
            case Kind.Array: return ArrayExpression(e, scope);
            case Kind.Member:
                var root = e.Args[0];
                string suffix = "";
                while (root.Kind == Kind.Index)
                {
                    suffix = $"[{Index(root.Args[1], scope)}]" + suffix;
                    root = root.Args[0];
                }
                string key = root.Text + suffix;
                if (!scope.Children.TryGetValue(key, out var site)) throw at.Error($"No instance {key}.");
                return Value.Fixed(site.Get()[at.Text]);
            case Kind.Index: return Value.Fixed(Select(Arg(0).Resolve(at), e.Args[1], scope));
            case Kind.Slice:
                var signal = Arg(0).Resolve(at);
                int hi = Index(e.Args[1], scope), lo = Index(e.Args[2], scope);
                if (signal.Shape.Length != 1 || hi >= signal.Width || hi < lo) throw at.Error("Invalid word slice.");
                return Value.Fixed(signal.Slice(hi, lo));
            case Kind.Call when e.Text == "const": return Literal(Static(e.Args[0], scope), at);
            case Kind.Call when design.Cells.ContainsKey(e.Text):
                var outputs = Call(at, [], e.Args, scope, scope.Root + ".$anon" + anonymous++);
                return Value.Fixed(outputs.Values.Single());
        }

        Value a = Arg(0);
        if (e.Text is "any" or "all" or "parity")
        {
            if (a.Shape.Length > 1 && !(a.Shape.Length == 2 && a.Width == 1))
                throw at.Error("A reduction needs a word or a one-dimensional array of bits.");
            var op = e.Text switch { "all" => Op.And, "any" => Op.Or, _ => Op.Xor };
            var bits = a.Resolve(at).Bits;
            int result = bits[0];
            for (int i = 1; i < bits.Length; i++) result = graph.Put(op, result, bits[i]);
            return Value.Fixed(Signal.Word(result));
        }
        if (a.Shape.Length != 1) throw at.Error("Expected a word operand.");
        if (e.Text == "zext")
        {
            int w = Budget.Bound(Index(e.Args[1], scope, true));
            if (w < a.Width) throw at.Error("zext cannot narrow a word.");
            int[] extended = new int[w];
            a.Resolve(at).Bits.CopyTo(extended, 0);
            return Value.Fixed(Signal.Word(extended));
        }
        if (e.Text is "rotl" or "rotr" or "shl" or "shr" or "!")
        {
            int k = e.Text == "!" ? 0 : Index(e.Args[1], scope);
            return new(a.Shape, a.Flexible, w => ops.Apply(e.Text, a.Resolve(at, w), null, k));
        }
        Value b = Arg(1);
        if (b.Shape.Length != 1) throw at.Error("Expected a word operand.");
        if (e.Text == "cat")
        {
            Budget.Bound(a.Width + b.Width);
            return Value.Fixed(Signal.Word([.. b.Resolve(at).Bits, .. a.Resolve(at).Bits]));
        }
        var (width, flexible) = Value.Common([a, b], at);
        if (e.Text is "==" or "!=" or "<=" or ">=" or "<" or ">")
            return Value.Fixed(ops.Compare(e.Text, a.Resolve(at, width), b.Resolve(at, width)));
        return new([width], flexible, w => ops.Apply(e.Text, a.Resolve(at, w), b.Resolve(at, w), 0));
    }

    Value ArrayExpression(Expr e, Scope scope)
    {
        List<Value> values = [];
        void Expand(int depth, Scope s)
        {
            if (depth == e.Ranges!.Length)
            {
                foreach (var item in e.Args) values.Add(Expression(item, s));
                return;
            }
            if (depth > 96) throw new LimitException("expansion");
            var range = e.Ranges[depth];
            foreach (int i in Indices(range, s))
            {
                var child = new Scope(s.Path, s);
                child.Sizes.Add(range.Index.Text, i);
                Expand(depth + 1, child);
            }
        }
        Expand(0, scope);
        if (values.Count == 0) throw e.Token.Error("Empty comprehension.");
        int[] outer = values[0].Shape[..^1];
        foreach (var item in values)
            if (!item.Shape.AsSpan(0, item.Shape.Length - 1).SequenceEqual(outer))
                throw e.Token.Error("Ragged array.");
        var (width, flexible) = Value.Common(values, e.Token);
        return new([values.Count, .. outer, width], flexible, w =>
        {
            int[] shape = [values.Count, .. outer, w];
            int[] bits = new int[Signal.Size(shape)];
            int offset = 0;
            foreach (var item in values)
            {
                var part = item.Resolve(e.Token, w);
                part.Bits.CopyTo(bits, offset);
                offset += part.Bits.Length;
            }
            return new(shape, bits);
        });
    }
}
