using BenchmarkDotNet.Running;

namespace AmoebaSim.Benchmarks;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args is ["--crossover"])
        {
            CrossoverSweep.Run(Console.Out, Console.Error);
            return 0;
        }

        if (args is ["--validate"])
        {
            Console.WriteLine("World,Target,CellSize,LinearBoundsChecks,HashBoundsChecks,ReturnedCandidates");
            foreach (var world in Enum.GetValues<WorldScenario>())
            foreach (var target in Enum.GetValues<SearchTarget>())
            foreach (int cellSize in SpatialQueryBenchmarks.CellSizes)
            {
                var workload = new SpatialWorkload(world, target, cellSize);
                var counts = workload.VerifyQueries();
                long linear = workload.RunQueries(useHash: false);
                long prebuilt = workload.RunQueries(useHash: true);
                workload.Rebuild();
                if (prebuilt != linear || workload.RunQueries(useHash: true) != linear)
                    throw new InvalidOperationException($"Checksum mismatch for {world}, {target}, cell size {cellSize}.");

                long hashChecks = workload.CountHashBoundsChecks(cellSize);
                Console.WriteLine($"{world},{target},{cellSize},{counts.LinearBoundsChecks},{hashChecks},{counts.ReturnedCandidates}");
            }
            return 0;
        }

        var summaries = BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
        return summaries.Any(s => s.HasCriticalValidationErrors || s.Reports.Any(r => !r.Success)) ? 1 : 0;
    }
}
