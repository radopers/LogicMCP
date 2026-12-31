using System.Diagnostics;
using System.Numerics;
using LogicMCP.Core;
using LogicMCP.Language;
using LogicMCP.Solvers;

// Diagnostic single runs, separate from the repeated short benchmark.
// Use --limits and optionally a list of case names.
internal static class LimitStudy
{
    public static void Run(List<(string Name, string Source, string Output, BigInteger Expected)> cases, string[] args)
    {
        Console.WriteLine("case,bits,engine,budget_ms,budget_MiB,status,count,search_ms,allocated_MiB,transforms");
        foreach (var (name, source, output, expected) in cases)
        {
            if (args.Length > 1 && !args.Contains(name)) continue;
            bool timeout = name is "Ruler5" or "Bitmap5" or "OneHot16" or "Overlap14" or "Overlap16";
            bool expansion = name is "Pal18" or "Pal20" or "Pal22" or "Parity20";
            if (!timeout && !expansion && name != "Pal30") continue;
            var net = Compiler.Compile(source);
            int bits = net.InputNames.Length;
            var inputs = new bool?[bits];
            var free = Enumerable.Range(0, bits).ToArray();
            Dictionary<int, bool> require = new() { [net.Outputs[output].Bits.Single()] = true };
            Strategy[] engines = name == "Pal30" ? [Strategy.BruteForce, Strategy.Algebraic, Strategy.Auto] :
                [Strategy.BaseFast, Strategy.Base];
            foreach (var engine in engines)
            {
                int ms = name == "Overlap16" ? 90000 : 30000;
                int[] budgets = expansion ? [256, 1024] : [256];
                foreach (int mib in budgets)
                {
                    var budget = new Budget(ms, mib);
                    var plan = new Evaluation(net, inputs, free, require, budget);
                    long bytes = GC.GetAllocatedBytesForCurrentThread();
                    long start = Stopwatch.GetTimestamp();
                    var answer = Search.Run(plan, Answer.Count, new(0,0), 1, _ => throw new Exception(), budget, engine);
                    double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    double allocated = (GC.GetAllocatedBytesForCurrentThread() - bytes) / 1048576.0;
                    if (answer.Stop == null && answer.Position.Count != expected)
                        throw new Exception($"{name} {engine}: expected {expected}, got {answer.Position.Count}");
                    string count = answer.Stop == null ? expected.ToString() : "";
                    Console.WriteLine($"{name},{bits},{engine},{ms},{mib},{answer.Stop ?? "ok"},{count},{elapsed:F3},{allocated:F2},{plan.DenseProducts}");
                }
            }
        }
    }
}
