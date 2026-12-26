using AmoebaSim.Core.Simulation;
using BenchmarkDotNet.Attributes;
using SearchMode = AmoebaSim.Core.Simulation.AmoebaSimulation.InteractionSearchMode;

namespace AmoebaSim.Benchmarks;

[MemoryDiagnoser]
public class SimulationStepBenchmarks
{
    private const int Ticks = 16;
    private AmoebaSimulation _simulation = null!;

    [Params(3, 100, 1000)]
    public int Amoebas { get; set; }

    private AmoebaSimulation Create(SearchMode mode)
    {
        var config = StepWorkload.Config(Amoebas, seed: 7523);
        // Include two growth cycles even in this short window.
        return new AmoebaSimulation(config with { PlantGrowthInterval = config.FixedStep * 8 }, mode);
    }

    [GlobalSetup]
    public void VerifyTrajectory()
    {
        var brute = Create(SearchMode.BruteForce);
        var hash = Create(SearchMode.SpatialHash);
        for (int i = 0; i < Ticks; i++)
        {
            brute.Step();
            hash.Step();
            StepWorkload.Verify(brute, hash);
        }
    }

    // IterationSetup limits each iteration to one invocation. Reset() would advance
    // the random stream and entity IDs, so start each batch with a new context.
    [IterationSetup(Target = nameof(BruteForceStep))]
    public void SetupBruteForce() => _simulation = Create(SearchMode.BruteForce);

    [IterationSetup(Target = nameof(SpatialHashStep))]
    public void SetupSpatialHash() => _simulation = Create(SearchMode.SpatialHash);

    [Benchmark(Baseline = true, OperationsPerInvoke = Ticks)]
    public void BruteForceStep() => RunBatch();

    [Benchmark(OperationsPerInvoke = Ticks)]
    public void SpatialHashStep() => RunBatch();

    private void RunBatch()
    {
        for (int i = 0; i < Ticks; i++)
            _simulation.Step();
    }
}
