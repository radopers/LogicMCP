# Solver measurements

**[Start with the v0.3.0 results](Release-0.3.0.md)** for both seven-mark rulers, the SIMD comparison, current expansion limits and release verification.

## Original four-solver study before the final limit changes

Measured on 31 December 2026 in the local development tree after v0.2.1. [Measurement data](results.csv) · [Original v0.2.1 measurements](baseline-0.2.1.csv) · [Benchmark source](Program.cs) · [Agreement tests](../LogicMCP.Tests/SolverAgreement.cs)

Auto completed all 28 counting problems. The four forced solvers completed 81 of 112 trials. Every completed trial agreed with its expected count. The other 31 trials stopped at a time or expansion limit. These data describe this machine, these circuits and these limits.

See the [longer trials and memory experiments](Limits.md) for the separate effects of time, allocation budgets and polynomial size. The following table keeps the original short-run results.

## What to choose

- **Brute force** won the small mixed circuits and both five-mark ruler formulations. It was the only forced solver to complete the seven-mark bitmap ruler. Vectorization cut that count from 8.35 s to 2.19 s (3.8×) relative to the original 64-lane implementation. The separate MCP check compared all ten assignments against the arithmetic ruler formulation.
- **Base** is the direct multiplication reference. It works well on sparse expressions. On Sparse96 both Base variants took 1.5 µs, and neither used a transform.
- **Base fast** helped when two large polynomials shared variables. On Overlap12 the last product took the transform path. The entire solve fell from 239.4 ms to 0.966 ms (248× over Base). Extended and brute force were both faster still. On Rotate96, eight active inputs plus 88 irrelevant free inputs, Base fast won at 85.2 µs against 209.4 µs for Base and 345.3 µs for Extended. On Rotate8, the same function without spectator inputs, brute force finished in 0.7 µs. Extra variables matter very differently to these solvers.
- **Extended** is the best starting point for wide parity, complemented literals and products of parity conditions. Parity96 fell from 3.76 ms to 30.1 µs (125×). Mixed96 previously exceeded the expansion guard and now finishes in 31.8 µs. On the palindrome flag, brute force led at 16 and 18 bits, the results were close at 20 bits and Extended led at 22 and 24 bits. At 24 bits the original Auto needed 118 ms after fallback. The new Auto needed 1.27 ms.
- **Auto** uses a conservative heuristic in [Search.cs](../LogicMCP.Solvers/Search.cs). Below 16 bits it enumerates. For up to 512 folded gates it examines the goal's dependencies. With at most eight active inputs and multiple AND/OR gates it uses Base fast, bounding each polynomial to 256 possible keys. With at most one AND/OR gate it favors Extended. Otherwise it tries Extended from 20 bits, with enumeration on expansion. A single-witness request can finish in the first 64 rows before symbolic processing. All-rows queries always enumerate. These thresholds are empirical. Benchmark counts cannot predict the location of a first witness.

## Count results

Median **microseconds per search**. Bold marks the lowest observed median among the four forced engines. Small differences can be noise. The last column counts actual subset-transform products in Base fast. A dash means zero. `time` and `expansion` are incomplete trials. Their elapsed times in the CSV are time to stop, never a solution time.

| Case | Free bits | Count | Brute | Base | Base fast | Extended | Auto | Transforms |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| WordOps | 6 | 20 | **0.2** | 87.15 | 45.4 | 141.7 | 0.2 | 1 |
| Pal8 | 8 | 16 | **0.6** | 24 | 24.4 | 12.4 | 0.6 | – |
| Carry4 | 9 | 256 | **0.7** | 23.8 | 23.8 | 69.1 | 0.7 | – |
| Countdown | 11 | 70 | **2.3** | 654.5 | 110.9 | 40.9 | 2.2 | 4 |
| Ruler5 | 12 | 4 | **24.3** | time | 56959.4 | expansion | 24.6 | 215 |
| Bitmap5 | 12 | 4 | **46.6** | time | 177875.4 | expansion | 46.7 | 528 |
| Pal16 | 16 | 256 | **18** | 7043.9 | 7231.8 | 93.8 | 18.3 | – |
| Pal18 | 18 | 512 | **74.2** | expansion | expansion | 163.9 | 73.95 | – |
| Pal20 | 20 | 1024 | 315.3 | expansion | expansion | **293.1** | 292 | – |
| Pal22 | 22 | 2048 | 1330.4 | expansion | expansion | **600.7** | 660.7 | – |
| Pal24 | 24 | 4096 | 6071.9 | expansion | expansion | **1274.2** | 1268 | – |
| Parity16 | 16 | 32768 | 16.9 | 11170.6 | 10366.8 | **3.7** | 3.9 | – |
| Parity20 | 20 | 524288 | 319.8 | expansion | expansion | **4.8** | 4.9 | – |
| Carry8 | 17 | 65536 | **40.5** | 2297.3 | 2438.6 | 544.4 | 40.45 | – |
| OneHot16 | 16 | 16 | **54.3** | time | 47626.6 | 145 | 54.5 | 13 |
| Zeroes96 | 96 | 1 | time | expansion | expansion | **2.9** | 3.3 | – |
| Parity96 | 96 | 2⁹⁵ | time | expansion | expansion | **30.1** | 30.2 | – |
| Rotate8 | 8 | 87 | **0.7** | 200 | 78.6 | 333.8 | 0.7 | 1 |
| Rotate96 | 96 | 87 × 2⁸⁸ | time | 209.4 | **85.2** | 345.3 | 84.9 | 1 |
| Sparse96 | 96 | 7 × 2⁹² | time | **1.5** | **1.5** | 3.9 | 1.7 | – |
| Mixed96 | 96 | 2⁹⁴ | time | expansion | expansion | **31.8** | 30.8 | – |
| Overlap6 | 6 | 16 | **0.1** | 65.65 | 18.2 | 2.7 | 0.1 | 1 |
| Overlap8 | 8 | 64 | **0.3** | 969 | 49.3 | 3.2 | 0.3 | 1 |
| Overlap10 | 10 | 256 | **0.4** | 15190 | 197.15 | 3.7 | 0.4 | 1 |
| Overlap12 | 12 | 1024 | **1.1** | 239398.1 | 965.5 | 4.2 | 1.1 | 1 |
| Overlap14 | 14 | 4096 | **4.1** | time | 3362.4 | 4.5 | 4.1 | 1 |
| Overlap16 | 16 | 16384 | 17.5 | time | 14972.7 | **5** | 5.2 | 1 |
| Bitmap7 | 24 | 10 | **2187407.5** | expansion | expansion | expansion | 2027465.6 | – |

| Selection | Complete | Expansion | Time |
|---|---:|---:|---:|
| Brute force | 23 | 0 | 5 |
| Base | 14 | 9 | 5 |
| Base fast | 19 | 9 | 0 |
| Extended | 25 | 3 | 0 |
| Auto | 28 | 0 | 0 |

## What the cases measure

All inputs are free and each named output is required to equal one. WordOps tests `single`, Carry tests the final carry of a 4- or 8-bit adder with carry-in, Countdown tests `valid`, Pal tests only the palindrome flag, and the rulers test `valid`. Ruler5 uses arithmetic distances. Bitmap5 and Bitmap7 use the BLB distance map.

Overlap requires odd parity on the full word and on the prefix without the top bit. Exactly a quarter of all words meet both conditions. Mixed96 requires odd and even parity on disjoint halves. Sparse96 accepts either of two disjoint positive input pairs. Rotate tests the high bits of two byte additions with rotated copies. A separate integer loop checks the 256 possible bytes. Zeroes96 accepts only the zero word. OneHot16 accepts one set bit. All benchmark inputs and formulas are in [Program.cs](Program.cs).

## Arithmetic and correctness

Base uses arbitrary-precision integer coefficients and masks. Multiplying monomials takes their set union. Base fast changes only multiplication. It estimates pair work against the size of the active subset lattice, caps transforms at 16 variables, maps scattered positions to local indices, evaluates with subset zeta, multiplies pointwise, then inverts with Möbius. Both operands are Boolean gate outputs. Intermediate transform entries are finite differences of at most 65,536 Boolean values, so checked signed 32-bit arithmetic suffices here. This bound would not hold for arbitrary integer polynomials. Base variants stop if any polynomial exceeds 131,072 terms.

Extended stores integer numerators with a shared power-of-two denominator. The identity `1 - 2(a XOR b) = (1 - 2a)(1 - 2b)` reduces a parity chain to a signed product. Squaring a signed factor gives one. Positive and complemented factors still annihilate each other. Equal terms always combine. Optional neighbour merging stops once a working dictionary reaches 16 entries to avoid quadratic scans. Counts must divide exactly and lie inside the input domain. Resource guards include 4,096 terms, a work limit and an allocation limit. Expansion is inconclusive.

The test suite covers all 256 three-input functions, 1,500 deterministic generated graphs against an independent scalar truth table, fixed and reordered inputs, counts, existence, first witnesses, 256 fixed-byte restrictions, noncontiguous masks above 64 bits, a 16-variable transform, cancellation and page resumption. Vector blocks are compared with scalar blocks up through bit 62. The 53 tests passed both normally and with hardware intrinsics disabled. The offline Windows self-test and the stdio check passed. These are regression checks, not a proof for every network.

## Reproduce

Run in PowerShell from the solution root. The benchmark needs no additional packages. Optional case names after the DLL path select a subset. Use a different output filename to preserve the recorded run.

```powershell
dotnet build LogicMCP.slnx -c Release
dotnet test LogicMCP.Tests -c Release --no-build
$env:DOTNET_TieredCompilation = '0'
dotnet LogicMCP.Benchmarks/bin/Release/net10.0/LogicMCP.Benchmarks.dll > fresh.csv
python LogicMCP.Tests/verify_stdio.py --server LogicMCP.Server/bin/Release/net10.0/LogicMCP.Server.exe --rulers
```

Windows x64, .NET 10.0.16, SDK 11.0.101, AMD64 family 26 model 112, 256-bit SIMD. Single-process sequential Release trials with tiered compilation disabled. Compilation and plan creation are outside the stopwatch. Each trial has a fresh plan and 256 MiB cumulative worker allocation budget. Time limits are 300 ms above 32 bits, 60 s on Bitmap7 and 1.5 s otherwise. Successful cases discard one warm-up, then use 3 samples for a warm-up of at least 100 ms or at least 11 for faster cases, up to 501. The CSV gives the minimum, median, maximum, run count, allocation at the middle time sample, backend and transform count. The workbench includes request setup and is intended for interactive checks.

The earlier baseline used the original solver source on the same machine, a smaller set of cases, 150 ms above 32 bits, 60 s on Bitmap7 and 2.5 s otherwise. Only completed matching cases are used for before/after ratios. The original CSV lacks transform counters. Timings are indicative, especially below a microsecond.
