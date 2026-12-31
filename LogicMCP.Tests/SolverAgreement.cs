using System.Numerics;
using LogicMCP.Core;
using LogicMCP.Language;
using LogicMCP.Solvers;
using Xunit;

namespace LogicMCP.Tests;

public class SolverAgreement
{
    static Network Expression(int bits, string expression) =>
        Compiler.Compile($"CELL T(x[{bits}]) -> (ok) {{\nok = {expression}\n}}\nTOP T");

    static Evaluation Plan(Network net, Budget budget) =>
        new(net, new bool?[net.InputNames.Length], Enumerable.Range(0, net.InputNames.Length).ToArray(),
            new() { [net.Outputs["ok"].Bits.Single()] = true }, budget);

    static void Check(Evaluation plan, Budget budget, Strategy engine, BigInteger count, BigInteger first, string label)
    {
        foreach (var mode in new[] { Answer.Count, Answer.One, Answer.Exists })
        {
            int emitted = 0;
            var outcome = Search.Run(plan, mode, new(0, 0), 1, lane =>
            {
                Assert.Equal((int)(first & 63), lane);
                emitted++;
                return true;
            }, budget, engine);
            Assert.True(outcome.Stop == null, $"{label}, {engine} {mode}: {outcome.Stop}");
            Assert.True(outcome.Position.Count == (mode == Answer.Count ? count : count.Sign),
                $"{label}, {engine} {mode}: expected count {count}, got {outcome.Position.Count}");
            Assert.Equal(mode == Answer.Count ? 0 : count.Sign, emitted);
            if (mode != Answer.Count && count > 0) Assert.Equal(first + 1, outcome.Position.Next);
        }
    }

    // Independent scalar truth table over the original graph. No compiler,
    // Evaluation folding, word packing or algebra is used to compute the oracle.
    [Fact]
    public void RandomGraphsWithReconvergenceAndBindings()
    {
        Random random = new(310127);
        for (int trial = 0; trial < 1500; trial++)
        {
            int n = random.Next(2, 9);
            var gates = new List<Gate> { new(Op.Zero), new(Op.One) };
            for (int i = 0; i < n; i++) gates.Add(new(Op.Input, i));
            for (int i = 0; i < 28; i++)
            {
                int a = i == 0 || random.Next(3) == 0 ? random.Next(2, gates.Count) : gates.Count - 1;
                int b = random.Next(2, gates.Count);
                Op op = random.Next(5) switch { 0 => Op.Not, 1 => Op.And, 2 => Op.Or, _ => Op.Xor };
                gates.Add(new(op, a, op == Op.Not ? 0 : b));
            }
            var net = new Network
            {
                Top = "Random", Inputs = [], Outputs = [], Paths = [], InputNames = new string[n],
                Gates = gates.ToArray(), Order = Enumerable.Range(0, gates.Count).ToArray()
            };
            var inputs = new bool?[n];
            if (trial % 3 == 0) inputs[random.Next(n)] = random.Next(2) == 1;
            var free = Enumerable.Range(0, n).Where(i => inputs[i] == null).ToArray();
            random.Shuffle(free);
            Dictionary<int, bool> goals = new() { [gates.Count - 1] = random.Next(2) == 1 };
            if (trial % 2 == 0) goals[gates.Count - 4] = random.Next(2) == 1;

            bool[] state = new bool[gates.Count];
            int count = 0, first = 0;
            for (int word = 0; word < 1 << free.Length; word++)
            {
                foreach (int id in net.Order)
                {
                    var g = gates[id];
                    state[id] = g.Op switch
                    {
                        Op.Zero => false, Op.One => true,
                        Op.Input => inputs[g.A] ?? ((word >> Array.IndexOf(free, g.A)) & 1) != 0,
                        Op.And => state[g.A] && state[g.B], Op.Or => state[g.A] || state[g.B],
                        Op.Xor => state[g.A] != state[g.B], Op.Not => !state[g.A],
                        _ => throw new InvalidOperationException()
                    };
                }
                if (goals.All(k => state[k.Key] == k.Value) && count++ == 0) first = word;
            }
            foreach (var engine in Enum.GetValues<Strategy>())
            {
                var budget = new Budget();
                Check(new(net, inputs, free, goals, budget), budget, engine, count, first, $"graph {trial}");
            }
        }
    }

    [Fact]
    public void DenseProductOnNoncontiguousVariablesSpanningMultipleWords()
    {
        var net = Expression(97, "parity([x[96], x[84], x[71], x[53], x[40], x[9], x[7], x[2]]) & parity([x[84], x[71], x[53], x[40], x[9], x[7], x[2]])");
        foreach (var engine in new[] { Strategy.Base, Strategy.BaseFast, Strategy.Algebraic, Strategy.Auto })
        {
            var budget = new Budget();
            var plan = Plan(net, budget);
            Check(plan, budget, engine, BigInteger.One << 95, 4, "scattered");
            Assert.Equal(engine == Strategy.BaseFast, plan.DenseProducts > 0);
        }
    }

    [Theory]
    [InlineData("parity(x[95:48]) & !parity(x[47:0])", 94, 48)]
    [InlineData("parity(x[95:24]) & parity(x[71:0])", 94, 24)]
    [InlineData("parity(x)", 95, 0)]
    public void SignedFactorsAndExactDenominators(string expression, int exponent, int firstBit)
    {
        var net = Expression(96, expression);
        foreach (var engine in new[] { Strategy.Algebraic, Strategy.Auto })
        {
            var budget = new Budget();
            Check(Plan(net, budget), budget, engine, BigInteger.One << exponent, BigInteger.One << firstBit, expression);
        }
    }

    [Fact]
    public void DenseProductsMatchCountsAndFirstWitnessForEveryFixedByte()
    {
        // The first eight bits keep both factors dense. Exercise every choice
        // of a fixed byte against an integer oracle for all 256 remaining rows.
        var net = Expression(16, "parity(x[7:0]) & ((x[7:0] < x[15:8]) ^ parity(x[6:0]))");
        for (int k = 0; k < 256; k++)
        {
            bool?[] input = new bool?[16];
            for (int b = 0; b < 8; b++) input[8+b] = ((k >> b) & 1) != 0;
            var words = Enumerable.Range(0, 256).Where(x => (BitOperations.PopCount((uint)x) & 1) == 1 &&
                ((x < k) ^ ((BitOperations.PopCount((uint)x & 127) & 1) == 1))).ToArray();
            var budget = new Budget();
            var plan = new Evaluation(net, input, Enumerable.Range(0, 8).ToArray(), new() { [net.Outputs["ok"].Bits[0]] = true }, budget);
            Check(plan, budget, Strategy.BaseFast, words.Length, words.FirstOrDefault(), $"k={k}");
            Assert.True(plan.DenseProducts > 0);
        }
    }

    [Fact]
    public void BatchMatchesScalarAcrossWordBoundaries()
    {
        var net = Expression(63, "((x[62] # x[9]) & (x[8] ^ x[6])) ^ (!x[7] & parity(x[5:0])) ^ x[40]");
        var budget = new Budget();
        var plan = Plan(net, budget);
        var batch = new Evaluation.Batch(plan);
        for (ulong b = 0; b < 4096; b += (ulong)Evaluation.Batch.Width)
            foreach (ulong prefix in new[] { 0UL, 1UL << 40, 1UL << 62, (1UL << 63) - 4096 })
            {
                var hits = batch.Run(b + prefix);
                for (int lane = 0; lane < Vector<ulong>.Count; lane++)
                    Assert.Equal(plan.Run(b + prefix + (ulong)(64 * lane)), hits[lane]);
            }
    }

    [Fact]
    public void VectorBlocksAndPageResumesPreserveAllRows()
    {
        var net = Expression(13, "(x[12:8] == 19) # ((x[11] ^ x[6]) & (x[5:0] == 63))");
        int[] expected = Enumerable.Range(0, 8192).Where(x => x >> 8 == 19 ||
            ((((x >> 11) ^ (x >> 6)) & 1) == 1 && (x & 63) == 63)).ToArray();
        var budget = new Budget();
        var plan = Plan(net, budget);
        Check(plan, budget, Strategy.BruteForce, expected.Length, expected[0], "vector");
        Position position = new(0, 0);
        var seen = new List<int>();
        int[] ids = net.Inputs["x"].Bits;
        while (true)
        {
            var result = Search.Run(plan, Answer.All, position, 7, lane =>
            {
                int x = 0;
                for (int b = 0; b < ids.Length; b++) if (plan.ReadBit(ids[b], lane)) x |= 1 << b;
                seen.Add(x);
                return true;
            }, budget);
            if (result.Stop == null) break;
            Assert.Equal("page", result.Stop);
            Assert.True(result.Position.Next > position.Next);
            position = result.Position;
        }
        Assert.Equal(expected, seen);
    }

    [Fact]
    public void ThirtyBitPalindromeFinishesWithoutEnumeration()
    {
        var net = Compiler.Compile(Compilation.Example("PalCount").Replace("TOP PalCount<4>", "TOP PalCount<15>"));
        foreach (var engine in new[] { Strategy.Algebraic, Strategy.Auto })
        {
            var budget = new Budget();
            var plan = new Evaluation(net, new bool?[30], Enumerable.Range(0, 30).ToArray(),
                new() { [net.Outputs["pal"].Bits.Single()] = true }, budget);
            var result = Search.Run(plan, Answer.Count, new(0, 0), 1, _ => throw new Exception(), budget, engine);
            Assert.Null(result.Stop);
            Assert.Equal(Backend.Algebraic, result.Backend);
            Assert.Equal(32768, result.Position.Count);
        }
    }

    [Fact]
    public void AutoUsesGoalDependenciesAndCountsSpectators()
    {
        var net = Expression(96, "(x[7:0] + rotl(x[7:0], 3))[7] & (x[7:0] + rotl(x[7:0], 1))[7]");
        var budget = new Budget();
        var plan = Plan(net, budget);
        Assert.Equal(Strategy.BaseFast, Search.Choose(plan));
        static int Rot(int x, int k) => ((x << k) | (x >> (8 - k))) & 255;
        var valid = Enumerable.Range(0, 256).Where(x => ((x + Rot(x, 3)) & (x + Rot(x, 1)) & 128) != 0).ToArray();
        Check(plan, budget, Strategy.Auto, (BigInteger)valid.Length << 88, valid[0], "auto");
        Assert.True(plan.DenseProducts > 0);
        Assert.Equal(Strategy.BruteForce, Search.Choose(Plan(Expression(16, "oneHot(x)"), budget)));
        Assert.Equal(Strategy.Algebraic, Search.Choose(Plan(Expression(16, "parity(x)"), budget)));
    }

    [Fact]
    public void MaximumTransformSizeAndSignedCancellation()
    {
        var budget = new Budget();
        var net = Expression(16, "parity(x) & parity(x[14:0])");
        var plan = Plan(net, budget);
        Check(plan, budget, Strategy.BaseFast, 16384, 1, "dense16");
        Assert.True(plan.DenseProducts > 0);
        var cancel = Expression(16, "parity(x) ^ (parity(x[15:8]) ^ parity(x[7:0]))");
        Check(Plan(cancel, budget), budget, Strategy.Algebraic, 0, 0, "cancel");
    }

    [Fact]
    public void ExpansionAndCancellationAreNeverAnswers()
    {
        var net = Expression(24, "parity(x)");
        foreach (var strategy in new[] { Strategy.Base, Strategy.BaseFast })
        {
            var budget = new Budget();
            var result = Search.Run(Plan(net, budget), Answer.Count, new(0,0), 1, _ => false, budget, strategy);
            Assert.Equal("expansion", result.Stop);
            Assert.Equal(strategy.ToString(), result.Backend.ToString());
        }
        foreach (var strategy in Enum.GetValues<Strategy>())
        {
            using var source = new CancellationTokenSource();
            var budget = new Budget(token: source.Token);
            var plan = Plan(net, budget);
            source.Cancel();
            Assert.ThrowsAny<OperationCanceledException>(() =>
                Search.Run(plan, Answer.Count, new(0,0), 1, _ => false, budget, strategy));
        }
    }
}
