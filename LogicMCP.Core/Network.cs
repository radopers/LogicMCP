using LogicMCP.Language;
namespace LogicMCP.Core;

// Bit zero is always least significant. Shapes [2,3,8] lay out six consecutive
// bytes, last array index varying fastest. Views reuse the underlying node IDs.
public sealed record Signal(int[] Shape, int[] Bits)
{
    public int Width => Shape[^1];
    public static Signal Word(params int[] bits) => new([bits.Length], bits);
    public static int Size(int[] shape)
    {
        int n = 1;
        foreach (int d in shape) n = Budget.Bound((long)n * d);
        return n;
    }
    public Signal Element(int index)
    {
        if ((uint)index >= Shape[0]) throw new ArgumentOutOfRangeException(nameof(index));
        int length = Bits.Length / Shape[0];
        return new(Shape.Length == 1 ? [1] : Shape[1..], Bits.AsSpan(index * length, length).ToArray());
    }
    public Signal Slice(int hi, int lo)
    {
        if (Shape.Length != 1 || lo < 0 || hi < lo || hi >= Width) throw new ArgumentOutOfRangeException(nameof(hi));
        return Word(Bits[lo..(hi + 1)]);
    }
}

public enum Op : byte { Zero, One, Input, Wire, Not, And, Or, Xor }
public readonly record struct Gate(Op Op, int A = 0, int B = 0);

public sealed class Network
{
    public required string Top { get; init; }
    public required Dictionary<string, Signal> Inputs { get; init; }
    public required Dictionary<string, Signal> Outputs { get; init; }
    public required Dictionary<string, Signal> Paths { get; init; }
    public required Gate[] Gates { get; init; }
    public required int[] Order { get; init; }
    public required string[] InputNames { get; init; }

    // Traverse the unoptimized graph. This deliberately retains x as a structural
    // dependency of x & 0 even though the optimized evaluation can ignore it.
    public IEnumerable<string> Dependencies(Signal signal, Budget budget)
    {
        var seen = new bool[Gates.Length];
        var input = new bool[InputNames.Length];
        foreach (var root in signal.Bits) seen[root] = true;
        for (int i = Order.Length - 1; i >= 0; i--)
        {
            budget.Tick();
            int id = Order[i];
            if (!seen[id]) continue;
            var gate = Gates[id];
            if (gate.Op == Op.Input) input[gate.A] = true;
            else seen[gate.A] = seen[gate.B] = true;
        }
        for (int i = 0; i < input.Length; i++) if (input[i]) yield return InputNames[i];
    }
}
