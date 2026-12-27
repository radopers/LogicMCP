using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace LogicMCP.Hosting;

// Public origin and local socket are separate. Plain HTTP always stays on loopback.
public sealed class ListenerOptions
{
    public const string Usage = """
        --http [--port 52742]
        --http --public-url https://mcp.example.org --keys FILE [--port 52742]
        --http --public-url https://host.example.org:52742 --keys FILE --listen 0.0.0.0 --pfx FILE
        Use an HTTPS origin without /mcp. For a password-protected PFX set LOGICMCP_PFX_PASSWORD.
        """;

    public static ListenerOptions Local { get; } = new();
    public IPAddress Address { get; private init; } = IPAddress.Loopback;
    public int Port { get; private init; } = 52742;
    public Uri? PublicUrl { get; private init; }
    public string? Certificate { get; private init; }
    public bool Remote => PublicUrl != null;
    public string Origin => PublicUrl?.GetLeftPart(UriPartial.Authority) ?? $"http://127.0.0.1:{Port}";
    public string Endpoint => Origin + "/mcp";
    readonly HashSet<string> clients = new(StringComparer.Ordinal);

    private ListenerOptions() { }

    public static ListenerOptions Parse(string[] args)
    {
        if (args is not ["--http", ..] || args.Length % 2 != 1) throw new ArgumentException(Usage);
        var values = new Dictionary<string, string>();
        for (int i = 1; i < args.Length; i += 2)
        {
            if (args[i] is not ("--port" or "--public-url" or "--keys" or "--listen" or "--pfx")
                || string.IsNullOrWhiteSpace(args[i + 1]) || args[i + 1].StartsWith("--")
                || !values.TryAdd(args[i], args[i + 1])) throw new ArgumentException(Usage);
        }

        if (!int.TryParse(values.GetValueOrDefault("--port", "52742"), out int port) || port is < 1 or > 65535)
            throw new ArgumentException("The port must be between 1 and 65535.");
        if (values.Keys.All(k => k == "--port")) return new() { Port = port };

        if (!values.TryGetValue("--keys", out var path)
            || !Uri.TryCreate(values.GetValueOrDefault("--public-url"), UriKind.Absolute, out var url)
            || url.Scheme != "https" || url.Port < 1 || url.UserInfo != "" || url.PathAndQuery != "/"
            || url.Fragment != "" || url.Host is "0.0.0.0" or "[::]" || url.HostNameType == UriHostNameType.Basic)
            throw new ArgumentException(Usage);

        var address = IPAddress.Loopback;
        var pfx = values.GetValueOrDefault("--pfx");
        if (pfx != null || values.ContainsKey("--listen"))
        {
            if (pfx == null || values.ContainsKey("--port") ||
                !IPAddress.TryParse(values.GetValueOrDefault("--listen"), out address))
                throw new ArgumentException(Usage);
            port = url.Port;
        }
        var options = new ListenerOptions { Address = address, Port = port, PublicUrl = url, Certificate = pfx };
        foreach (var line in File.ReadLines(path))
        {
            string key = line.Trim();
            if (key.Length == 0) continue;
            if (!ValidKey(key) || !options.clients.Add(Fingerprint(key)))
                throw new ArgumentException("Use one unique 64-digit hexadecimal API key per line.");
        }
        if (options.clients.Count == 0) throw new ArgumentException("The API key file is empty.");
        return options;
    }

    static bool ValidKey(string key) => key.Length == 64 && key.All(char.IsAsciiHexDigit);
    static string Fingerprint(string key) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(key)));

    internal string? Authenticate(string key)
    {
        if (!ValidKey(key)) return null;
        string id = Fingerprint(key);
        return clients.Contains(id) ? id : null;
    }
}
