using LogicMCP.Commands;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace LogicMCP.Hosting;

// Only compiled-in documentation is accessible. A resource URI can never
// cause the server to open a client-supplied path on the user's computer.
internal static class Reference
{
    static readonly Dictionary<string, string> assets = Help.Topics.ToDictionary(p => p.Value, p => p.Key);

    static string Mime(string file) => file.EndsWith(".md") ? "text/markdown" : "text/plain";

    public static ListResourcesResult List() => new()
    {
        Resources = assets.OrderBy(x => x.Key).Select(x => new Resource
        {
            Uri = x.Key,
            Name = x.Key[(x.Key.LastIndexOf('/') + 1)..],
            MimeType = Mime(x.Key)
        }).ToList()
    };

    public static ReadResourceResult Read(string uri)
    {
        if (!assets.TryGetValue(uri, out var name)) throw new McpProtocolException("Unknown LogicMCP reference.", McpErrorCode.InvalidParams);
        return new() { Contents = [new TextResourceContents { Uri = uri, MimeType = Mime(uri), Text = Help.Read(name) }] };
    }
}
