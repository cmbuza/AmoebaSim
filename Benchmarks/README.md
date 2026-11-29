# Spatial query benchmarks

These benchmarks measure the cost of finding potential plant or mate interactions for one fixed snapshot of a world. One operation runs one query per amoeba. The same queries, entity bounds and result ordering are used for all three methods.

| Method | Work included in one operation |
| --- | --- |
| `LinearScan` (baseline) | Scan the ID-ordered list of the requested kind and collect intersecting entities. |
| `QueryBuiltHash` | Query an already-populated Core `SpatialHash`. Its traversal, deduplication, bounds checks and result sorting are timed. |
| `RebuildAndQuery` | Clear the existing hash, insert every amoeba and plant, then run the same batch of queries. Use this row to assess the cost of rebuilding once per tick. |

## Running from the repository root

With the .NET 10 SDK, verify every fixture and print candidate counts in CSV form.

```sh
dotnet run -c Release --project Benchmarks -- --validate
```

This command runs a short comparison of all three methods at the default population and cell size.

```sh
dotnet run -c Release --project Benchmarks -- --job short --filter '*CellSize: 100, World: Default, Target: Food*'
```

Replace `Default` with `Medium`, `Large` or `LargeSpread` to compare population sizes. The full 108-case run uses BenchmarkDotNet's default measurement settings.

```sh
dotnet run -c Release --project Benchmarks -- --filter '*'
```

Run timings manually in Release with the debugger detached. BenchmarkDotNet writes reports to `BenchmarkDotNet.Artifacts/results/`. Compare methods within the same world, target and cell size. `Mean` and `Allocated` are per batch. A time `Ratio` of 0.25 means four times the baseline throughput. The linear scan repeats for each cell size to supply each group with its own baseline.

## Workloads

Setup freezes positions and body bounds from a headless Core world initialized with seed 7523. Every world is measured for both food and mate searches at cell sizes 50, 100 and 200.

| World | Amoebas / plants | What it measures |
| --- | --- | --- |
| Default | 3 / 25 | Current simulation defaults, 1200 × 900. |
| Medium | 100 / 1,000 | Higher density in the default world. |
| Large | 1,000 / 10,000 | Ten times the medium population in the same area. |
| LargeSpread | 1,000 / 10,000 | Both dimensions scale by √10 from Medium, preserving its approximate density. |
| Clustered | 100 / 1,000 | Medium's seeded positions compressed into the central quarter of each axis. |
| LongRange | 100 / 1,000 | Medium's positions with sight and smell distances set to 500. |

Food searches use the greater of the observer's sight and smell distances. Mate searches treat all other amoebas as eligible and use a conservative square extending to the greater of sight or observer smell plus maximum partner smell. This accounts for Core's two-organism smell rule. Target bounds already include the target's body radius. Each path reuses a result list and consumes its count and ordered IDs in a checksum. The benchmark measures spatial candidate selection. Movement, exact circular interaction tests, RNG during interactions and reproduction belong to a full simulation benchmark.

## Reading the validation counts

Setup compares the hash with the linear scan for each observer before timing. The standalone `--validate` command also compares the checksums for all three methods across all 36 parameter combinations and prints totals per batch.

| Column | Meaning |
| --- | --- |
| `LinearBoundsChecks` | Number of bounds tests in the kind-specific scan, excluding the observer. |
| `HashBoundsChecks` | Bounds reads in the Core hash during queries, counted with a separate instrumented index. Build-time reads are excluded. |
| `ReturnedCandidates` | Total ordered matches across queries. Both algorithms return the same candidates for later interaction checks. |

A larger cell can increase the number of bounds checks while leaving the returned candidates unchanged. Elapsed time also includes cell traversal and result handling, so read the counts alongside the timings.
