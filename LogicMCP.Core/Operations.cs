using LogicMCP.Language;
namespace LogicMCP.Core;

// No constant folding here. Folding before the structural cycle check would
// accidentally legalize equations such as x = x & 0.
internal sealed class Operations(Graph graph)
{
    int Not(int a) => graph.Put(Op.Not, a);
    int And(int a, int b) => graph.Put(Op.And, a, b);
    int Or(int a, int b) => graph.Put(Op.Or, a, b);
    int Xor(int a, int b) => graph.Put(Op.Xor, a, b);

    public Signal Compare(string op, Signal left, Signal right)
    {
        int equal = 1, less = 0;
        for (int i = 0; i < left.Width; i++)
        {
            int a = left.Bits[i], b = right.Bits[i];
            int same = Not(Xor(a, b));
            if (op is not ("==" or "!=")) less = Or(And(Not(a), b), And(same, less));
            equal = And(equal, same);
        }
        return Signal.Word(op switch
        {
            "==" => equal,
            "!=" => Not(equal),
            "<" => less,
            "<=" => Or(less, equal),
            ">" => Not(Or(less, equal)),
            ">=" => Not(less),
            _ => throw new InvalidOperationException()
        });
    }

    public Signal Apply(string op, Signal left, Signal? right, int k)
    {
        int w = left.Width;
        int[] result = new int[w], x = left.Bits;
        int carry = op == "-" ? 1 : 0;
        for (int i = 0; i < w; i++)
        {
            int a = x[i], b = right?.Bits[i] ?? 0;
            switch (op)
            {
                case "+":
                case "-":
                    // Subtraction adds the complemented operand with carry-in 1.
                    if (op == "-") b = Not(b);
                    int p = Xor(a, b);
                    result[i] = Xor(p, carry);
                    carry = Or(And(a, b), And(p, carry));
                    break;
                case "&": result[i] = And(a, b); break;
                case "#": result[i] = Or(a, b); break;
                case "^": result[i] = Xor(a, b); break;
                case "!": result[i] = Not(a); break;
                case "shl": result[i] = k <= i ? x[i - k] : 0; break;
                case "shr": result[i] = k < w - i ? x[i + k] : 0; break;
                case "rotl": result[i] = x[(i + w - k % w) % w]; break;
                case "rotr": result[i] = x[(i + k % w) % w]; break;
                default: throw new InvalidOperationException(op);
            }
        }
        return Signal.Word(result);
    }
}
