using System.Text.Json.Nodes;

namespace LogicMCP.Commands;

/// <summary>The help tool, read-only MCP resources and desktop examples all
/// read the same embedded files. Only the names in this table are accepted.</summary>
public static class Help
{
    public const string Start = "quickstart";
    public static readonly IReadOnlyDictionary<string, string> Topics = new Dictionary<string, string>
    {
        [Start] = "logicmcp://docs/quickstart.md",
        ["language"] = "logicmcp://docs/language.md",
        ["std"] = "logicmcp://lib/std.logic",
        ["grammar"] = "logicmcp://docs/Grammar.ebnf",
        ["interface"] = "logicmcp://docs/interface.md",
        ["GolombRuler"] = "logicmcp://examples/GolombRuler.logic",
        ["GolombRulerBLB"] = "logicmcp://examples/GolombRulerBLB.logic",
        ["FullAdder"] = "logicmcp://examples/FullAdder.logic",
        ["Countdown"] = "logicmcp://examples/Countdown.logic",
        ["WordOps"] = "logicmcp://examples/WordOps.logic",
        ["PalCount"] = "logicmcp://examples/PalCount.logic",
        ["SHA256"] = "logicmcp://examples/SHA256.logic"
    };

    // The first example is the workbench's startup network.
    public static IReadOnlyList<string> Examples { get; } = Topics
        .Where(pair => pair.Value.StartsWith("logicmcp://examples/", StringComparison.Ordinal))
        .Select(pair => pair.Key).ToArray();

    public static string Read(string topic)
    {
        if (!Topics.TryGetValue(topic, out var uri))
            throw new Problem("Choose a help topic from " + string.Join(", ", Topics.Keys) + ".", "/topic");
        if (topic == "std") return Language.Parser.StandardLibrary;
        string file = uri[(uri.LastIndexOf('/') + 1)..];
        using var reader = new StreamReader(typeof(Help).Assembly.GetManifestResourceStream(file)!);
        return reader.ReadToEnd();
    }

    internal static JsonObject Answer(JsonObject args)
    {
        Arguments.Only(args, "", "topic");
        string topic = args.ContainsKey("topic") ? Arguments.Text(args["topic"], "/topic") : Start;
        string text = Read(topic);
        return new() { ["status"] = "complete", ["topic"] = topic, ["uri"] = Topics[topic], ["text"] = text };
    }
}
