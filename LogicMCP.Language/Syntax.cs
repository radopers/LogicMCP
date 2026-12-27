using System.Numerics;
namespace LogicMCP.Language;

public readonly record struct Token(string Text, string File, int Line, int Column)
{
    public NetworkException Error(string message) => new(this, message);
}
public class NetworkException(Token at, string message) : Exception(message)
{
    public Token Location => at;
    public string? Instance { get; set; }
}
public sealed class UnknownTopException(Token top)
    : NetworkException(top, $"Unknown TOP '{top.Text}'. Define its CELL before using it as TOP.");
public record Design(Dictionary<string, Cell> Cells, Token Top, Expr[] Parameters);
public record Cell(Token Name, Token[] Parameters, Port[] Inputs, Port[] Outputs, Statement[] Body);
public record Port(Token Name, Expr[] Dimensions);
public record RangeSpec(Token Index, Expr Low, Expr High);
public abstract record Statement(Token Name);
public record Equation(Port Target, Expr Value) : Statement(Target.Name);
public record Wire(Port Port) : Statement(Port.Name);
public record Loop(RangeSpec Range, Statement[] Body) : Statement(Range.Index);
public record Use(Port Instance, Token Cell, Expr[] Parameters, Expr[] Arguments) : Statement(Instance.Name);

// For selectors Args contains the value first, then the static indices.
public enum Kind { Literal, Name, Call, Operator, Index, Slice, Member, Array }
public record Expr(Kind Kind, Token Token, Expr[] Args, RangeSpec[]? Ranges = null)
{
    public string Text => Token.Text;
    public BigInteger Number()
    {
        int radix = Text.StartsWith("0x") ? 16 : Text.StartsWith("0b") ? 2 : 10;
        BigInteger n = 0;
        foreach (char c in Text.AsSpan(radix == 10 ? 0 : 2))
            n = n * radix + (c <= '9' ? c - '0' : char.ToLowerInvariant(c) - 'a' + 10);
        return n;
    }
}
