# QuickCheck benchmarks

Run the standalone BenchmarkDotNet project from the repository root with the .NET 11 SDK selected by `global.json`. It targets `net10.0`, uses the installed .NET 10 runtime and is excluded from the shipping solution. Only the benchmark project references BenchmarkDotNet.

## Run

```sh
# Smoke test all workloads and their setup checks. Dry timings include startup effects.
dotnet run -c Release --project benchmarks/QuickCheck.Benchmarks -- --filter '*' --job Dry

# Collect measurements with BenchmarkDotNet's normal warmup and measurement iterations.
dotnet run -c Release --project benchmarks/QuickCheck.Benchmarks -- --filter '*'

# Run just the matched pair for shrinking.
dotnet run -c Release --project benchmarks/QuickCheck.Benchmarks -- --filter '*ShrinkingBenchmarks*'
```

The reports under `BenchmarkDotNet.Artifacts/results/` include mean time and managed bytes allocated per operation. Check that every requested method has a measurement before using a report. Use the normal job for comparisons.

## Workloads

Top-level generators are built outside timed methods except in `DeriveGenerator`. Nested generators that depend on earlier choices are built on each draw. Sampling uses seed 42 and batches of 128. Each sample benchmark reports the cost per generated value using `OperationsPerInvoke`, including its share of the result list, random stream and choice recording costs.

| Class | One reported operation |
| --- | --- |
| `GenerationBenchmarks` | Draw a full-range `int` or one list containing 2–8 lists of 4–16 integers each. |
| `CompositionBenchmarks` | Draw a dependent pair `0 <= min <= max <= 1000`. Setup checks that LINQ and the direct `Generate.From` baseline yield identical pairs. |
| `PropertyBenchmarks` | Run one successful check of 1, 100 or 1,000 examples with seed 42. Both the constant control and full-range integer generator use the same widened square predicate. Setup verifies the requested number of passes and zero discards. Compare costs across run counts to distinguish fixed setup from per-example work. |
| `DiagnosticBenchmarks` | Check 100 seeded baskets with both options off, input diagnostics on or timing on. Each measurement includes generation and checking and excludes report formatting. |
| `ShrinkingBenchmarks` | Run one failing check with seed 2. Both methods start with the same 256 integers. The baseline disables shrinking. The other must shrink to `[100]` without exhausting 10,000 attempts or 5,000,000 replayed choices. |
| `XunitBenchmarks` | Either derive a generator from a cached parameter using the xUnit adapter, or draw one order with nested lines and a nullable note from the previously derived generator. Derivation measures repeated calls with warm runtime metadata, excluding method lookup and test discovery. |

## Compare revisions

Use the same benchmark sources, runtime patch, architecture, power settings and idle machine for both revisions. Capture `dotnet --info` and the commit ID alongside each report. BenchmarkDotNet also records CPU, runtime, JIT and GC details in its log.

Run this command on each revision, adjusting the filter if needed. The commit-specific paths keep the two reports separate.

```sh
dotnet run -c Release --project benchmarks/QuickCheck.Benchmarks -- \
    --filter '*' --artifacts "BenchmarkDotNet.Artifacts/$(git rev-parse --short HEAD)"
```

Match rows by class, method and parameters, then compare `Mean` and `Allocated`. The `Ratio` column compares the two methods within a single run, using direct generation, constant input or disabled shrinking as the baseline. Repeat close results and check the reported error before attributing a difference to a change. If a change alters the seeded inputs or shrink outcome, inspect the workload before comparing times.
