using System.Diagnostics;
using AmoebaSim.Core.Simulation;
using Mode = AmoebaSim.Core.Simulation.AmoebaSimulation.InteractionSearchMode;

namespace AmoebaSim.Benchmarks;

// Paired first ticks isolate the specified population. A long run at high density
// can deplete food and start a mating burst before the measurement is over.
internal static class CrossoverSweep
{
    private enum Profile { Baseline, FewerPlants, Spread, SmallCells, LongRange, HalfFed }
    private enum Winner { Unclear, BruteForce, SpatialHash }

    private sealed record Result(int Amoebas, int Plants, int Replicas, double BruteUs,
        double HashUs, double Ratio, double Lower, double Upper)
    {
        public Winner Faster => Upper < 1 ? Winner.SpatialHash :
                                Lower > 1 ? Winner.BruteForce : Winner.Unclear;
    }

    public static void Run(TextWriter csv, TextWriter summary)
    {
        csv.WriteLine("Profile,Amoebas,Plants,Replicas,BruteUs,HashUs,PairedRatio,Lower,Upper,Faster");
        foreach (var profile in Enum.GetValues<Profile>())
        {
            int[] counts = profile == Profile.Baseline
                ? [3, 10, 25, 50, 100, 150, 200, 300, 500, 750, 1000]
                : [3, 10, 25, 50, 100, 200, 500, 1000];
            var results = counts.Select(count => Measure(profile, count)).ToList();

            // Refine each observed change of winner. Keep inconclusive samples
            // visible and do not assume a monotonic speedup.
            for (int pass = 0; pass < 2; pass++)
            {
                var extra = Transitions(results).Select(pair => (pair.Left.Amoebas + pair.Right.Amoebas) / 2)
                    .Where(count => results.All(r => r.Amoebas != count)).ToArray();
                if (extra.Length == 0) break;
                results.AddRange(extra.Select(count => Measure(profile, count)));
                results.Sort((a, b) => a.Amoebas.CompareTo(b.Amoebas));
            }

            foreach (var r in results)
                csv.WriteLine(FormattableString.Invariant(
                    $"{profile},{r.Amoebas},{r.Plants},{r.Replicas},{r.BruteUs:F3},{r.HashUs:F3},{r.Ratio:F4},{r.Lower:F4},{r.Upper:F4},{r.Faster}"));

            var changes = Transitions(results).Select(p =>
                $"{p.Left.Faster} at {p.Left.Amoebas} to {p.Right.Faster} at {p.Right.Amoebas}").ToArray();
            var winner = results.FirstOrDefault(r => r.Faster != Winner.Unclear);
            string message = changes.Length > 0 ? string.Join("; ", changes)
                : winner == null ? "no decisive measurements"
                : $"no crossover observed, only {winner.Faster} won decisively";
            int unclear = results.Count(r => r.Faster == Winner.Unclear);
            summary.WriteLine($"{profile}: {message}. Inconclusive: {unclear}/{results.Count}.");
        }
    }

    private static IEnumerable<(Result Left, Result Right)> Transitions(List<Result> results)
    {
        Result? previous = null;
        foreach (var current in results)
        {
            if (current.Faster == Winner.Unclear) continue;
            if (previous != null && current.Faster != previous.Faster)
                yield return (previous, current);
            previous = current;
        }
    }

    private static Result Measure(Profile profile, int count)
    {
        var config = StepWorkload.Config(count, seed: 7523);
        config = profile switch
        {
            Profile.FewerPlants => config with { InitialPlantCount = count * 2 },
            Profile.Spread => config with { WorldWidth = 2400, WorldHeight = 1800 },
            Profile.SmallCells => config with { SpatialCellSize = 50 },
            _ => config
        };

        // Batch independent worlds for tiny workloads, never repeated ticks on one world.
        int replicas = Math.Clamp(20_000 / (count * config.InitialPlantCount), 1, 128);
        var brute = new AmoebaSimulation[replicas];
        var hash = new AmoebaSimulation[replicas];
        const int pairs = 15;
        var bruteTimes = new double[pairs];
        var hashTimes = new double[pairs];
        var ratios = new double[pairs];
        for (int sample = -1; sample < pairs; sample++)
        {
            for (int i = 0; i < replicas; i++)
            {
                var seeded = config with { RandomSeed = config.RandomSeed + sample * 1000 + i };
                brute[i] = Create(seeded, profile, Mode.BruteForce);
                hash[i] = Create(seeded, profile, Mode.SpatialHash);
            }

            // Alternate which algorithm pays any first-run costs within each pair.
            bool bruteFirst = sample % 2 == 0;
            double first = TimeStep(bruteFirst ? brute : hash);
            double second = TimeStep(bruteFirst ? hash : brute);
            for (int i = 0; i < replicas; i++)
                StepWorkload.Verify(brute[i], hash[i]);
            if (sample < 0) continue; // Discard the warmup pair.

            bruteTimes[sample] = bruteFirst ? first : second;
            hashTimes[sample] = bruteFirst ? second : first;
            ratios[sample] = hashTimes[sample] / bruteTimes[sample];
        }

        Array.Sort(bruteTimes);
        Array.Sort(hashTimes);
        Array.Sort(ratios);
        // For 15 pairs, order statistics 4 and 12 give a pointwise 96.5%
        // sign-test interval for the median ratio under independent sampling.
        return new Result(count, config.InitialPlantCount, replicas, bruteTimes[7],
            hashTimes[7], ratios[7], ratios[3], ratios[11]);
    }

    private static AmoebaSimulation Create(AmoebaSimConfig config, Profile profile, Mode mode)
    {
        var simulation = new AmoebaSimulation(config, mode);
        for (int i = 0; i < simulation.Amoebas.Count; i++)
        {
            var a = simulation.Amoebas[i];
            if (profile == Profile.LongRange)
                a.ViewDistance = a.SmellDistance = 500;
            if (profile == Profile.HalfFed && i % 2 == 0)
                a.PlantsEaten = a.FoodNeededToReproduce;
        }
        return simulation;
    }

    private static double TimeStep(AmoebaSimulation[] worlds)
    {
        long start = Stopwatch.GetTimestamp();
        foreach (var world in worlds)
            world.Step();
        return (Stopwatch.GetTimestamp() - start) * 1_000_000.0 / Stopwatch.Frequency / worlds.Length;
    }
}
