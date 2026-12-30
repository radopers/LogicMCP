using System.Text.Json.Nodes;
using LogicMCP.Commands;
using LogicMCP.Solvers;
using Xunit;
namespace LogicMCP.Tests;

public class Commands
{
    readonly Dispatcher dispatcher = new();

    [Fact]
    public async Task LearnAndSolveUsingOnlyHelp()
    {
        var start = await dispatcher.RunAsync("logic_help", new());
        Assert.Equal("quickstart", start["topic"]?.ToString());
        Assert.Contains("logic_solve", start["text"]!.ToString());

        var sample = await dispatcher.RunAsync("logic_help", new() { ["topic"] = "GolombRuler" });
        var answer = await dispatcher.RunAsync("logic_solve", Request(sample["text"]!.ToString(), "all"));
        Assert.Equal("complete", answer["status"]?.ToString());
        Assert.Equal("4", answer["count"]?.ToString());

        var invalid = await dispatcher.RunAsync("logic_help", new() { ["topic"] = "../README.md" });
        Assert.Equal("error", invalid["status"]?.ToString());
    }

    [Fact]
    public async Task ExamplesAreExplicitAndNeverFilePaths()
    {
        foreach (string name in new[] { "std", "../FullAdder", "language", "unknown" })
        {
            var bad = await dispatcher.RunAsync("logic_validate", new()
            {
                ["network"] = new JsonObject { ["example"] = name }
            });
            Assert.Equal("error", bad["status"]?.ToString());
            Assert.Equal("/network/example", bad["diagnostics"]![0]!["pointer"]?.ToString());
        }
        var mixed = await dispatcher.RunAsync("logic_validate", new()
        {
            ["network"] = new JsonObject { ["example"] = "GolombRuler", ["source"] = "TOP oneHot<4>" }
        });
        Assert.Equal("error", mixed["status"]?.ToString());

        var shortCall = await dispatcher.RunAsync("logic_solve", Request("TOP GolombRuler<4,3,11>"));
        Assert.Contains("GolombRuler", shortCall["diagnostics"]![0]!["hint"]!.ToString());
        var wrongArity = await dispatcher.RunAsync("logic_validate", new()
        {
            ["network"] = new JsonObject { ["source"] = "TOP oneHot<4,3>" }
        });
        Assert.Contains("expects 1", wrongArity["diagnostics"]![0]!["message"]!.ToString());
    }

    [Fact]
    public async Task ContractExamples()
    {
        var fixtures = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Examples.json")))!.AsArray();
        Dictionary<string, string> handles = [];
        foreach (var item in fixtures)
        {
            var call = item!["call"]!;
            var args = call["arguments"]!.AsObject();
            var expected = item["expected"]!.AsObject();
            string id = item["id"]!.ToString();
            foreach (string key in new[] { "cursor", "network" })
                if (args[key] is JsonValue v) args[key] = handles[v.ToString()];
            var actual = await dispatcher.RunAsync(call["name"]!.ToString(), args);
            foreach (string key in new[] { "cursor", "networkId" })
                if (expected[key] != null)
                {
                    Assert.NotNull(actual[key]);
                    handles[expected[key]!.ToString()] = actual[key]!.ToString();
                    actual[key] = expected[key]!.ToString();
                }
            // A 1 ms budget is a race with the clock. A complete answer is also correct.
            if (id == "timeout" && actual["status"]!.ToString() == "complete")
            {
                Assert.Equal("sat", actual["verdict"]!.ToString());
                continue;
            }
            if (id == "missing")
            {
                Assert.Equal("MISSING_INPUT", actual["diagnostics"]![0]!["code"]!.ToString());
                continue;
            }
            Assert.True(JsonNode.DeepEquals(expected, actual), id + " returned " + actual.ToJsonString());
        }
    }

    static JsonObject Request(string source, string mode = "count") => new()
    {
        ["network"] = new JsonObject { ["source"] = source },
        ["mode"] = mode,
        ["inputs"] = new JsonObject { ["gap"] = "?" },
        ["require"] = new JsonObject { ["valid"] = 1 }
    };

    [Theory]
    [InlineData("GolombRuler", "4,3,11")]
    [InlineData("GolombRulerBLB", "4,7,11")]
    public async Task FourRulers(string name, string sizes)
    {
        var source = Compilation.Example(name).Replace("6, 15, 25", sizes);
        var result = await dispatcher.RunAsync("logic_solve", Request(source));
        Assert.Equal("4", result["count"]?.ToString());
    }

    [Theory]
    [InlineData("all", 1)]
    [InlineData("any", -1)]
    [InlineData("parity", 0)]
    public async Task WideAlgebra(string op, int delta)
    {
        var request = Request($"CELL T(gap[100]) -> (valid) {{\nvalid = {op}(gap)\n}}\nTOP T");
        var count = await dispatcher.RunAsync("logic_solve", request);
        var expected = delta switch { 1 => 1, -1 => (System.Numerics.BigInteger.One << 100) - 1, _ => System.Numerics.BigInteger.One << 99 };
        Assert.Equal(expected.ToString(), count["count"]?.ToString());
        request["mode"] = "one";
        var one = await dispatcher.RunAsync("logic_solve", request);
        Assert.Equal("sat", one["verdict"]?.ToString());
    }

    [Fact]
    public async Task CountdownMatchesEveryStartingDigitAndFault()
    {
        int[] glyphs = [63, 6, 91, 79, 102, 109, 125, 7, 127, 111];
        var result = await dispatcher.RunAsync("logic_solve", new()
        {
            ["network"] = new JsonObject { ["example"] = "Countdown" },
            ["inputs"] = new JsonObject { ["start"] = "?", ["dark"] = "?" },
            ["require"] = new JsonObject { ["valid"] = 1 },
            ["mode"] = "all", ["pageSize"] = 100
        });
        Assert.Equal("complete", result["status"]?.ToString());
        var rows = result["rows"]!.AsArray();
        Assert.Equal(70, rows.Count);
        for (int start = 0; start < 10; start++)
            for (int dark = 1; dark < 128; dark <<= 1)
            {
                var row = Assert.Single(rows, r => r!["inputs"]!["start"]!.GetValue<long>() == start
                    && r["inputs"]!["dark"]!.GetValue<long>() == dark);
                for (int t = 0; t < 3; t++)
                    Assert.Equal((long)(glyphs[(start + 10 - t) % 10] & ~dark),
                        row!["values"]!["seen"]![t]!.GetValue<long>());
            }
    }

    [Fact]
    public async Task HandlesAreScopedAndReplayable()
    {
        var first = await dispatcher.RunAsync("logic_truth_table", new()
        {
            ["network"] = new JsonObject { ["source"] = "TOP oneHot<4>" },
            ["inputs"] = new JsonObject { ["x"] = "?" },
            ["pageSize"] = 3
        });
        JsonObject args = new() { ["cursor"] = first["cursor"]!.ToString() };
        var second = await dispatcher.RunAsync("logic_truth_table", args);
        Assert.Equal("6", second["count"]!.ToString());
        var replay = await dispatcher.RunAsync("logic_truth_table", args);
        Assert.True(JsonNode.DeepEquals(second["rows"], replay["rows"]));
        var wrong = await dispatcher.RunAsync("logic_truth_table", args, owner: "stranger");
        Assert.Equal("error", wrong["status"]!.ToString());
    }
}
