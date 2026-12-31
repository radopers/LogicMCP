using LogicMCP.Core;
using LogicMCP.Language;
using LogicMCP.Solvers;
using LogicMCP.Commands;
using System.Numerics;
using System.Text.Json.Nodes;
using Xunit;

namespace LogicMCP.Tests;

public class Regression
{
    readonly Dispatcher service = new();
    static JsonObject Source(string text) => new() { ["source"] = text };
    static JsonObject Goal(string expression, int width = 4, string mode = "count") => new()
    {
        ["network"] = Source($"CELL T(x[{width}]) -> (ok) {{\nok = {expression}\n}}\nTOP T"),
        ["inputs"] = new JsonObject { ["x"] = "?" },
        ["require"] = new JsonObject { ["ok"] = 1 },
        ["mode"] = mode
    };

    [Fact]
    public async Task PalCountMatchesEveryEightBitWord()
    {
        var result = await service.RunAsync("logic_truth_table", new()
        {
            ["network"] = new JsonObject { ["example"] = "PalCount" },
            ["inputs"] = new JsonObject { ["in"] = "?" },
            ["pageSize"] = 256
        });
        Assert.Equal("complete", result["status"]?.ToString());
        var rows = result["rows"]!.AsArray();
        Assert.Equal(256, rows.Count);
        int[] histogram = new int[5];
        for (int word = 0; word < rows.Count; word++)
        {
            var row = rows[word]!;
            Assert.Equal(word, row["inputs"]!["in"]!.GetValue<long>());
            string bits = Convert.ToString(word, 2).PadLeft(8, '0');
            int distance = bits.Zip(bits.Reverse()).Count(pair => pair.First != pair.Second) / 2;
            var values = row["values"]!;
            Assert.Equal(bits.Count(bit => bit == '1'), values["count"]!.GetValue<long>());
            Assert.Equal(distance == 0 ? 1 : 0, values["pal"]!.GetValue<long>());
            Assert.Equal(distance, values["distance"]!.GetValue<long>());
            histogram[distance]++;
        }
        Assert.Equal(new[] { 16, 64, 96, 64, 16 }, histogram);
    }

    [Fact]
    public async Task ProbeAndLibraryResolution()
    {
        const string probe = """
            CELL Probe<N>() -> (r[4], last[2], different, bit0, zero[4], copy[4]) {
                r = rotr(1, 1)
                last = const(N - 1)
                different = allDistinct([1, 2])
                bit0 = (r ^ 1)[0]
                zero = shr(zero, 1)
                FOR i IN 0..3 {
                    tmp[i] = r[i]
                }
                WIRE tmp[4]
                copy = tmp
            }
            TOP Probe<4>
            """;
        var answer = await service.RunAsync("logic_evaluate", new() { ["network"] = Source(probe), ["inputs"] = new JsonObject() });
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"r":8,"last":3,"different":1,"bit0":1,"zero":0,"copy":8}"""), answer["values"]), answer.ToJsonString());
        Assert.Throws<NetworkException>(() => Compiler.Compile(probe.Replace("const(N - 1)", "N - 1")));
        Assert.Throws<NetworkException>(() => Compiler.Compile("TOP mux<4>", ["CELL mux(x) -> (y) {\ny = x\n}"]));
        Assert.Throws<NetworkException>(() => Compiler.Compile("CELL X(x) -> (y) {\ny=X(x)\n}\nTOP mux<3>"));
    }

    [Fact]
    public async Task All512AdderInputsInOrderAndWithCarry()
    {
        var result = await service.RunAsync("logic_truth_table", new()
        {
            ["network"] = Source(Compilation.Example("FullAdder")),
            ["inputs"] = new JsonObject { ["A"] = "?", ["B"] = "?", ["Cin"] = "?" },
            ["pageSize"] = 512
        });
        Assert.Equal("complete", result["status"]!.ToString());
        var rows = result["rows"]!.AsArray();
        Assert.Equal(512, rows.Count);
        for (int i = 0; i < 512; i++)
        {
            var row = rows[i]!;
            int a = i >> 5, b = (i >> 1) & 15, c = i & 1;
            Assert.Equal(a.ToString(), row["inputs"]!["A"]!.ToString());
            Assert.Equal(b.ToString(), row["inputs"]!["B"]!.ToString());
            Assert.Equal(c.ToString(), row["inputs"]!["Cin"]!.ToString());
            Assert.Equal(((a + b + c) & 15).ToString(), row["values"]!["Sum"]!.ToString());
            Assert.Equal(((a + b + c) >> 4).ToString(), row["values"]!["Cout"]!.ToString());
        }
    }

    [Fact]
    public async Task EveryThreeBitBooleanFunction()
    {
        // Generate all 256 truth tables independently as a sum of minterms.
        // This exercises compression with shared and complementary factors.
        for (int table = 0; table < 256; table++)
        {
            string[] terms = Enumerable.Range(0, 8).Where(i => (table & (1 << i)) != 0).Select(i => $"(x == {i})").ToArray();
            var args = Goal(table == 0 ? "0" : string.Join(" # ", terms), 3);
            int expected = BitOperations.PopCount((uint)table);
            foreach (var engine in Enum.GetValues<Strategy>())
            {
                args["mode"] = "count";
                var result = await service.RunAsync("logic_solve", args, strategy: engine);
                Assert.Equal(expected.ToString(), result["count"]?.ToString());
                args["mode"] = "one";
                var one = await service.RunAsync("logic_solve", args, strategy: engine);
                Assert.Equal(table == 0 ? "unsat" : "sat", one["verdict"]?.ToString());
                if (table != 0) Assert.Equal(BitOperations.TrailingZeroCount((uint)table).ToString(), one["rows"]![0]!["inputs"]!["x"]!.ToString());
            }
        }
    }

    [Fact]
    public async Task TenThousandInputs()
    {
        var args = Goal("all(x)", 10000, "one");
        var one = await service.RunAsync("logic_solve", args);
        Assert.Equal("0x" + new string('f', 2500), one["rows"]?[0]?["inputs"]?["x"]?.ToString());
        args["mode"] = "count";
        args["require"]!["ok"] = 0;
        var count = await service.RunAsync("logic_solve", args);
        Assert.Equal(((BigInteger.One << 10000) - 1).ToString(), count["count"]?.ToString());
    }

    [Fact]
    public async Task PartialAndCancellationNeverImplyUnsat()
    {
        var timeout = Goal("all(x)", 96, "one");
        timeout["stats"] = true;
        timeout["limits"] = new JsonObject { ["timeMs"] = 20 };
        var partial = await service.RunAsync("logic_solve", timeout, strategy: Strategy.BruteForce);
        Assert.Equal("partial", partial["status"]?.ToString());
        Assert.Equal("unknown", partial["verdict"]?.ToString());
        Assert.Equal("time", partial["stoppedBy"]?.ToString());
        Assert.Equal(20, partial["stats"]!["timeLimitMs"]!.GetValue<int>());
        Assert.True(partial["stats"]!["searchMs"]!.GetValue<double>() >= 0);
        using var cts = new CancellationTokenSource(30);
        timeout.Remove("limits");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RunAsync("logic_solve", timeout, cts.Token, strategy: Strategy.BruteForce));
        var race = await Comparison.RunAsync(service, timeout, true, default);
        Assert.Equal("sat", race.Result["verdict"]!.ToString());
        var compare = await Comparison.RunAsync(service, Goal("parity(x)"), false, default);
        Assert.Equal("8", compare.Result["count"]!.ToString());
        Assert.Contains("Algebraic", compare.Timing);
        Assert.Contains("BruteForce", compare.Timing);
        Assert.Contains("Base ", compare.Timing);
        Assert.Contains("BaseFast ", compare.Timing);
        var first = await Comparison.RunAsync(service, Goal("parity(x)", 8, "one"), false, default);
        Assert.Equal("1", first.Result["rows"]![0]!["inputs"]!["x"]!.ToString());
    }

    [Theory]
    [InlineData("""{"x":"0b?0"}""", """{"ok":1}""")]
    [InlineData("""{"x":16}""", """{"ok":1}""")]
    [InlineData("""{"x":true}""", """{"ok":1}""")]
    [InlineData("""{"x":[5]}""", """{"ok":1}""")]
    [InlineData("""{"x":"?"}""", """{"ok":1,"ok[0]":1}""")]
    [InlineData("""{"x":"?"}""", """{"ok":"?"}""")]
    [InlineData("""{"x":"?"}""", """{"T.ok":1}""")]
    public async Task BadBindings(string inputs, string requirements)
    {
        var args = Goal("parity(x)");
        args["inputs"] = JsonNode.Parse(inputs);
        args["require"] = JsonNode.Parse(requirements);
        var result = await service.RunAsync("logic_solve", args);
        Assert.Equal("error", result["status"]?.ToString());
        Assert.Null(result["verdict"]);
    }

    [Fact]
    public async Task BitmapsAndLimits()
    {
        var result = await service.RunAsync("logic_evaluate", new()
        {
            ["network"] = Source(Compilation.Example("GolombRulerBLB")),
            ["inputs"] = new JsonObject { ["gap"] = JsonNode.Parse("[15,15,15,15,15,15]") },
            ["select"] = JsonNode.Parse("""["valid","GolombRulerBLB.triangle[5][0][89]","GolombRulerBLB.allowed[89]"]""")
        });
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"valid":0,"GolombRulerBLB.triangle[5][0][89]":1,"GolombRulerBLB.allowed[89]":0}"""), result["values"]), result.ToJsonString());
    }
}
