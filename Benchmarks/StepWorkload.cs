using AmoebaSim.Core.Organisms;
using AmoebaSim.Core.Simulation;

namespace AmoebaSim.Benchmarks;

internal static class StepWorkload
{
    public static AmoebaSimConfig Config(int amoebas, int seed) => new()
    {
        RandomSeed = seed,
        InitialAmoebaCount = amoebas,
        InitialPlantCount = amoebas == 3 ? 25 : 10 * amoebas
    };

    // Validate outside timed regions. Population counts alone miss changes in
    // target selection, mating order and random number consumption.
    public static void Verify(AmoebaSimulation brute, AmoebaSimulation hash)
    {
        static object State(Amoeba a) => new
        {
            a.Id, a.Position, a.Target, a.Direction, a.IsAlive, a.PlantsEaten,
            a.Radius, a.Speed, a.ViewDistance, a.SmellDistance,
            a.NumberOfOffspring, a.FoodNeededToReproduce
        };
        var plantState = (Plant p) => (p.Id, p.Position, p.Radius, p.Eaten);
        if (brute.Tick != hash.Tick ||
            !brute.Amoebas.Select(State).SequenceEqual(hash.Amoebas.Select(State)) ||
            !brute.Plants.Select(plantState).SequenceEqual(hash.Plants.Select(plantState)))
            throw new InvalidOperationException(
                $"Search modes diverged at tick {brute.Tick} for {brute.Config}.");
    }
}
