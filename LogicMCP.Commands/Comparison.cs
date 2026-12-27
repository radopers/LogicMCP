using System.Diagnostics;
using System.Text.Json.Nodes;
using LogicMCP.Solvers;
namespace LogicMCP.Commands;

public sealed record Trial(Strategy Engine, JsonObject Answer, TimeSpan Time)
{
    public bool Complete => Answer["status"]?.ToString() == "complete";
    public string Description => $"{Engine} {Time.TotalMilliseconds:0.##} ms" +
        (Complete ? "" : " (" + (Answer["stoppedBy"] ?? Answer["status"]) + ")");
}

// Desktop experiments are outside the five-tool contract. Each solver owns its
// evaluation buffers and budget. Only the immutable compiled network is shared.
public static class Comparison
{
    public static async Task<(JsonObject Result, string Timing)> RunAsync(Dispatcher dispatcher,
        JsonObject args, bool race, CancellationToken cancellation)
    {
        if (args["mode"]?.ToString() is not ("count" or "exists" or "one"))
            throw new ArgumentException("Compare supports count, exists and one.");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        async Task<Trial> Run(Strategy engine, JsonObject request)
        {
            long start = Stopwatch.GetTimestamp();
            var answer = await dispatcher.RunAsync("logic_solve", request, stop.Token, strategy: engine).ConfigureAwait(false);
            return new(engine, answer, Stopwatch.GetElapsedTime(start));
        }
        var brute = Run(Strategy.BruteForce, (JsonObject)args.DeepClone());
        var symbolic = Run(Strategy.Algebraic, (JsonObject)args.DeepClone());
        var finished = await Task.WhenAny(brute, symbolic).ConfigureAwait(false);
        var first = await finished.ConfigureAwait(false);
        var pending = finished == brute ? symbolic : brute;
        if (race && first.Complete && !pending.IsCompleted)
        {
            stop.Cancel();
            try { await pending.ConfigureAwait(false); }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { }
            cancellation.ThrowIfCancellationRequested();
            return (first.Answer, first.Description + " won");
        }
        var second = await pending.ConfigureAwait(false);
        if (first.Complete && second.Complete &&
          (!JsonNode.DeepEquals(first.Answer["count"], second.Answer["count"]) ||
           !JsonNode.DeepEquals(first.Answer["verdict"], second.Answer["verdict"])))
            throw new InvalidOperationException("The solvers disagree. Discard both answers.");
        var best = first.Complete ? first : second;
        return (best.Answer, first.Description + "   ·   " + second.Description);
    }
}
