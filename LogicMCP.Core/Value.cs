using LogicMCP.Language;
namespace LogicMCP.Core;

// A typed signal fixes its width. Pure literal expressions keep a minimum
// width and defer construction until the enclosing equation supplies context.
internal sealed record Value(int[] Shape, bool Flexible, Func<int, Signal> Build)
{
    public int Width => Shape[^1];
    public static Value Fixed(Signal s) => new(s.Shape, false, _ => s);
    public Signal Resolve(Token at, int? width = null)
    {
        int w = width ?? Width;
        if (w < Width || (w != Width && !Flexible))
            throw at.Error($"Expected width {w}, got {(Flexible ? "at least " : "")}{Width}.");
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        return Build(w);
    }

    public static (int Width, bool Flexible) Common(IEnumerable<Value> items, Token at)
    {
        int min = 1;
        int? exact = null;
        foreach (var item in items)
        {
            min = Math.Max(min, item.Width);
            if (!item.Flexible)
            {
                if (exact.HasValue && item.Width != exact) throw at.Error($"Conflicting widths {exact} and {item.Width}.");
                exact = item.Width;
            }
        }
        if (exact < min) throw at.Error($"Literal needs {min} bits, only {exact} available.");
        return (min, exact == null);
    }
}
