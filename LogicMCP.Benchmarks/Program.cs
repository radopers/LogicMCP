using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using LogicMCP.Core;
using LogicMCP.Language;
using LogicMCP.Solvers;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
static string Example(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Examples", name + ".logic"));
static string Test(int n, string expression) => $"CELL T(x[{n}]) -> (ok) {{\nok = {expression}\n}}\nTOP T";

static int RotateByte(int x, int k) => ((x << k) | (x >> (8 - k))) & 255;
int carryBoth = Enumerable.Range(0, 256).Count(x => ((x + RotateByte(x, 3)) & (x + RotateByte(x, 1)) & 128) != 0);
var cases = new List<(string Name, string Source, string Output, BigInteger Expected)>
{
    ("WordOps", Example("WordOps"), "single", 20),
    ("Pal8", Example("PalCount"), "pal", 16),
    ("Carry4", Example("FullAdder"), "Cout", 256),
    ("Countdown", Example("Countdown"), "valid", 70),
    ("Ruler5", Example("GolombRuler"), "valid", 4),
    ("Bitmap5", Example("GolombRulerBLB").Replace("6, 15, 25", "4, 7, 11"), "valid", 4),
    ("Pal16", Example("PalCount").Replace("TOP PalCount<4>", "TOP PalCount<8>"), "pal", 256),
    ("Pal18", Example("PalCount").Replace("TOP PalCount<4>", "TOP PalCount<9>"), "pal", 512),
    ("Pal20", Example("PalCount").Replace("TOP PalCount<4>", "TOP PalCount<10>"), "pal", 1024),
    ("Pal22", Example("PalCount").Replace("TOP PalCount<4>", "TOP PalCount<11>"), "pal", 2048),
    ("Pal24", Example("PalCount").Replace("TOP PalCount<4>", "TOP PalCount<12>"), "pal", 4096),
    ("Parity16", Test(16, "parity(x)"), "ok", 32768),
    ("Parity20", Test(20, "parity(x)"), "ok", 524288),
    ("Carry8", Example("FullAdder").Replace("TOP Add<4>", "TOP Add<8>"), "Cout", 65536),
    ("OneHot16", Test(16, "oneHot(x)"), "ok", 16),
    ("Zeroes96", Test(96, "!any(x)"), "ok", 1),
    ("Parity96", Test(96, "parity(x)"), "ok", BigInteger.One << 95),
    ("Rotate8", Test(8, "(x + rotl(x, 3))[7] & (x + rotl(x, 1))[7]"), "ok", carryBoth),
    ("Rotate96", Test(96, "(x[7:0] + rotl(x[7:0], 3))[7] & (x[7:0] + rotl(x[7:0], 1))[7]"), "ok", (BigInteger)carryBoth << 88),
    ("Sparse96", Test(96, "(x[95] & x[42]) # (x[1] & x[0])"), "ok", 7 * (BigInteger.One << 92)),
    ("Mixed96", Test(96, "parity(x[95:48]) & !parity(x[47:0])"), "ok", BigInteger.One << 94),
    ("Bitmap7", Example("GolombRulerBLB"), "valid", 10)
};
foreach (int n in new[] { 6, 8, 10, 12, 14, 16 })
    cases.Insert(cases.Count - 1, ($"Overlap{n}", Test(n, $"parity(x) & parity(x[{n-2}:0])"), "ok", 1 << (n-2)));

Console.Error.WriteLine($"{Environment.Version} {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture} Vector width {Vector<ulong>.Count * 64} bits, hardware acceleration {Vector.IsHardwareAccelerated}");
bool rulers = args.Contains("--rulers");
bool pal30 = args.Contains("--pal30");
bool batches = args.Contains("--batches");
if (rulers || batches)
{
    cases.RemoveAll(c => c.Name is not ("Ruler5" or "Bitmap5" or "Bitmap7"));
    cases.Add(("Ruler7", Example("GolombRuler").Replace("TOP GolombRuler<4, 3, 11>", "TOP GolombRuler<6, 4, 25>"), "valid", 10));
}
if (batches)
{
    cases.Add(("Pal30", Example("PalCount").Replace("TOP PalCount<4>", "TOP PalCount<15>"), "pal", 32768));
    BatchStudy.Run(cases);
    return;
}
if (pal30)
{
    cases.Clear();
    cases.Add(("Pal30", Example("PalCount").Replace("TOP PalCount<4>", "TOP PalCount<15>"), "pal", 32768));
}
if (args.Contains("--limits"))
{
    cases.Add(("Pal30", Example("PalCount").Replace("TOP PalCount<4>", "TOP PalCount<15>"), "pal", 32768));
    LimitStudy.Run(cases, args);
    return;
}
Console.WriteLine("case,bits,engine,backend,status,count,median_us,min_us,max_us,bytes,runs,transforms");
foreach (var (name, source, output, expected) in cases)
{
    if (!rulers && !pal30 && args.Length > 0 && !args.Contains(name)) continue;
    var net = Compiler.Compile(source);
    int bits = net.InputNames.Length;
    bool?[] inputs = new bool?[bits];
    var free = Enumerable.Range(0, bits).ToArray();
    Dictionary<int,bool> require = new() { [net.Outputs[output].Bits.Single()] = true };
    bool verified = false;
    Strategy[] selections = rulers ? [Strategy.BruteForce, Strategy.BaseFast, Strategy.Algebraic] :
        pal30 ? [Strategy.Auto] : Enum.GetValues<Strategy>();
    foreach (var engine in selections)
    {
        int limit = rulers ? 120000 : bits > 32 ? 300 : name == "Bitmap7" ? 60000 : 1500;
        var samples = new List<(double Us, long Bytes)>();
        int runs = 0, dense = 0;
        double elapsed = 0;
        Outcome Run()
        {
            var budget = new Budget(limit, 256);
            var plan = new Evaluation(net, inputs, free, require, budget);
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            var result = Search.Run(plan, Answer.Count, new(0,0), 1, _ => throw new Exception(), budget, engine);
            double us = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            if (pal30 && (result.Stop != null || result.Backend != Backend.Algebraic || plan.DenseProducts > 0))
                throw new Exception("Pal30 did not finish on the expected algebraic path.");
            dense = plan.DenseProducts;
            elapsed += us;
            samples.Add((us, GC.GetAllocatedBytesForCurrentThread() - bytes));
            if (result.Stop == null && result.Position.Count != expected)
                throw new Exception($"{name} {engine}: expected {expected}, got {result.Position.Count}");
            return result;
        }

        var answer = Run();
        if (answer.Stop == null || rulers && answer.Stop == "expansion")
        {
            var initial = answer.Stop;
            double warm = samples[0].Us;
            samples.Clear();
            elapsed = 0;
            int reps = pal30 ? 31 : rulers ? (warm >= 100000 ? 5 : 11) : warm >= 100000 ? 3 : 11;
            do
            {
                answer = Run();
                if (answer.Stop != initial) throw new Exception($"{name} {engine}: inconsistent stop reason.");
                runs++;
            } while (runs < reps || runs < 501 && elapsed < 5000);
        }
        samples.Sort();
        var median = samples[samples.Count / 2];
        double medianUs = (median.Us + samples[(samples.Count - 1) / 2].Us) / 2;
        verified |= answer.Stop == null;
        string count = answer.Stop == null ? expected.ToString() : "";
        Console.WriteLine($"{name},{bits},{engine},{answer.Backend},{answer.Stop ?? "ok"},{count},{medianUs:F2},{samples[0].Us:F2},{samples[^1].Us:F2},{median.Bytes},{samples.Count},{dense}");
    }
    if (!verified) throw new Exception($"{name}: no solver completed.");
}
