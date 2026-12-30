using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Hosting;
using ModelContextProtocol.AspNetCore;
using System.Text.Json;
using System.Text.Json.Nodes;
using LogicMCP.Commands;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace LogicMCP.Hosting;

public static class McpHost
{
    // Serve the hand-authored schemas verbatim. In particular, nested word
    // arrays and literal patterns cannot be inferred from a C# string parameter.
    public static IMcpServerBuilder Register(IServiceCollection services, Dispatcher dispatcher, bool remote = false)
    {
        var catalog = JsonSerializer.Deserialize<ListToolsResult>(Dispatcher.Catalog, McpJsonUtilities.DefaultOptions)!;
        return services.AddMcpServer(o =>
        {
            o.ServerInfo = new Implementation { Name = "LogicMCP", Version = typeof(McpHost).Assembly.GetName().Version!.ToString(3) };
            o.ServerInstructions = """
                New to LogicMCP? Call logic_help with {} first for a working example.
                Use logic_help with {"topic":"language"} for the syntax or {"topic":"std"} for the built-in library.
                LogicMCP 0.2 describes finite acyclic Boolean networks. Example source:
                CELL Pair(A, B) -> (both, either) {
                    both = A & B
                    either = A # B
                }
                TOP Pair
                Use one equation per line. # is OR, ^ XOR and ! complement. Bit 0 is least significant.
                Use {"network":{"example":"GolombRuler"}} with logic_validate to check a built-in program.
                For a custom network, send the entire CELL and TOP in network.source.
                logic_solve needs network, inputs, require and mode. Only a continuation takes cursor alone.
                Inputs must be explicit. Use "?" for free inputs. Check status before claiming completeness.
                """;
        })
        .WithListResourcesHandler((_, _) => ValueTask.FromResult(Reference.List()))
        .WithReadResourceHandler((request, _) => ValueTask.FromResult(Reference.Read(request.Params!.Uri)))
        .WithListToolsHandler((_, _) => ValueTask.FromResult(catalog))
        .WithCallToolHandler(async (request, token) =>
        {
            var call = request.Params!;
            if (!Dispatcher.Tools.Contains(call.Name))
                throw new McpProtocolException("Unknown tool " + call.Name, McpErrorCode.InvalidParams);
            var arguments = new JsonObject();
            if (call.Arguments != null)
                foreach (var pair in call.Arguments) arguments.Add(pair.Key, JsonNode.Parse(pair.Value.GetRawText()));
            var owner = remote
                ? "key:" + (request.JsonRpcRequest.Context?.User?.Identity?.Name
                    ?? throw new InvalidOperationException("Missing API key identity."))
                : "mcp:" + request.Server.SessionId;
            var answer = await dispatcher.RunAsync(call.Name, arguments, token, owner);
            return new CallToolResult
            {
                IsError = answer["status"]!.ToString() == "error",
                StructuredContent = JsonSerializer.SerializeToElement(answer),
                // A text-only client should see readable code, including real newlines.
                Content = [new TextContentBlock
                {
                    Text = call.Name == "logic_help" && answer["text"] is JsonNode text
                        ? text.GetValue<string>() : answer.ToJsonString()
                }]
            };
        });
    }

    public static WebApplication Http(Dispatcher dispatcher, ListenerOptions options)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = Environments.Production
        });
        // Do not let appsettings or environment configuration add other listening sockets.
        builder.Configuration.Sources.Clear();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Limits.MaxRequestBodySize = 4 * 1024 * 1024;
            k.Limits.MaxConcurrentConnections = 128;
            k.Listen(options.Address, options.Port, socket =>
            {
                if (options.Certificate != null)
                    socket.UseHttps(options.Certificate, Environment.GetEnvironmentVariable("LOGICMCP_PFX_PASSWORD"));
            });
        });
        Register(builder.Services, dispatcher, options.Remote)
            .WithHttpTransport(o => o.SessionMode = HttpServerSessionMode.Stateless);
        if (options.Remote)
        {
            builder.Services.AddRateLimiter(limits =>
            {
                limits.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                limits.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                    PartitionedRateLimiter.Create<HttpContext, string>(_ =>
                        RateLimitPartition.GetConcurrencyLimiter("all", _ => new() { PermitLimit = 8 })),
                    PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
                        RateLimitPartition.GetFixedWindowLimiter(ctx.User.Identity!.Name!, _ =>
                            new() { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) })));
            });
        }
        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            var req = context.Request;
            bool validHost = options.PublicUrl is Uri url
                ? string.Equals(req.Host.Host, url.Host, StringComparison.OrdinalIgnoreCase)
                    && (req.Host.Port ?? 443) == url.Port
                : req.Host.Host is "127.0.0.1" or "localhost";
            if (!validHost || (req.Headers.ContainsKey("Origin") &&
                !string.Equals(req.Headers.Origin.ToString(), options.Origin, StringComparison.OrdinalIgnoreCase)))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            if (options.Remote)
            {
                var auth = req.Headers.Authorization.ToString();
                var client = auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                    ? options.Authenticate(auth[7..]) : null;
                if (client == null)
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    context.Response.Headers.WWWAuthenticate = "Bearer";
                    return;
                }
                context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, client)], "Bearer"));
                context.Response.Headers.CacheControl = "no-store";
            }
            await next();
        });
        if (options.Remote) app.UseRateLimiter();
        app.MapMcp("/mcp");
        return app;
    }
}
