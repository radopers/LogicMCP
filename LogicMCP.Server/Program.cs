using LogicMCP.Commands;
using LogicMCP.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

if (args is ["--help" or "-h"])
{
    Console.WriteLine("Run with no arguments for stdio, or use:");
    Console.WriteLine(ListenerOptions.Usage);
}
else if (args.Length != 0)
{
    try
    {
        var listener = ListenerOptions.Parse(args);
        await using var app = McpHost.Http(new Dispatcher(listener.Remote), listener);
        await app.StartAsync();
        Console.Error.WriteLine($"LogicMCP {listener.Endpoint} (listening on {listener.Address}:{listener.Port})");
        await app.WaitForShutdownAsync();
    }
    catch (Exception e)
    {
        Console.Error.WriteLine(e.GetBaseException().Message);
        Environment.ExitCode = 1;
    }
}
else
{
    var builder = Host.CreateApplicationBuilder();
    builder.Logging.ClearProviders();
    builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
    builder.Logging.SetMinimumLevel(LogLevel.Warning);
    McpHost.Register(builder.Services, new Dispatcher()).WithStdioServerTransport();
    using var host = builder.Build();
    await host.RunAsync();
}
