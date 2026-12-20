using AmoebaSim.Core.Organisms;
using AmoebaSim.Core.Primitives;
using AmoebaSim.Core.Simulation;
using AmoebaSim.Core.Spatial;

namespace AmoebaSim.Tests;

public class SimulationTests
{
    [Fact]
    public void ConstructorPopulatesTheConfiguredWorldWithDistinctEntityIds()
    {
        var config = new AmoebaSimConfig
        {
            RandomSeed = 731,
            WorldWidth = 39,
            WorldHeight = 17,
            InitialAmoebaCount = 4,
            InitialPlantCount = 7
        };
        var simulation = new AmoebaSimulation(config);

        Assert.Equal(0, simulation.Tick);
        Assert.False(simulation.IsExtinct);
        Assert.Equal(config.InitialAmoebaCount, simulation.Amoebas.Count);
        Assert.Equal(config.InitialPlantCount, simulation.Plants.Count);
        var ids = new HashSet<EntityId>();
        foreach (var entity in simulation.Amoebas.Cast<ISpatialEntity>().Concat(simulation.Plants))
        {
            Assert.True(entity.Id.IsAssigned);
            Assert.True(ids.Add(entity.Id), $"Duplicate entity ID {entity.Id}");
            Assert.InRange(entity.Position.X, 0, config.WorldWidth - 1);
            Assert.InRange(entity.Position.Y, 0, config.WorldHeight - 1);
        }
    }

    [Fact]
    public void SeededSimulationReplaysAcrossDifferentFrameDurations()
    {
        var config = new AmoebaSimConfig
        {
            RandomSeed = 85,
            FixedStep = TimeSpan.FromMilliseconds(250),
            PlantGrowthInterval = TimeSpan.FromSeconds(2),
            PlantsPerGrowth = 2
        };
        var stepped = new AmoebaSimulation(config);
        var advanced = new AmoebaSimulation(config);
        var amoebaState = (Amoeba a) => new
        {
            a.Id, a.Position, a.Target, a.Direction, a.PlantsEaten, a.R, a.Speed,
            a.ViewDistance, a.SmellDistance, a.NumberOfOffspring, a.FoodNeededToReproduce
        };

        for (int second = 0; second < 16; second++)
        {
            for (int tick = 0; tick < 4; tick++)
                stepped.Step();

            advanced.Advance(TimeSpan.FromMilliseconds(375));
            advanced.Advance(TimeSpan.FromMilliseconds(625));

            Assert.Equal(4L * (second + 1), advanced.Tick);
            Assert.Equal(stepped.Amoebas.Select(amoebaState), advanced.Amoebas.Select(amoebaState));
            Assert.Equal(stepped.Plants.Select(p => (p.Id, p.Location, p.Radius)),
                         advanced.Plants.Select(p => (p.Id, p.Location, p.Radius)));
        }
    }

    [Fact]
    public void AdvanceRejectsNegativeElapsedTimeAndPreservesPendingTime()
    {
        var simulation = new AmoebaSimulation(new AmoebaSimConfig
        {
            RandomSeed = 11,
            FixedStep = TimeSpan.FromSeconds(1)
        });

        simulation.Advance(TimeSpan.FromMilliseconds(750));
        Assert.Throws<ArgumentOutOfRangeException>(() => simulation.Advance(TimeSpan.FromTicks(-1)));
        simulation.Advance(TimeSpan.Zero);
        Assert.Equal(0, simulation.Tick);

        simulation.Advance(TimeSpan.FromMilliseconds(250));
        Assert.Equal(1, simulation.Tick);
    }

    [Fact]
    public void StepRemovesAmoebasAtTheirLifespanAndGrowsPlantsAtTheInterval()
    {
        var config = new AmoebaSimConfig
        {
            RandomSeed = 21,
            InitialAmoebaCount = 1,
            InitialPlantCount = 0,
            FixedStep = TimeSpan.FromSeconds(1),
            AmoebaLifeSpan = TimeSpan.FromSeconds(2),
            PlantGrowthInterval = TimeSpan.FromSeconds(2),
            PlantsPerGrowth = 3
        };
        var simulation = new AmoebaSimulation(config);

        simulation.Step();
        Assert.False(simulation.IsExtinct);
        Assert.Empty(simulation.Plants);

        simulation.Step();
        Assert.True(simulation.IsExtinct);
        Assert.Empty(simulation.Amoebas);
        Assert.Equal(3, simulation.Plants.Count);

        simulation.Step();
        Assert.Equal(3, simulation.Plants.Count);
        simulation.Step();
        Assert.Equal(6, simulation.Plants.Count);
        Assert.Equal(6, simulation.Plants.Select(p => p.Id).Distinct().Count());
    }

    [Fact]
    public void ResetRepopulatesAnExtinctWorldAndClearsBothPendingTimers()
    {
        var config = new AmoebaSimConfig
        {
            RandomSeed = 32,
            InitialAmoebaCount = 1,
            InitialPlantCount = 0,
            FixedStep = TimeSpan.FromSeconds(1),
            AmoebaLifeSpan = TimeSpan.FromSeconds(1),
            PlantGrowthInterval = TimeSpan.FromSeconds(2),
            PlantsPerGrowth = 1
        };
        var simulation = new AmoebaSimulation(config);

        simulation.Advance(TimeSpan.FromMilliseconds(3500));
        Assert.True(simulation.IsExtinct);
        Assert.Single(simulation.Plants);

        simulation.Reset();
        Assert.Equal(0, simulation.Tick);
        Assert.Single(simulation.Amoebas);
        Assert.False(simulation.IsExtinct);
        Assert.Empty(simulation.Plants);

        simulation.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal(0, simulation.Tick);
        simulation.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal(1, simulation.Tick);
        Assert.Empty(simulation.Plants);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(500)]
    public void SmellDependsOnTheTargetsEdgeRegardlessOfItsOwnSmellDistance(int targetSmell)
    {
        var observer = new Amoeba(new EntityId(1), 0, 0, 10) { ViewDistance = 25, SmellDistance = 100 };
        var mate = new Amoeba(new EntityId(2), 110, 0, 5) { SmellDistance = targetSmell };
        var plant = new Plant(new EntityId(3), 110, 0, 5);
        // Seed 12 draws 119 from [0,120), then 1 from [0,5). Next(100) could never beat 110.
        var config = new AmoebaSimConfig { RandomSeed = 12 };
        var mateContext = new AmoebaSimContext(config);
        var plantContext = new AmoebaSimContext(config);

        // The near edge is 105 units away. Out-of-range targets must not consume a smell roll.
        Assert.Equal(0, observer.InteractsWithOrganism(mate, mateContext));
        Assert.Equal(0, observer.InteractsWithPlant(plant, plantContext));

        // Growth puts the edge at 90, even though the center remains outside smell range.
        mate.R = plant.Radius = 20;
        Assert.Equal(1, observer.InteractsWithOrganism(mate, mateContext));
        Assert.Equal(1, observer.InteractsWithPlant(plant, plantContext));
    }
}
