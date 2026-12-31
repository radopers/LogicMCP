using System.Numerics;
using LogicMCP.Core;
using LogicMCP.Language;
namespace LogicMCP.Solvers;

/// <summary>One bit in a ulong is one independent assignment. A single pass
/// computes 64 cases. Node numbers 0 and 1 are the two constant bit planes.</summary>
public sealed class Evaluation
{
    static readonly ulong[] patterns =
    [
        0xaaaaaaaaaaaaaaaa, 0xcccccccccccccccc, 0xf0f0f0f0f0f0f0f0,
        0xff00ff00ff00ff00, 0xffff0000ffff0000, 0xffffffff00000000
    ];
    readonly Budget budget;
    readonly int[] map;
    internal readonly Gate[] Gates;
    internal readonly int Target;
    readonly ulong[] state;
    public int FreeBits { get; }
    public BigInteger End { get; }

    // Input array is indexed by physical input ordinal. Free bits are ordered
    // from the least significant enumeration digit to the most significant.
    public Evaluation(Network net, bool?[] inputs, int[] free, Dictionary<int, bool> require, Budget budget)
    {
        this.budget = budget;
        FreeBits = free.Length;
        End = BigInteger.One << FreeBits;
        int[] positions = new int[inputs.Length];
        for (int i = 0; i < free.Length; i++) positions[free[i]] = i;
        var list = new List<Gate> { new(Op.Zero), new(Op.One) };
        Dictionary<Gate, int> common = [];
        int Intern(Op op, int a, int b = 0)
        {
            var key = new Gate(op, a, b);
            if (common.TryGetValue(key, out int found)) return found;
            common.Add(key, list.Count);
            list.Add(key);
            return list.Count - 1;
        }
        int Invert(int a) => a < 2 ? 1 - a : list[a].Op == Op.Not ? list[a].A : Intern(Op.Not, a);
        int GateOf(Op op, int a, int b)
        {
            if (op == Op.Wire) return a;
            if (op == Op.Not) return Invert(a);
            if (a > b) (a, b) = (b, a);
            if (a == b) return op == Op.Xor ? 0 : a;
            if (a == 0) return op == Op.And ? 0 : b;
            if (a == 1) return op switch { Op.And => b, Op.Or => 1, _ => Invert(b) };
            if (list[b].Op == Op.Not && list[b].A == a) return op == Op.And ? 0 : 1;
            return Intern(op, a, b);
        }
        map = new int[net.Gates.Length];
        foreach (int id in net.Order)
        {
            budget.Tick();
            var g = net.Gates[id];
            map[id] = g.Op switch
            {
                Op.Zero => 0,
                Op.One => 1,
                Op.Input => inputs[g.A] is bool v ? (v ? 1 : 0) : Intern(Op.Input, positions[g.A]),
                _ => GateOf(g.Op, map[g.A], map[g.B])
            };
        }
        Target = 1;
        foreach (var (id, expected) in require)
            Target = GateOf(Op.And, Target, expected ? map[id] : Invert(map[id]));
        Gates = list.ToArray();
        state = new ulong[Gates.Length];
        state[1] = ulong.MaxValue;
        budget.Check();
    }

    // Allow an isolated comparison with the portable 64-row implementation
    // without disabling hardware intrinsics throughout the runtime.
    internal bool AllowVectorBatches { get; init; } = true;
    internal int DenseProducts { get; set; }

    internal bool[] TargetCone()
    {
        var needed = new bool[Gates.Length];
        needed[Target] = true;
        for (int i = Gates.Length - 1; i >= 2; i--)
        {
            budget.Tick();
            if (!needed[i] || Gates[i].Op == Op.Input) continue;
            needed[Gates[i].A] = needed[Gates[i].B] = true;
        }
        return needed;
    }

    // Several adjacent 64-assignment blocks share one gate dispatch.
    // Only the target cone is needed. Before emitting any row, Search
    // still runs the ordinary block to populate every observable signal.
    internal sealed class Batch
    {
        internal static int Width => 64 * Vector<ulong>.Count;
        readonly Vector<ulong>[] state;
        readonly (Gate Gate, int Id)[] program;
        readonly int length;
        readonly Budget budget;
        readonly int target;

        internal Batch(Evaluation plan)
        {
            budget = plan.budget;
            var needed = plan.TargetCone();
            budget.Check((long)plan.Gates.Length * (Vector<ulong>.Count * 8 + 16));
            state = new Vector<ulong>[plan.Gates.Length];
            state[1] = Vector<ulong>.AllBitsSet;
            target = plan.Target;
            program = new (Gate, int)[plan.Gates.Length];
            Span<ulong> planes = stackalloc ulong[Vector<ulong>.Count];
            for (int i = 2; i < plan.Gates.Length; i++)
            {
                budget.Tick();
                if (!needed[i]) continue;
                var g = plan.Gates[i];
                if (g.Op == Op.Input && g.A < BitOperations.Log2((uint)Width))
                {
                    for (int j = 0; j < planes.Length; j++)
                        planes[j] = g.A < 6 ? patterns[g.A] : 0UL - (ulong)((j >> (g.A - 6)) & 1);
                    state[i] = new(planes);
                }
                else program[length++] = (g, i);
            }
            budget.Check();
        }

        internal Vector<ulong> Run(ulong start)
        {
            var v = state;
            for (int i = 0; i < length; i++)
            {
                if ((i & 8191) == 8191) budget.Check();
                var (g, id) = program[i];
                int a = g.A, b = g.B;
                v[id] = g.Op switch
                {
                    Op.Input => new Vector<ulong>(0UL - ((start >> a) & 1)),
                    Op.Not => ~v[a],
                    Op.Xor => v[a] ^ v[b],
                    Op.And => v[a] & v[b],
                    Op.Or => v[a] | v[b],
                    _ => throw new InvalidOperationException()
                };
            }
            return v[target];
        }
    }

    public ulong Run(BigInteger block)
    {
        // Use a byte view for wide counters to avoid allocating a shifted
        // BigInteger for every free input.
        Span<byte> bytes = FreeBits <= 512 ? stackalloc byte[64] : new byte[(FreeBits + 7) / 8];
        bytes.Clear();
        if (!block.TryWriteBytes(bytes, out _, true)) throw new ArgumentOutOfRangeException(nameof(block));
        var v = state;
        for (int i = 2; i < Gates.Length; i++)
        {
            if ((i & 16383) == 0) budget.Check();
            var g = Gates[i];
            int a = g.A, b = g.B;
            v[i] = g.Op switch
            {
                Op.Input when a < 6 => patterns[a],
                Op.Input => 0UL - ((ulong)(bytes[a >> 3] >> (a & 7)) & 1),
                Op.Not => ~v[a],
                Op.Xor => v[a] ^ v[b],
                Op.And => v[a] & v[b],
                Op.Or => v[a] | v[b],
                _ => throw new InvalidOperationException()
            };
        }
        return state[Target];
    }

    public bool ReadBit(int id, int lane) => (state[map[id]] & (1UL << lane)) != 0;

    // Re-evaluate the original graph independently of folding and the solver.
    public bool Verify(Network net, Dictionary<int, bool> require, int lane, bool[] buffer)
    {
        foreach (int id in net.Order)
        {
            budget.Tick();
            var g = net.Gates[id];
            buffer[id] = g.Op switch
            {
                Op.Zero => false,
                Op.One => true,
                Op.Input => ReadBit(id, lane),
                Op.Wire => buffer[g.A],
                Op.Not => !buffer[g.A],
                Op.And => buffer[g.A] & buffer[g.B],
                Op.Or => buffer[g.A] | buffer[g.B],
                _ => buffer[g.A] ^ buffer[g.B]
            };
        }
        foreach (var (id, expected) in require) if (buffer[id] != expected) return false;
        return true;
    }
}
