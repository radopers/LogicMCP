using LogicMCP.Language;
namespace LogicMCP.Core;

internal sealed class Graph(Budget budget)
{
    public readonly Dictionary<string, Signal> Inputs = [], Outputs = [], Paths = [];
    readonly List<Gate> gates = [new(Op.Zero), new(Op.One)];
    readonly List<string> names = [];
    readonly Dictionary<int, (Token At, string Path)> locations = [];

    public int Put(Op op, int a = 0, int b = 0)
    {
        budget.Tick();
        int id = Budget.Bound(gates.Count);
        gates.Add(new(op, a, b));
        return id;
    }

    public Signal Pins(int[] shape, Token at, string path, bool input = false)
    {
        if (shape.Length > 48) throw new LimitException("expansion");
        int n = Signal.Size(shape);
        budget.Check(n * 48L);
        int[] bits = new int[n];
        for (int i = 0; i < n; i++)
        {
            if (input)
            {
                string suffix = shape[^1] > 1 ? $"[{i % shape[^1]}]" : "";
                int row = i / shape[^1];
                for (int j = shape.Length - 2; j >= 0; j--)
                {
                    suffix = $"[{row % shape[j]}]" + suffix;
                    row /= shape[j];
                }
                bits[i] = Put(Op.Input, names.Count);
                names.Add(at.Text + suffix);
            }
            else
            {
                bits[i] = Put(Op.Wire, -1);
                locations.Add(bits[i], (at, path));
            }
        }
        return new(shape, bits);
    }

    public void Drive(Signal dest, Signal value, Token at)
    {
        if (!dest.Shape.SequenceEqual(value.Shape))
            throw at.Error($"Expected [{string.Join(",", dest.Shape)}], got [{string.Join(",", value.Shape)}].");
        for (int i = 0; i < dest.Bits.Length; i++)
        {
            int id = dest.Bits[i];
            if (gates[id].Op != Op.Wire || gates[id].A != -1)
                throw at.Error($"Overlapping drivers or write to a read-only signal '{at.Text}'.");
            gates[id] = new(Op.Wire, value.Bits[i]);
        }
    }

    // Iterative postorder traversal handles long, legal carry chains without
    // consuming the C# call stack. Check even wires that no output uses.
    public Network Finish(string top)
    {
        var color = new byte[gates.Count];
        var order = new int[gates.Count];
        int next = 0;
        Stack<int> stack = [];
        for (int i = 0; i < gates.Count; i++)
        {
            if (color[i] != 0) continue;
            stack.Push(i);
            while (stack.TryPop(out int id))
            {
                budget.Tick();
                if (id < 0)
                {
                    color[~id] = 2;
                    order[next++] = ~id;
                    continue;
                }
                if (color[id] == 2) continue;
                var gate = gates[id];
                if (color[id] == 1 || gate.A < 0)
                {
                    int wire = locations.ContainsKey(id) ? id : ~stack.First(x => x < 0 && locations.ContainsKey(~x));
                    var (at, path) = locations[wire];
                    throw new NetworkException(at, gate.A < 0 ? $"Missing driver in {path}." : $"Combinational cycle through {path}.") { Instance = path };
                }
                color[id] = 1;
                stack.Push(~id);
                if (gate.Op >= Op.And) stack.Push(gate.B);
                if (gate.Op >= Op.Wire) stack.Push(gate.A);
            }
        }
        budget.Check();
        return new() { Top = top, Inputs = Inputs, Outputs = Outputs, Paths = Paths, Gates = gates.ToArray(), Order = order, InputNames = names.ToArray() };
    }
}
