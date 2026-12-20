using AmoebaSim.Core.Organisms;
using AmoebaSim.Core.Simulation;
using SearchMode = AmoebaSim.Core.Simulation.AmoebaSimulation.InteractionSearchMode;

namespace AmoebaSim.Tests;

public class SimulationParityTests
{
    public enum World { Default, Empty, Sparse, Dense, LongRange, Reproduction, ShortLived, FastGrowth }

    [Theory]
    [InlineData(World.Default, 85, 100, 1000)]
    [InlineData(World.Empty, 75, 50, 5)]
    [InlineData(World.Sparse, 231, 100, 100)]
    [InlineData(World.Dense, 7523, 12, 100)]
    [InlineData(World.Dense, 7523, 100, 100)]
    [InlineData(World.Dense, 7523, 512, 100)]
    [InlineData(World.LongRange, 13, 100, 100)]
    [InlineData(World.Reproduction, 97, 25, 50)]
    [InlineData(World.ShortLived, 11, 50, 20)]
    [InlineData(World.FastGrowth, 32, 50, 100)]
    public void Step_SpatialHashMatchesBruteForce(World world, int seed, int cellSize, int ticks)
    {
        var config = new AmoebaSimConfig { RandomSeed = seed, SpatialCellSize = cellSize };
        config = world switch
        {
            World.Empty => config with { InitialAmoebaCount = 0, InitialPlantCount = 0 },
            World.Sparse => config with { WorldWidth = 8000, WorldHeight = 6000, InitialAmoebaCount = 20 },
            World.Dense => config with
            {
                WorldWidth = 320, WorldHeight = 240, InitialAmoebaCount = 24, InitialPlantCount = 100
            },
            World.Reproduction => config with
            {
                WorldWidth = 25, WorldHeight = 20, InitialAmoebaCount = 8, InitialPlantCount = 0,
                MutationProbability = 1
            },
            World.ShortLived => config with { AmoebaLifeSpan = config.FixedStep * 5 },
            World.FastGrowth => config with
            {
                InitialPlantCount = 0, PlantGrowthInterval = config.FixedStep * 4, PlantsPerGrowth = 5
            },
            _ => config
        };

        var brute = new AmoebaSimulation(config, SearchMode.BruteForce);
        var hashed = new AmoebaSimulation(config, SearchMode.SpatialHash);
        foreach (var a in brute.Amoebas.Concat(hashed.Amoebas))
        {
            if (world == World.LongRange)
                a.SmellDistance = 500;
            if (world == World.Reproduction)
            {
                // Guarantee mating on tick one, then compare the mutated children as they move.
                a.R = 30;
                a.ViewDistance = 50;
                a.PlantsEaten = a.FoodNeededToReproduce;
            }
        }

        AssertEquivalent(brute, hashed, world.ToString());
        for (int tick = 1; tick <= ticks; tick++)
        {
            brute.Step();
            hashed.Step();
            AssertEquivalent(brute, hashed, world.ToString());
        }

        if (world == World.Reproduction)
            Assert.True(brute.Amoebas.Count > config.InitialAmoebaCount);
        if (world == World.ShortLived)
            Assert.True(brute.IsExtinct);
    }

    internal static void AssertEquivalent(
        AmoebaSimulation expected, AmoebaSimulation actual, string scenario = "Frame replay")
    {
        var amoebaState = (Amoeba a) => new
        {
            a.Id, a.Position, a.Target, a.Direction, a.IsAlive, a.PlantsEaten, a.Radius, a.Speed,
            a.ViewDistance, a.SmellDistance, a.NumberOfOffspring, a.FoodNeededToReproduce
        };
        var plantState = (Plant p) => (p.Id, p.Position, p.Radius, p.Eaten);

        try
        {
            Assert.Equal(expected.Tick, actual.Tick);
            // Preserve iteration order: the next tick can depend on it even when all IDs match.
            Assert.Equal(expected.Amoebas.Select(amoebaState), actual.Amoebas.Select(amoebaState));
            Assert.Equal(expected.Plants.Select(plantState), actual.Plants.Select(plantState));
        }
        catch (Xunit.Sdk.XunitException failure)
        {
            var config = expected.Config;
            Assert.Fail($"{scenario}, seed {config.RandomSeed}, cell size {config.SpatialCellSize}, " +
                        $"tick {expected.Tick}\n{failure.Message}");
        }
    }
}
