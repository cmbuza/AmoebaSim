using AmoebaSim.Core.Primitives;
using AmoebaSim.Core.Simulation;
using Mode = AmoebaSim.Core.Simulation.AmoebaSimulation.InteractionSearchMode;

namespace AmoebaSim.Tests;

// Run the same behavioral contracts against each search mode with separate xUnit results.
public sealed class BruteForceInteractionTests() : InteractionTests(Mode.BruteForce) { }
public sealed class SpatialHashInteractionTests() : InteractionTests(Mode.SpatialHash) { }

public abstract class InteractionTests
{
    private readonly Mode _mode;

    private protected InteractionTests(Mode mode) => _mode = mode;

    [Fact]
    public void TwoAmoebasInReachOfOneMultiCellPlantConsumeItOnlyOnce()
    {
        var simulation = CreateWorldWithNeighbors(plantCount: 1);

        simulation.Step();

        Assert.Empty(simulation.Plants);
        Assert.Equal(1, simulation.Amoebas.Sum(a => a.PlantsEaten));
    }

    [Fact]
    public void StepConsumesAPlantAtExactCircularContact()
    {
        // A radius-10 amoeba and radius-5 plant touch at distance 15.
        var simulation = CreateWorldWithPlantAtOffset(9, 12);

        simulation.Step();

        Assert.Equal(1, simulation.Amoebas[0].PlantsEaten);
        Assert.Empty(simulation.Plants);
    }

    [Theory]
    [InlineData(11, 11, true)]  // Bounding boxes overlap, but the circles do not.
    [InlineData(30, 0, true)]   // The plant's edge is exactly at sight range.
    [InlineData(30, 1, false)]  // Just outside sight range.
    public void StepTargetsPlantsOutsideContactOnlyWithinSight(int offsetX, int offsetY, bool targeted)
    {
        var simulation = CreateWorldWithPlantAtOffset(offsetX, offsetY);

        simulation.Step();

        var plant = Assert.Single(simulation.Plants);
        var amoeba = simulation.Amoebas[0];
        Assert.Equal(0, amoeba.PlantsEaten);
        Assert.Equal(targeted, amoeba.Target == plant.Location);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void FedNeighborsProduceOneBroodAndResetOnlyTheMatingPairFoodCounts(int amoebaCount)
    {
        var simulation = CreateWorldWithNeighbors(plantCount: 0, amoebaCount: amoebaCount);
        var originalAmoebas = simulation.Amoebas.ToArray();
        foreach (var amoeba in originalAmoebas)
        {
            amoeba.NumberOfOffspring = 2;
            amoeba.PlantsEaten = amoeba.FoodNeededToReproduce;
        }

        simulation.Step();

        // The first pair mates. A third fed neighbor must not trigger another brood.
        Assert.Equal(amoebaCount + 2, simulation.Amoebas.Count);
        Assert.All(originalAmoebas, amoeba => Assert.Contains(amoeba, simulation.Amoebas));
        Assert.All(originalAmoebas.Take(2), parent => Assert.Equal(0, parent.PlantsEaten));
        Assert.All(originalAmoebas.Skip(2), amoeba =>
            Assert.Equal(amoeba.FoodNeededToReproduce, amoeba.PlantsEaten));
        Assert.All(simulation.Amoebas, a => Assert.True(a.Id.IsAssigned));
        Assert.Equal(amoebaCount + 2, simulation.Amoebas.Select(a => a.Id).Distinct().Count());
    }

    [Fact]
    public void AmoebaReachingItsLifespanCannotConsumeAPlant()
    {
        var simulation = CreateWorldWithNeighbors(
            plantCount: 1, amoebaCount: 1, expireOnFirstStep: true);
        var amoeba = Assert.Single(simulation.Amoebas);
        var plant = Assert.Single(simulation.Plants);

        simulation.Step();

        Assert.False(amoeba.IsAlive);
        Assert.Empty(simulation.Amoebas);
        Assert.Equal(0, amoeba.PlantsEaten);
        Assert.False(plant.Eaten);
        Assert.Same(plant, Assert.Single(simulation.Plants));
    }

    [Fact]
    public void FedNeighborsReachingTheirLifespanCannotReproduce()
    {
        var simulation = CreateWorldWithNeighbors(plantCount: 0, expireOnFirstStep: true);
        var parents = simulation.Amoebas.ToArray();
        foreach (var parent in parents)
        {
            parent.NumberOfOffspring = 2;
            parent.PlantsEaten = parent.FoodNeededToReproduce;
        }

        simulation.Step();

        Assert.Empty(simulation.Amoebas);
        Assert.All(parents, parent =>
        {
            Assert.False(parent.IsAlive);
            Assert.Equal(parent.FoodNeededToReproduce, parent.PlantsEaten);
        });
    }

    [Fact]
    public void LastVisiblePlantInIdOrderWinsEvenWhenItsCellIsVisitedFirst()
    {
        var simulation = new AmoebaSimulation(new AmoebaSimConfig
        {
            RandomSeed = 97, SpatialCellSize = 10, InitialAmoebaCount = 1, InitialPlantCount = 2
        }, _mode);
        var observer = simulation.Amoebas[0];
        observer.Speed = 0;
        observer.R = 10;
        observer.ViewDistance = 50;
        var first = simulation.Plants[0];
        var last = simulation.Plants[1];
        first.Radius = last.Radius = 15;
        first.Location = new Point(observer.X + 40, observer.Y);
        last.Location = new Point(observer.X - 40, observer.Y);

        simulation.Step();

        Assert.Equal(last.Location, observer.Target);
        Assert.Equal(2, simulation.Plants.Count);
    }

    [Fact]
    public void MateMovingAcrossACellBoundaryCanBeChosenOnTheSameTick()
    {
        var simulation = new AmoebaSimulation(new AmoebaSimConfig
        {
            RandomSeed = 166, WorldWidth = 100, WorldHeight = 10, SpatialCellSize = 10,
            InitialAmoebaCount = 2, InitialPlantCount = 0
        }, _mode);
        foreach (var parent in simulation.Amoebas)
        {
            parent.Speed = parent.SmellDistance = 0;
            parent.R = parent.ViewDistance = 10;
            parent.NumberOfOffspring = 1;
            parent.PlantsEaten = parent.FoodNeededToReproduce;
        }
        // Let both parents choose their initial wander targets while stationary.
        simulation.Step();
        var observer = simulation.Amoebas[0];
        var mate = simulation.Amoebas[1];
        Assert.Equal(new Point(44, 5), observer.Position);
        Assert.Equal(new Point(72, 5), mate.Position);
        mate.Speed = 10;
        mate.Target = observer.Position;

        simulation.Step();

        Assert.Equal(new Point(62, 5), mate.Position);
        // A stale index would miss the mate and let the second parent initiate instead.
        Assert.Equal(observer.Position, Assert.Single(simulation.Amoebas.Skip(2)).Position);
    }

    [Fact]
    public void NewbornCanEatOnlyStartingOnTheFollowingTick()
    {
        var simulation = CreateWorldWithNeighbors(plantCount: 1);
        var parents = simulation.Amoebas.ToArray();
        foreach (var parent in parents)
        {
            parent.PlantsEaten = parent.FoodNeededToReproduce;
            parent.NumberOfOffspring = 1;
            parent.R = 10;
        }
        // Only the first parent (busy mating) and its future child can reach the plant.
        var plant = simulation.Plants[0];
        plant.Location = parents[0].Position;
        plant.Radius = 2;

        simulation.Step();

        var child = Assert.Single(simulation.Amoebas.Skip(2));
        Assert.Equal(0, child.PlantsEaten);
        Assert.Same(plant, Assert.Single(simulation.Plants));
        foreach (var parent in parents)
            parent.IsAlive = false;

        simulation.Step();

        Assert.Equal(1, child.PlantsEaten);
        Assert.Empty(simulation.Plants);
    }

    [Fact]
    public void NewlyGrownPlantCanBeConsumedOnlyOnTheFollowingTick()
    {
        var simulation = new AmoebaSimulation(new AmoebaSimConfig
        {
            RandomSeed = 97, WorldWidth = 10, WorldHeight = 10,
            InitialAmoebaCount = 1, InitialPlantCount = 0, PlantsPerGrowth = 1,
            FixedStep = TimeSpan.FromSeconds(1), PlantGrowthInterval = TimeSpan.FromSeconds(2)
        }, _mode);
        var observer = simulation.Amoebas[0];
        observer.Speed = 0;
        observer.R = observer.ViewDistance = 20;

        simulation.Step();
        simulation.Step();

        Assert.Single(simulation.Plants);
        Assert.Equal(0, observer.PlantsEaten);

        simulation.Step();

        Assert.Empty(simulation.Plants);
        Assert.Equal(1, observer.PlantsEaten);
    }

    private AmoebaSimulation CreateWorldWithPlantAtOffset(int offsetX, int offsetY)
    {
        var simulation = new AmoebaSimulation(new AmoebaSimConfig
        {
            RandomSeed = 97,
            InitialAmoebaCount = 1,
            InitialPlantCount = 1
        }, _mode);
        var amoeba = simulation.Amoebas[0];
        amoeba.Speed = 0;
        amoeba.R = 10;
        amoeba.ViewDistance = 25;
        amoeba.SmellDistance = 0;
        var plant = simulation.Plants[0];
        plant.Radius = 5;
        // Allow the initial wander target to be chosen with the plant out of reach.
        plant.Location = new Point(amoeba.X + 100, amoeba.Y);
        simulation.Step();
        amoeba.Target = new Point(amoeba.X - 1, amoeba.Y);
        plant.Location = new Point(amoeba.X + offsetX, amoeba.Y + offsetY);
        return simulation;
    }

    private AmoebaSimulation CreateWorldWithNeighbors(
        int plantCount, int amoebaCount = 2, bool expireOnFirstStep = false)
    {
        var config = new AmoebaSimConfig
        {
            RandomSeed = 97,
            SpatialCellSize = 10,
            WorldWidth = 25,
            WorldHeight = 20,
            InitialAmoebaCount = amoebaCount,
            InitialPlantCount = plantCount
        };
        if (expireOnFirstStep)
            config = config with { AmoebaLifeSpan = config.FixedStep };

        var simulation = new AmoebaSimulation(config, _mode);
        // Each organism's reach covers the world, regardless of where it spawns.
        foreach (var amoeba in simulation.Amoebas)
        {
            amoeba.Speed = 0;
            amoeba.R = 40;
            amoeba.ViewDistance = 100;
        }
        return simulation;
    }
}
