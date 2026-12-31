# LogicMCP 0.3.0 solver measurements

## The four ruler problems

Each comparison counts **all** solutions to `valid = 1`. Both five-mark models have four free three-bit gaps and a length limit of 11. Both seven-mark models have six free four-bit gaps and a length limit of 25. Each model includes reflections. Independent stdio runs checked the complete seven-mark assignment lists for equality.

| Circuit | Assignments | Matches | Brute force | Base fast | Extended |
|---|---:|---:|---:|---:|---:|
| GolombRuler 5 | 4,096 | 4 | 29.00 µs | 57.44 ms | Stopped at 18.52 ms |
| GolombRulerBLB 5 | 4,096 | 4 | 48.45 µs | 200.07 ms | Stopped at 12.50 ms |
| GolombRuler 7 | 16,777,216 | 10 | 485.45 ms | Stopped at 8.48 ms | Stopped at 18.31 ms |
| GolombRulerBLB 7 | 16,777,216 | 10 | 2.137 s | Stopped at 7.88 ms | Stopped at 14.41 ms |

**Stopped** means an internal expansion guard ended the trial with no count. Forcing a solver disables fallback. Both seven-mark Base fast attempts stopped before any dense transform completed. Increasing the request timeout alone cannot change that. [Ruler data](rulers-030.csv) include min, median, max, allocations, repetitions and transform counts. Search times exclude compilation and plan construction. Each engine had 120 seconds and 256 MiB per trial, with one warm-up discarded and at least five timed runs.

## Isolating SIMD

Two switches answer different questions. The .NET process-wide switch changes the entire runtime. In eight fresh processes with 31 timed Pal30 counts each, the median of the four process medians was 9.17 ms with hardware intrinsics and 8.12 ms without. All 248 counts were 32,768 and all completed algebraically. This repeated difference does not identify an underlying runtime cause. [Process results](pal30-030.csv)

A second experiment changed only `Evaluation.AllowVectorBatches` within one process, alternating the order in each pair. Both paths used the same .NET runtime settings. Each pair counted the same problem twice and checked both answers. [Paired samples](batch-pairs-030.csv)

| Case | Batch enabled | Batch disabled | Pairs |
|---|---:|---:|---:|
| GolombRuler 5 | 31.65 µs | 79.50 µs | 60 |
| GolombRulerBLB 5 | 48.50 µs | 147.75 µs | 60 |
| GolombRuler 7 | 0.494 s | 1.779 s | 3 |
| GolombRulerBLB 7 | 2.167 s | 7.705 s | 3 |
| Auto on Pal30 | 11.69 ms | 11.92 ms | 60 |

The rulers used forced brute force. With 256-bit vectors, both seven-mark cases were about 3.6 times faster. Pal30 returned through Extended before reaching the switch, giving a control for timing variation. Compare medians within each experiment. System load and allocation patterns vary across runs.

## Choosing the method

[All 28 count cases](counts-030.csv) completed under Auto. Each complete result matched its expected count. Brute force finished 23, Base 14, Base fast 19 and Extended 25. The last three cases that Extended could not count were rulers. Forced strategies return partial results on limits. Auto can still enumerate. The MCP contract keeps the backend families `Simplified`, `Algebraic`, `BitParallel` and `Fallback`.

On Overlap12, one dense product reduced the Base solve from 239.74 ms to 984.5 µs. Brute force still led at 1.1 µs. Rotate96 has just eight active bits. Base fast led there at 85.7 µs compared with 209.35 µs for Base and 355.7 µs for Extended. On Parity96 only Extended could finish among the forced methods, counting 2⁹⁵ matches in 29.8 µs. See [the original study](README.md) for case definitions and [the limit study](Limits.md) for the choice of safeguards.

Extended now allows 32,768 terms and 300,000 work units while retaining its 16 MiB internal allocation guard. This lets Pal30 finish algebraically. The default request remains 10 seconds and 256 MiB. The local/remote ceilings and Base bounds are unchanged.

## Reproduce

Measurements used Windows x64, AMD64 family 26 model 112, .NET 10.0.16, SDK 11.0.101, Release, tiered compilation disabled. Repeat on the target CPU before using the results as a performance prediction. Run in a fresh PowerShell window at the source root.

```powershell
dotnet build LogicMCP.Benchmarks -c Release
$env:DOTNET_TieredCompilation = '0'
$bench = 'LogicMCP.Benchmarks/bin/Release/net10.0/LogicMCP.Benchmarks.dll'
dotnet $bench --rulers
dotnet $bench --batches
dotnet $bench
foreach ($enabled in 1,0,0,1,0,1,1,0) {
    $env:DOTNET_EnableHWIntrinsic = "$enabled"
    dotnet $bench --pal30
}
```

Release checks on Windows and Ubuntu 24.04 x64 under WSL2 covered 54 tests with intrinsics on and off, both native bundles, the standalone servers over stdio including both seven-mark solution sets, loopback HTTP, proxy mode and certificate-verified HTTPS. Windows also ran the hidden workbench self-test.
