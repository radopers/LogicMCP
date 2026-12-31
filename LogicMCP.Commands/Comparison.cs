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

// Desktop experiments are outside the MCP contract. Each solver owns its
// evaluation buffers and budget. Timings include request setup.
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
        if (!race)
        {
            // Sequential trials avoid charging a solver for time queued behind
            // the dispatcher's two workers. Compare only conclusive results.
            var trials = new List<Trial>();
            Trial? reference = null;
            foreach (var engine in new[] { Strategy.BruteForce, Strategy.Base, Strategy.BaseFast, Strategy.Algebraic })
            {
                var trial = await Run(engine, (JsonObject)args.DeepClone()).ConfigureAwait(false);
                trials.Add(trial);
                if (trial.Answer["status"]?.ToString() == "error") return (trial.Answer, trial.Description);
                if (!trial.Complete) continue;
                if (reference != null) CheckAgreement(reference, trial);
                reference ??= trial;
            }
            return ((reference ?? trials[0]).Answer, string.Join("   ·   ", trials.Select(t => t.Description)));
        }

        var brute = Run(Strategy.BruteForce, (JsonObject)args.DeepClone());
        var symbolic = Run(Strategy.Algebraic, (JsonObject)args.DeepClone());
        var finished = await Task.WhenAny(brute, symbolic).ConfigureAwait(false);
        var first = await finished.ConfigureAwait(false);
        var pending = finished == brute ? symbolic : brute;
        if (first.Complete && !pending.IsCompleted)
        {
            stop.Cancel();
            try { await pending.ConfigureAwait(false); }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { }
            cancellation.ThrowIfCancellationRequested();
            return (first.Answer, first.Description + " won");
        }
        var second = await pending.ConfigureAwait(false);
        if (first.Complete && second.Complete) CheckAgreement(first, second);
        var best = first.Complete ? first : second;
        return (best.Answer, first.Description + "   ·   " + second.Description);
    }
    static void CheckAgreement(Trial first, Trial second)
    {
        foreach (string field in new[] { "count", "verdict", "rows" })
            if (!JsonNode.DeepEquals(first.Answer[field], second.Answer[field]))
                throw new InvalidOperationException($"{first.Engine} and {second.Engine} disagree on {field}. Discard both answers.");
    }
}
