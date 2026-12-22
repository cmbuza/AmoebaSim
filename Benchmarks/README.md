# Spatial interaction benchmarks

Run these commands from the repository root with the .NET 10 SDK, in Release with the debugger detached. Use the full simulation benchmarks for application performance and the snapshot benchmarks to isolate spatial query costs. Timings are machine-specific and do not gate CI.

## Full simulation ticks

```sh
dotnet run -c Release --project Benchmarks -- --filter '*SimulationStepBenchmarks*'
```

Each iteration starts a fresh simulation with seed 7523 and runs 16 consecutive calls to `Step()`. Initial amoeba/plant counts are 3/25, 100/1,000 and 1,000/10,000. Growth runs every eight ticks so each batch includes two growth cycles. Food can disappear and populations can change during the batch. Setup checks that both modes produce the same ordered state after every tick.

BenchmarkDotNet excludes world construction and validation from timing. Rebuilding the index, movement, interaction logic, random draws, births and removals are included. `OperationsPerInvoke` normalizes time and allocated bytes **per tick**. The ratio uses brute force as the baseline. Gen0/1/2 columns, when present, show collections per 1,000 ticks. Small worlds can give short, noisy measurements. Check the error and iteration warnings before interpreting small differences.

## Finding the crossover

Build first to keep compiler output out of the CSV. The command prints a summary to stderr and one row per measured population to stdout.

```sh
dotnet build -c Release Benchmarks
dotnet run -c Release --no-build --project Benchmarks -- --crossover > crossover.csv
```

The sweep measures **one complete first tick per fresh world**, including the first index population. This keeps the initial counts meaningful even when many plants are consumed immediately. Later ticks can reuse index capacity and encounter a different mix of food and mate searches. Use the 16-tick benchmark above to measure that effect over time.

| Profile | Change from baseline |
| --- | --- |
| Baseline | 1200 × 900, cell size 100, 3 amoebas with 25 plants followed by 10 plants per amoeba |
| FewerPlants | Two plants per amoeba |
| Spread | 2400 × 1800, four times the area |
| SmallCells | Cell size 50 |
| LongRange | Sight and smell both set to 500 |
| HalfFed | Every other amoeba starts ready to mate |

The baseline starts at 3, 10, 25, 50, 100, 150, 200, 300, 500, 750 and 1,000 amoebas. The other profiles omit 150, 300 and 750. The sweep tries up to two additional midpoints per change of winner. A bracket spans consecutive decisive results, possibly with unresolved points in between. It reports reversals and can also find no crossover.

Each point discards one warmup pair and times 15 pairs of independently constructed, seed-matched worlds, alternating which mode runs first. Small cases batch up to 128 worlds per timing (`Replicas`). The first measured seed is 7523, incremented by 1,000 per pair and by one per replica. Creation and ordered state comparisons are outside the timer. Any divergence aborts the run.

- `BruteUs` and `HashUs` are separate median microseconds per tick.
- `PairedRatio` is the median of the 15 paired hash/brute time ratios. It can differ from the ratio of the two medians.
- `Lower` and `Upper` are the fourth and twelfth sorted ratios, a nominal 96.5% pointwise interval for the median under independent sampling. `Faster` is `Unclear` if the interval includes 1.

Treat these brackets as exploratory. Shared machine load, GC, runtime configuration and the tested seeds affect timings. The intervals are per point and do not account for multiple comparisons or adaptive sampling. Record the CPU, OS, .NET version and tiered compilation setting when sharing results.

## Snapshot queries

These benchmarks measure the cost of finding potential plant or mate interactions for one fixed snapshot of a world. One operation runs one query per amoeba. The same queries, entity bounds and result ordering are used for all three methods.

| Method | Work included in one operation |
| --- | --- |
| `LinearScan` (baseline) | Scan the ID-ordered list of the requested kind and collect intersecting entities. |
| `QueryBuiltHash` | Query an already-populated Core `SpatialHash`. Its traversal, deduplication, bounds checks and result sorting are timed. |
| `RebuildAndQuery` | Clear the existing hash, insert every amoeba and plant, then run the same batch of queries. Use this row to assess the cost of rebuilding once per tick. |

Verify every snapshot fixture and print candidate counts in CSV form.

```sh
dotnet run -c Release --project Benchmarks -- --validate
```

This command runs a short comparison of all three methods at the default population and cell size.

```sh
dotnet run -c Release --project Benchmarks -- --job short --filter '*CellSize: 100, World: Default, Target: Food*'
```

Replace `Default` with `Medium`, `Large` or `LargeSpread` to compare population sizes. The full 108-case run uses BenchmarkDotNet's default measurement settings.

```sh
dotnet run -c Release --project Benchmarks -- --filter '*SpatialQueryBenchmarks*'
```

BenchmarkDotNet writes reports to `BenchmarkDotNet.Artifacts/results/`. Compare methods within the same world, target and cell size. `Mean` and `Allocated` are per batch. A time `Ratio` of 0.25 means four times the baseline throughput. The linear scan repeats for each cell size to supply each group with its own baseline.

### Snapshot workloads

Setup freezes positions and body bounds from a headless Core world initialized with seed 7523. Every world is measured for both food and mate searches at cell sizes 50, 100 and 200.

| World | Amoebas / plants | What it measures |
| --- | --- | --- |
| Default | 3 / 25 | Current simulation defaults, 1200 × 900. |
| Medium | 100 / 1,000 | Higher density in the default world. |
| Large | 1,000 / 10,000 | Ten times the medium population in the same area. |
| LargeSpread | 1,000 / 10,000 | Both dimensions scale by √10 from Medium, preserving its approximate density. |
| Clustered | 100 / 1,000 | Medium's seeded positions compressed into the central quarter of each axis. |
| LongRange | 100 / 1,000 | Medium's positions with sight and smell distances set to 500. |

Both searches use Core's `PerceptionBounds`, a square covering the observer's body radius, sight and smell. The clustered snapshot centers that square on the transformed position. Target bounds already include each target's body radius. Mate queries exclude the observer and include all other matching amoebas, regardless of mating eligibility. Each path reuses a result list and consumes its count and ordered IDs in a checksum. The scan here tests bounding boxes. Core's brute-force `Step()` instead passes the whole target list to the interaction logic.

### Reading the validation counts

Setup compares the hash with the linear scan for each observer before timing. The standalone `--validate` command also compares the checksums for all three methods across all 36 parameter combinations and prints totals per batch.

| Column | Meaning |
| --- | --- |
| `LinearBoundsChecks` | Number of bounds tests in the kind-specific scan, excluding the observer. |
| `HashBoundsChecks` | Bounds reads in the Core hash during queries, counted with a separate instrumented index. Build-time reads are excluded. |
| `ReturnedCandidates` | Total ordered matches across queries. Both algorithms return the same candidates for later interaction checks. |

A larger cell can increase the number of bounds checks while leaving the returned candidates unchanged. Elapsed time also includes cell traversal and result handling, so read the counts alongside the timings.
