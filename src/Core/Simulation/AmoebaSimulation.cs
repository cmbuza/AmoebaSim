using AmoebaSim.Core.Organisms;
using AmoebaSim.Core.Spatial;
using Microsoft.VisualBasic;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace AmoebaSim.Core.Simulation
{
    public sealed class AmoebaSimulation
    {
        private double _plantGrowAccumulator = 0.0;

        private readonly AmoebaSimContext _context;
        private readonly List<Amoeba> _amoebas = [];
        private readonly List<Plant> _plants = [];
        //private readonly SpatialHash<ISpatialEntity> _spatialIndex = [];

        public AmoebaSimConfig Config { get; }

        public IReadOnlyList<Amoeba> Amoebas => _amoebas;

        public IReadOnlyList<Plant> Plants => _plants;

        public long Tick { get; private set; }

        public bool IsExtinct => _amoebas.Count == 0;

        SpatialHash<ISpatialEntity> _spatialIndex;

        internal enum InteractionSearchMode
        {
            BruteForce,
            SpatialHash
        }

        InteractionSearchMode _searchMode;

        public AmoebaSimulation(AmoebaSimConfig config)
            : this(config, InteractionSearchMode.SpatialHash) // Normal callers use SpatialHash
        { }

        internal AmoebaSimulation(AmoebaSimConfig config, InteractionSearchMode searchMode)
        {
            ArgumentNullException.ThrowIfNull(config);

            config.Validate();

            Config = config;
            _context = new AmoebaSimContext(config);
            _spatialIndex = new SpatialHash<ISpatialEntity>(Config.SpatialCellSize);
            _searchMode = searchMode; // Offers option to use original brute force code

            Reset();
        }

        public void Reset()
        {
            _amoebas.Clear();
            _plants.Clear();
            _spatialIndex.Clear();

            Tick = 0;
            _plantGrowAccumulator = 0.0;
            _advanceAccumulator = TimeSpan.Zero;

            for (int i = 0; i < Config.InitialAmoebaCount; i++)
            {
                _amoebas.Add(
                    new Amoeba(
                        _context.NextEntityId(),
                        _context.Random.Next(Config.WorldWidth),
                        _context.Random.Next(Config.WorldHeight),
                        _context.Random.Next(10, 50),
                        1,
                        _context.Random.Next(20, 100),
                        _context.Random.Next(1, 5),
                        _context.Random.Next(2, 7),
                        _context.Random.Next(30, 100)));
            }

            Grow(Config.InitialPlantCount);
        }

        private TimeSpan _advanceAccumulator = TimeSpan.Zero;

        public void Advance(TimeSpan elapsed)
        {
            if (elapsed < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(elapsed));

            _advanceAccumulator += elapsed;

            while (_advanceAccumulator >= Config.FixedStep)
            {
                Step();
                _advanceAccumulator -= Config.FixedStep;
            }
        }
        private void PrepareInteractionSearch()
        {
            _spatialIndex.Clear();
            _spatialIndex.AddAll(_amoebas);
            _spatialIndex.AddAll(_plants);
        }

        private readonly List<ISpatialEntity> _queryResults = [];

        private IEnumerable<Amoeba> GetMateCandidates(Amoeba o)
        {
            if(_searchMode == InteractionSearchMode.SpatialHash)
            {
                List<ISpatialEntity> results = new List<ISpatialEntity>();
                _spatialIndex.Query(o.PerceptionBounds, SpatialEntityKind.Amoeba, _queryResults, o.Id);
                return _queryResults.Cast<Amoeba>();
            }
            return _amoebas;
        }

        private IEnumerable<Plant> GetPlantCandidates(Amoeba o)
        {
            if (_searchMode == InteractionSearchMode.SpatialHash)
            {
                List<ISpatialEntity> results = new List<ISpatialEntity>();
                _spatialIndex.Query(o.PerceptionBounds, SpatialEntityKind.Plant, _queryResults, o.Id);
                return _queryResults.Cast<Plant>();
            }
            return _plants;
        }

        public void Step()
        {
            double elapsed = Config.FixedStep.TotalSeconds;
            int iwp = 0, iwo = 0;

            // Update and move living amoebas.
            foreach (Amoeba a in _amoebas)
                if(a.IsAlive)
                    a.Update(elapsed, _context);

            // Remove those that died.
            _amoebas.RemoveAll(Amoeba.IsNotAlive);

            // Build search structure(s) if applicable
            PrepareInteractionSearch();

            // Prepare the interaction search and resolve interactions.
            List<Amoeba> newOrganisms = new List<Amoeba>();

            foreach (Amoeba o in _amoebas)
            {

                if (o.IsInHeat)
                {
                    foreach (Amoeba org in GetMateCandidates(o))
                    {
                        if (org == o) continue;
                        if (!org.IsInHeat) continue;

                        iwo = o.InteractsWithOrganism(org, _context);
                        if (iwo == 0) continue;

                        if (iwo == 1)
                            o.Target = new Core.Primitives.Point(org.X, org.Y);
                        else
                        {
                            o.PlantsEaten = 0;
                            org.PlantsEaten = 0;
                            newOrganisms.AddRange(o.Reproduce(org, _context));
                            break;
                        }
                    }
                }
                else
                {
                    foreach (Plant p in GetPlantCandidates(o))
                    {
                        if (p.Eaten) continue;

                        iwp = o.InteractsWithPlant(p, _context);
                        if (iwp == 0) continue;

                        if (iwp == 1)
                            o.Target = p.Location;
                        else
                        {
                            p.Eaten = true;
                            o.PlantsEaten++;
                        }
                    }
                }
            }

            // Apply births and remove consumed plants.
            _amoebas.AddRange(newOrganisms);
            _plants.RemoveAll(Plant.IsEaten);

            // Grow plants and advance the tick.
            _plantGrowAccumulator += elapsed;

            if (_plantGrowAccumulator >= Config.PlantGrowthInterval.TotalSeconds)
            {
                Grow(Config.PlantsPerGrowth);
                _plantGrowAccumulator = 0.0;
            }

            Tick++;
        }

        private void Grow(int numToGrow)
        {
            for (int i = 0; i < numToGrow; i++)
                _plants.Add(new Plant(
                        _context.NextEntityId(),
                        _context.Random.Next(_context.WorldWidth),
                        _context.Random.Next(_context.WorldHeight),
                        _context.Random.Next(5, 30)
                        )
                    );
        }
    }
}
