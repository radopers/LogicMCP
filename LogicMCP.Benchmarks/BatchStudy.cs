using System.Diagnostics;
using System.Numerics;
using LogicMCP.Core;
using LogicMCP.Language;
using LogicMCP.Solvers;

// Change only the batching switch. Both legs use the same JIT and runtime.
internal static class BatchStudy
{
    public static void Run(List<(string Name, string Source, string Output, BigInteger Expected)> cases)
    {
        if (!Vector.IsHardwareAccelerated) throw new NotSupportedException("Vector hardware required for this comparison.");
        Console.WriteLine("case,engine,backend,allow_vectors,pair,count,search_us");
        foreach (var (name, source, output, expected) in cases)
        {
            var net = Compiler.Compile(source);
            int bits = net.InputNames.Length;
            var inputs = new bool?[bits];
            var free = Enumerable.Range(0, bits).ToArray();
            Dictionary<int, bool> require = new() { [net.Outputs[output].Bits.Single()] = true };
            var engine = name == "Pal30" ? Strategy.Auto : Strategy.BruteForce;
            int pairs = bits == 24 ? 3 : 60;
            for (int pair = 0; pair <= pairs; pair++)
                for (int leg = 0; leg < 2; leg++)
                {
                    bool enabled = ((pair + leg) & 1) == 0;
                    var budget = new Budget(120000);
                    var plan = new Evaluation(net, inputs, free, require, budget) { AllowVectorBatches = enabled };
                    long start = Stopwatch.GetTimestamp();
                    var result = Search.Run(plan, Answer.Count, new(0,0), 1, _ => throw new Exception(), budget, engine);
                    double us = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                    if (result.Stop != null || result.Position.Count != expected ||
                        result.Backend != (engine == Strategy.Auto ? Backend.Algebraic : Backend.BitParallel))
                        throw new Exception($"{name} {engine}: unexpected {result}");
                    if (pair != 0)
                        Console.WriteLine($"{name},{engine},{result.Backend},{enabled},{pair},{expected},{us:F2}");
                }
        }
    }
}
