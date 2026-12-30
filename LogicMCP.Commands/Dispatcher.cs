using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LogicMCP.Core;
using LogicMCP.Language;
using LogicMCP.Solvers;
using static LogicMCP.Commands.Arguments;
namespace LogicMCP.Commands;

/// <summary>Shared entry point for the desktop application and the two MCP transports.
/// Each request owns its evaluation state. Cached networks are read only.</summary>
public sealed class Dispatcher(bool remote = false)
{
    const int OutputLimit = 1024 * 1024;
    readonly Handles<Network> networks = new(true);
    readonly Handles<Page> pages = new(false);
    readonly SemaphoreSlim workers = new(2);
    sealed record Page(Network Network, JsonObject Args, Position Position, string Tool, Strategy Strategy);
    public static readonly string[] Tools = ["logic_help", "logic_validate", "logic_evaluate", "logic_solve", "logic_truth_table", "logic_analyze"];
    public static string Catalog
    {
        get
        {
            using var reader = new StreamReader(typeof(Dispatcher).Assembly.GetManifestResourceStream("tools.json")!);
            return reader.ReadToEnd();
        }
    }
    public async Task<JsonObject> RunAsync(string name, JsonObject args, CancellationToken token = default,
        string owner = "desktop", Strategy strategy = Strategy.Auto)
    {
        await workers.WaitAsync(token).ConfigureAwait(false);
        try { return await Task.Run(() => Run(name, args, token, owner, strategy), token).ConfigureAwait(false); }
        finally { workers.Release(); }
    }

    static JsonObject Error(JsonObject item) => new() { ["status"] = "error", ["diagnostics"] = new JsonArray(item) };
    static JsonObject Complete() => new() { ["status"] = "complete" };
    static long Weight(Network n) => n.Gates.Length * 24L + n.Paths.Sum(p => 100L + 2 * p.Key.Length + 4L * p.Value.Bits.Length)
        + n.InputNames.Sum(s => 32L + s.Length * 2L);
    static JsonObject Shapes(Dictionary<string, Signal> ports) =>
        JsonSerializer.SerializeToNode(ports.ToDictionary(p => p.Key, p => p.Value.Shape))!.AsObject();

    JsonObject Run(string tool, JsonObject args, CancellationToken token, string owner, Strategy strategy)
    {
        bool solve = tool == "logic_solve", table = tool == "logic_truth_table";
        Answer mode = table ? Answer.Table : Answer.One;
        Position position = new(0, 0);
        SearchStats? stats = null;
        try
        {
            token.ThrowIfCancellationRequested();
            Page? page = null;
            if (!Tools.Contains(tool)) throw new Problem("Unknown tool " + tool);
            if (tool == "logic_help") return Help.Answer(args);
            if ((solve || table) && args.ContainsKey("cursor"))
            {
                Only(args, "", "cursor");
                page = pages.Get(owner, Text(args["cursor"], "/cursor"));
                if (page == null || page.Tool != tool)
                    throw new Problem("Restart enumeration with the original call.", "/cursor", "CURSOR_UNAVAILABLE");
                args = page.Args;
                position = page.Position;
                strategy = page.Strategy;
            }
            if (solve)
            {
                var missing = new[] { "network", "inputs", "require", "mode" }.Where(k => !args.ContainsKey(k)).ToArray();
                if (missing.Length != 0)
                    throw new Problem("Missing solve fields: " + string.Join(", ", missing) + ".", "/" + missing[0],
                        hint: "Call logic_help with {} for complete examples. Use '?' for each free input.");
                mode = Text(args["mode"], "/mode") switch
                {
                    "one" => Answer.One,
                    "all" => Answer.All,
                    "exists" => Answer.Exists,
                    "count" => Answer.Count,
                    _ => throw new Problem("Use one, exists, count or all.", "/mode")
                };
            }
            var keys = new List<string> { "network", "limits" };
            if (solve || table || tool == "logic_evaluate") keys.Add("inputs");
            if (solve || table) keys.Add("stats");
            if (solve) keys.AddRange(["require", "mode"]);
            if (tool == "logic_analyze") keys.Add("paths");
            if (tool == "logic_evaluate" || table || (solve && mode is Answer.One or Answer.All)) keys.Add("select");
            if (mode is Answer.Table or Answer.All) keys.Add("pageSize");
            Only(args, "", keys.ToArray());
            var limits = args.ContainsKey("limits") ? Object(args["limits"], "/limits") : new();
            Only(limits, "/limits", "memoryMiB", "timeMs");
            int time = Integer(limits, "timeMs", 10000, parent: "/limits");
            int memory = Integer(limits, "memoryMiB", 256, parent: "/limits");
            var budget = new Budget(remote ? Math.Min(time, 30000) : time,
                remote ? Math.Min(memory, 256) : memory, token);
            int pageSize = Integer(args, "pageSize", 50, 1000);
            if (args.TryGetPropertyValue("stats", out var option))
            {
                if (option is not JsonValue flag || !flag.TryGetValue<bool>(out bool enabled))
                    throw new Problem("Expected a boolean.", "/stats");
                if (enabled) stats = new(budget.TimeLimitMs);
            }
            Network net;
            if (stats != null && page == null && args["network"] is JsonObject) stats.Compile.Start();
            try { net = page?.Network ?? ReadNetwork(args["network"], tool == "logic_validate", owner, budget); }
            finally { stats?.Compile.Stop(); }
            if (stats != null) stats.GateCount = net.Gates.Length;
            var result = Complete();
            if (tool == "logic_validate")
            {
                result["top"] = net.Top;
                result["inputs"] = Shapes(net.Inputs);
                result["outputs"] = Shapes(net.Outputs);
                budget.Check();
                result["networkId"] = networks.Add(owner, net, Weight(net));
            }
            else if (tool == "logic_analyze")
            {
                JsonObject deps = new();
                foreach (var (key, signal) in Select(net, args, "paths"))
                    deps[key] = JsonSerializer.SerializeToNode(net.Dependencies(signal, budget));
                result["dependsOn"] = deps;
            }
            else
            {
                var selected = Select(net, args, "select");
                var b = Bindings.Read(net, args, solve, solve || table);
                if (stats != null) stats.FreeInputBits = b.Free.Length;
                var plan = new Evaluation(net, b.Inputs, b.Free, b.Required, budget);
                if (solve || table)
                    return Enumerate(new(net, args, position, tool, strategy), mode, plan, b, selected, pageSize, budget, owner, stats);
                plan.Run(0);
                result["values"] = Bindings.Values(selected, plan, 0, budget);
            }
            if (Encoding.UTF8.GetByteCount(result.ToJsonString()) > OutputLimit) throw new LimitException("output");
            budget.Check();
            return result;
        }
        catch (NetworkException ex)
        {
            var at = ex.Location;
            var item = new JsonObject
            {
                ["code"] = "INVALID_NETWORK",
                ["message"] = ex.Message,
                ["file"] = at.File,
                ["line"] = at.Line,
                ["column"] = at.Column
            };
            if (ex.Instance != null) item["path"] = ex.Instance;
            if (at.Text == "|") item["hint"] = "Use # for bitwise OR.";
            if (at.Text == "~") item["hint"] = "Use ! for bitwise NOT.";
            if (ex is UnknownTopException)
            {
                string? example = at.Text switch
                {
                    "Add" => "FullAdder",
                    "SHA256abc" => "SHA256",
                    _ => Help.Examples.Contains(at.Text) ? at.Text : null
                };
                item["hint"] = example == null
                    ? "Include the CELL definition in network.source or network.libraries. Only std.logic is loaded automatically."
                    : $"For the bundled example use \"network\":{{\"example\":\"{example}\"}}. To edit it, get the full CELL and TOP source from logic_help with topic {example}.";
            }
            return Error(item);
        }
        catch (Problem ex) { return Error(ex.Diagnostic()); }
        catch (ArgumentException ex) when (ex.ParamName == "propertyName" || ex.ParamName == "key")
        {
            return Error(new Problem("Duplicate object property. Supply each key once.").Diagnostic());
        }
        catch (Exception ex) when (ex is LimitException or InsufficientExecutionStackException)
        {
            string reason = ex is LimitException ? ex.Message : "expansion";
            if (solve || table) return Response(mode, new(position, reason), new(), null, stats);
            return new() { ["status"] = "partial", ["stoppedBy"] = reason };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine(ex);
            return Error(new() { ["code"] = "ENGINE_ERROR", ["message"] = "Execution failed. " + ex.Message });
        }
    }

    Network ReadNetwork(JsonNode? value, bool validate, string owner, Budget budget)
    {
        if (!validate && value is JsonValue)
            return networks.Get(owner, Text(value, "/network")) ??
                throw new Problem("Submit the original source again.", "/network", "NETWORK_UNAVAILABLE");
        var bundle = Object(value, "/network");
        // Only registered example programs are allowed here. Their TOP
        // declarations stay separate from the automatically loaded std library.
        if (bundle.ContainsKey("example"))
        {
            Only(bundle, "/network", "example");
            string example = Text(bundle["example"], "/network/example");
            if (!Help.Examples.Contains(example))
                throw new Problem("Choose an example from " + string.Join(", ", Help.Examples) + ".", "/network/example");
            return Compiler.Compile(Help.Read(example), [], budget);
        }
        Only(bundle, "/network", "source", "libraries");
        string source = Text(bundle["source"], "/network/source");
        string[] libs = bundle.ContainsKey("libraries") ? Strings(bundle["libraries"], "/network/libraries") : [];
        if (libs.Length > 128 || libs.Sum(s => (long)s.Length) + source.Length > 1_000_000) throw new LimitException("expansion");
        return Compiler.Compile(source, libs, budget);
    }

    JsonObject Enumerate(Page page, Answer mode, Evaluation plan, Bindings bindings,
        Dictionary<string, Signal> selected, int pageSize, Budget budget, string owner, SearchStats? stats)
    {
        var rows = new JsonArray();
        var net = page.Network;
        bool[] verification = new bool[net.Gates.Length];
        int used = 1024;
        bool Accept(int lane)
        {
            if (mode != Answer.Table && !plan.Verify(net, bindings.Required, lane, verification))
                throw new InvalidOperationException("A candidate failed independent verification.");
            if (mode == Answer.Exists) return true;
            var row = new JsonObject
            {
                ["inputs"] = Bindings.Values(net.Inputs, plan, lane, budget),
                ["values"] = Bindings.Values(selected, plan, lane, budget)
            };
            used += Encoding.UTF8.GetByteCount(row.ToJsonString()) + 1;
            if (used > OutputLimit) return false;
            rows.Add(row);
            return true;
        }
        Outcome outcome;
        stats?.Search.Start();
        try { outcome = Search.Run(plan, mode, page.Position, pageSize, Accept, budget, page.Strategy); }
        finally { stats?.Search.Stop(); }
        string? cursor = null;
        if (outcome.Stop is "page" or "output" && rows.Count > 0 && mode is Answer.All or Answer.Table)
        {
            var next = page with { Position = outcome.Position, Args = (JsonObject)page.Args.DeepClone() };
            try { cursor = pages.Add(owner, next, Weight(net) + next.Args.ToJsonString().Length * 2L); }
            catch (LimitException) { outcome = outcome with { Stop = "memory" }; }
        }
        return Response(mode, outcome, rows, cursor, stats);
    }

    static JsonObject Response(Answer mode, Outcome result, JsonArray rows, string? cursor, SearchStats? stats)
    {
        bool complete = result.Stop == null;
        var data = new JsonObject { ["status"] = complete ? "complete" : "partial" };
        if (stats != null) data["stats"] = stats.Report(result.Backend);
        if (!complete) data["stoppedBy"] = result.Stop;
        if (cursor != null) data["cursor"] = cursor;
        if (mode != Answer.Table)
        {
            data["mode"] = mode.ToString().ToLowerInvariant();
            data["verdict"] = !complete && mode != Answer.All ? "unknown" :
                result.Position.Count > 0 ? "sat" : complete ? "unsat" : "unknown";
        }
        if (mode is Answer.All or Answer.Table || (mode == Answer.Count && complete))
            data["count"] = result.Position.Count.ToString();
        if (mode is Answer.All or Answer.Table || (mode == Answer.One && complete)) data["rows"] = rows;
        return data;
    }
}
