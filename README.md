# AmoebaSim

What happens to a population if its fastest members are also the worst at finding food?

AmoebaSim is a C# evolution simulator for exploring questions like that. Amoebas move through a shared world, find plants and look for mates once they've eaten enough. Their offspring inherit traits from both parents, with a chance of mutation. Speed, size, sight, smell, brood size and the amount of food needed to reproduce can all change from one generation to the next.

The project began as an XNA desktop simulation. Today the same .NET 10 simulation runs in a MonoGame window, in headless tests and in performance benchmarks. A web viewer and experiments with learned behavior are [planned for Phase 2](https://github.com/cmbuza/AmoebaSim/issues/30).

## Watch a world run

Use the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and a desktop with OpenGL support. From the repository root, run

```sh
dotnet run -c Release --project src/Desktop/AmoebaSim.Desktop.csproj
```

The default world starts with **3 amoebas and 25 plants**. Follow a blue amoeba until it eats enough green plants to turn red. It's now looking for another red amoeba. When the pair meets, watch for the offspring and compare their circles with their parents' circles.

| On screen | Meaning |
| --- | --- |
| Green dot | Plant |
| Blue or red body | Foraging or ready to mate |
| Violet ring | Sight range |
| Slate-gray ring | Smell range |

Tap **N** to repopulate the world or **Esc** to quit. Desktop automatically repopulates the world after extinction. The [default configuration](src/Core/Simulation/AmoebaSimConfig.cs) uses a 1,200 × 900 world and a 20 ms simulation tick.

## Run without graphics

The [Core library](src/Core) owns the simulation clock, random number generator, organisms and spatial index. [Desktop](src/Desktop/Main.cs) handles input and drawing. It passes elapsed time to `Advance(TimeSpan)`, which runs whole fixed steps and carries the remaining time forward.

For a repeatable experiment, call `Step()` directly from a project that references [AmoebaSim.Core](src/Core/AmoebaSim.Core.csproj).

```csharp
using System;
using AmoebaSim.Core.Simulation;

var world = new AmoebaSimulation(new AmoebaSimConfig
{
    RandomSeed = 7523,
    InitialAmoebaCount = 100,
    InitialPlantCount = 1_000
});

for (int i = 0; i < 1_000 && !world.IsExtinct; i++)
{
    world.Step();
    if (world.Tick % 50 == 0 || world.IsExtinct)
        Console.WriteLine($"Tick {world.Tick} | {world.Amoebas.Count} amoebas | {world.Plants.Count} plants");
}
```

At the default step size, that's one sample per simulated second for up to 20 seconds. To replay the experiment, construct a fresh simulation with the same configuration and seed. `Reset()` repopulates the world but continues the random sequence and entity IDs.

## Why the order of a search matters

Suppose three amoebas are ready to mate and all three are touching. Which two have offspring? Finding the same three amoebas in a different order can change the answer, and every generation that follows.

[AmoebaSimulation.Step()](src/Core/Simulation/AmoebaSimulation.cs) moves the living amoebas, removes those that died, and rebuilds a [spatial hash](src/Core/Spatial/SpatialHash.cs). Each amoeba queries the cells in its perception range. The index removes duplicate hits and sorts candidates by ID before the simulation applies its interaction rules. Newborns join after the current round of interactions.

The tests keep a brute-force search as a reference. Both searches use the same interaction code. [Seeded parity tests](tests/SimulationParityTests.cs) compare the ordered state of the two worlds after **every tick**, so a failure points to the first divergence.

```sh
dotnet test tests/AmoebaSim.Tests.csproj -c Release
dotnet run -c Release --project Benchmarks -- --validate
```

The second command checks spatial queries against a linear scan across 36 combinations of world layout, population and cell size. Neither command needs a graphics window.

## What the benchmarks showed

Mean time per simulation tick over batches of 16 ticks, including movement, index rebuilds, interactions, births and removals, from [the Phase 1 benchmark run](https://github.com/cmbuza/AmoebaSim/pull/29).

| Initial amoebas | Initial plants | Brute force | Spatial hash |
| ---: | ---: | ---: | ---: |
| 3 | 25 | 2.39 µs | 14.76 µs |
| 100 | 1,000 | 1.030 ms | 0.571 ms |
| 1,000 | 10,000 | 11.00 ms | 8.06 ms |

The index costs time and memory to build. A small world can be faster to scan directly. In a separate first-tick experiment, increasing sight and smell to 500 units made brute force faster even at 1,000 amoebas and 10,000 plants. Population alone was a poor guide to choosing a search strategy.

These measurements come from one machine. The shortest timings are noisy, and the hash allocated more memory at all three sizes. See the [benchmark guide](Benchmarks/README.md) for the workloads, commands and interpretation.

## What's next

- [Web viewer](https://github.com/cmbuza/AmoebaSim/issues/18) — explore a running world in a browser.
- [Genetics and machine learning](https://github.com/cmbuza/AmoebaSim/issues/19) — investigate genetic viability rules, learned movement and ways to identify emerging species.

Follow development on the [project board](https://github.com/users/cmbuza/projects/1).

## License

See [LICENSE.md](LICENSE.md) for the repository's terms.
