using BenchmarkDotNet.Attributes;

namespace AmoebaSim.Benchmarks;

[MemoryDiagnoser]
public class SpatialQueryBenchmarks
{
    [ParamsAllValues]
    public WorldScenario World { get; set; }

    [ParamsAllValues]
    public SearchTarget Target { get; set; }

    public static int[] CellSizes => [50, 100, 200];

    [ParamsSource(nameof(CellSizes))]
    public int CellSize { get; set; }

    private SpatialWorkload _workload = null!;

    [GlobalSetup]
    public void Setup()
    {
        _workload = new SpatialWorkload(World, Target, CellSize);
        _workload.VerifyQueries();
    }

    [Benchmark(Baseline = true)]
    public long LinearScan() => _workload.RunQueries(useHash: false);

    [Benchmark]
    public long QueryBuiltHash() => _workload.RunQueries(useHash: true);

    [Benchmark]
    public long RebuildAndQuery()
    {
        _workload.Rebuild();
        return _workload.RunQueries(useHash: true);
    }
}
