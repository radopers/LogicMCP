using System.Text.Json;
using System.Text.Json.Nodes;
using LogicMCP.Core;
namespace LogicMCP.Commands;

internal sealed class Problem(string message, string pointer = "", string code = "INVALID_ARGUMENT", string? hint = null)
    : Exception(message)
{
    public JsonObject Diagnostic()
    {
        var item = new JsonObject { ["code"] = code, ["message"] = Message, ["pointer"] = pointer };
        if (hint != null) item["hint"] = hint;
        return item;
    }
}
internal static class Arguments
{
    public static JsonObject Object(JsonNode? node, string path)
        => node as JsonObject ?? throw new Problem("Expected an object.", path);
    public static string Text(JsonNode? node, string path)
        => node is JsonValue v && v.TryGetValue<string>(out var s) && s.Length > 0 ? s :
            throw new Problem("Expected a nonempty string.", path);
    public static string Pointer(string parent, string field)
        => parent + "/" + field.Replace("~", "~0").Replace("/", "~1");

    public static int Integer(JsonObject obj, string field, int fallback, int max = int.MaxValue, string parent = "")
    {
        if (!obj.TryGetPropertyValue(field, out var node)) return fallback;
        if (node?.GetValueKind() == JsonValueKind.Number && int.TryParse(node.ToString(), out int n) && n >= 1 && n <= max) return n;
        throw new Problem($"Expected an integer between 1 and {max}.", Pointer(parent, field));
    }
    public static void Only(JsonObject obj, string parent, params string[] keys)
    {
        foreach (var (name, _) in obj) if (!keys.Contains(name)) throw new Problem($"Unexpected field '{name}'.", Pointer(parent, name));
    }
    public static string[] Strings(JsonNode? value, string key)
    {
        if (value is not JsonArray a) throw new Problem("Expected an array.", key);
        return a.Select((x, i) => Text(x, key + "/" + i)).ToArray();
    }

    public static Signal Find(Network net, string path, bool outputOnly = false, string keyName = "select")
    {
        Problem Bad() => new($"Invalid signal path '{path}'.", outputOnly ? "/require" : "/" + keyName, "UNKNOWN_PATH");
        int index = path.IndexOf('[', path.LastIndexOf('.') + 1);
        var key = index < 0 ? path : path[..index];
        Signal? signal = net.Outputs.GetValueOrDefault(key);
        if (!outputOnly) signal ??= net.Inputs.GetValueOrDefault(key) ?? net.Paths.GetValueOrDefault(key);
        if (signal == null) throw Bad();
        bool sliced = false;
        while (index >= 0 && index < path.Length)
        {
            if (sliced || path[index] != '[') throw Bad();
            int end = path.IndexOf(']', index);
            if (end < 0) throw Bad();
            string[] args = path[(index + 1)..end].Split(':');
            if (args.Length > 2 || args.Any(x => x.Length == 0 || !x.All(char.IsAsciiDigit) || !int.TryParse(x, out _))) throw Bad();
            try
            {
                sliced = args.Length == 2;
                int hi = int.Parse(args[0]);
                signal = sliced ? signal.Slice(hi, int.Parse(args[1])) : signal.Element(hi);
            }
            catch (ArgumentOutOfRangeException) { throw Bad(); }
            index = end + 1;
        }
        return signal;
    }

    public static Dictionary<string, Signal> Select(Network n, JsonObject args, string key)
    {
        if (key == "select" && !args.ContainsKey(key)) return n.Outputs;
        var names = Strings(args[key], "/" + key);
        if (key == "paths" && names.Length == 0) throw new Problem("Specify at least one path.", "/paths");
        Dictionary<string, Signal> selected = [];
        foreach (var name in names)
            if (!selected.TryAdd(name, Find(n, name, keyName: key))) throw new Problem("Duplicate path " + name, "/" + key);
        return selected;
    }
}
