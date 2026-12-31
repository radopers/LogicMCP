# What stopped the solvers?

[v0.3.0](Release-0.3.0.md) subsequently adopted the smaller Extended candidate below. This note records the earlier experiments.

Follow-up to the [28 counting problems](README.md), 31 December 2026. All completed results agreed with the expected counts. These experiments changed benchmark builds only.

## Time versus memory

The original 31 incomplete forced runs consisted of 10 timeouts and 21 expansion stops. **None exhausted the 256 MiB allocation budget.** Of the five Base timeouts, four finished with longer deadlines. The other five original timeouts were brute-force enumeration of 96 free bits. Those were excluded from the long run because that would require 2⁹⁶ assignments each.

| Case | Standard Base | Base fast | Expected count |
|---|---:|---:|---:|
| Ruler5 | 4.60 s | 78.0 ms | 4 |
| Bitmap5 | 11.79 s | 171.9 ms | 4 |
| OneHot16 | stopped at 30 s | 49.1 ms | 16 |
| Overlap14 | 3.85 s | 3.05 ms | 4,096 |
| Overlap16 | 61.43 s | 15.97 ms | 16,384 |

[Single trials](limits.csv) include first-use costs. On Overlap16 the two solvers allocated 24.83 and 25.33 MiB respectively. The time difference comes from the multiplication method. Extended and vector enumeration still finish the same case in microseconds.

[Budget.cs](../LogicMCP.Language/Budget.cs) checks cumulative managed bytes allocated by the worker, including temporary objects already reclaimed. This is different from peak resident RAM. Checks are periodic, so an individual allocation can cross the threshold. Defaults are 10 seconds and 256 MiB per request. Local ceilings are 300 seconds and 1,024 MiB. Remote ceilings are 30 seconds and 256 MiB.

## Raising the Base term limit in isolation

At the normal 131,072-term limit, both Base engines stopped on all four cases at both 256 and 1,024 MiB. Pal20 stopped after only 21 MiB. An isolated copy of [BaseAlgebra.cs](../LogicMCP.Solvers/BaseAlgebra.cs) raised only MaxTerms to 4,194,304. Both engines then gave these [results](expanded-limits.csv).

| Case | 256 MiB | 1,024 MiB | Allocated for completion | Count |
|---|---|---|---:|---:|
| Pal18 | complete | complete | 35 MiB | 512 |
| Pal20 | complete | complete | 148 MiB | 1,024 |
| Pal22 | memory stop | complete | 634 MiB | 2,048 |
| Parity20 | memory stop | complete | 325 MiB | 524,288 |

None of these four triggered a dense transform. Pal22 took 447–464 ms with the larger budget. The existing Extended engine solved it in about 0.6 ms in the original study. This argues for keeping the Base reference bounded on ordinary installations.

## A smaller change worth considering

Pal30 requires a palindrome among 1,073,741,824 inputs. The first 15 bits determine the other 15, so the expected count is 32,768. The current Extended engine hit its expansion guard. Auto fell back to enumeration in [469 ms with hardware acceleration](limits.csv) or [10.02 seconds with intrinsics disabled](scalar-limits.csv). Both used a 30-second budget. The latter is close enough to the default deadline to risk a timeout. Disabling all .NET hardware intrinsics also affects other runtime operations.

Raising only the Extended term limit to 32,768 still stopped. A [larger exploratory setting](extended-limits.csv) of 65,536 terms and 1,500,000 work units completed. A smaller candidate in an isolated copy of [Algebra.cs](../LogicMCP.Solvers/Algebra.cs) raised the term guard from 4,096 to 32,768 and the work guard from 150,000 to 300,000. The 16 MiB internal allocation guard and denominator limit stayed unchanged.

The candidate returned 32,768 on all 16 runs. Auto took 8.6–10.9 ms and allocated about 11 MiB in both [normal](extended-candidate.csv) and [intrinsics-disabled](extended-candidate-scalar.csv) trials. The first forced Extended run included startup costs. The [28-case recheck](candidate-check.csv) still had 28 complete Auto counts and 25 complete Extended counts. The same three rulers exceeded the Extended guard. For Bitmap7, the failed symbolic attempt grew from roughly 7 to 16 ms before enumeration. This is a trade-off to regression-test before changing the shipped guard.

## Reproduce

From the solution root in PowerShell, after a Release build, run the following. The normal long suite takes about two minutes. Append case names such as `Pal20 Pal30` to select a subset.

```powershell
$env:DOTNET_TieredCompilation = '0'
dotnet LogicMCP.Benchmarks/bin/Release/net10.0/LogicMCP.Benchmarks.dll --limits
$env:DOTNET_EnableHWIntrinsic = '0'
dotnet LogicMCP.Benchmarks/bin/Release/net10.0/LogicMCP.Benchmarks.dll --limits Pal30
```

Use a separate shell for normal acceleration. To reproduce the experimental settings, build a separate source copy with the individual guard changes above. For the candidate, run Extended and Auto alternately four times on Pal30 in one process. The original benchmark and the regular solver code retain their normal limits.
