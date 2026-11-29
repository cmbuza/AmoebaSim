using AmoebaSim.Core.Primitives;
using AmoebaSim.Core.Simulation;
using AmoebaSim.Core.Spatial;

namespace AmoebaSim.Benchmarks;

public enum WorldScenario { Default, Medium, Large, LargeSpread, Clustered, LongRange }
public enum SearchTarget { Food, Mate }

internal sealed class SpatialWorkload
{
    private sealed record Entity(EntityId Id, Point Position, SpatialBounds Bounds, SpatialEntityKind Kind)
        : ISpatialEntity;

    private readonly record struct Query(SpatialBounds Area, EntityId Observer);

    private readonly Entity[] _amoebas;
    private readonly Entity[] _plants;
    private readonly Entity[] _targets;
    private readonly SpatialEntityKind _kind;
    private readonly Query[] _queries;
    private readonly SpatialHash<Entity> _hash;
    private readonly List<Entity> _results = [];

    public SpatialWorkload(WorldScenario world, SearchTarget target, int cellSize)
    {
        var config = new AmoebaSimConfig { RandomSeed = 7523 };
        if (world != WorldScenario.Default)
        {
            bool large = world is WorldScenario.Large or WorldScenario.LargeSpread;
            config = config with { InitialAmoebaCount = large ? 1000 : 100, InitialPlantCount = large ? 10000 : 1000 };
        }

        if (world == WorldScenario.LargeSpread)
        {
            // Ten times the medium population in ten times the area.
            config = config with
            {
                WorldWidth = (int)Math.Round(config.WorldWidth * Math.Sqrt(10)),
                WorldHeight = (int)Math.Round(config.WorldHeight * Math.Sqrt(10))
            };
        }

        var simulation = new AmoebaSimulation(config);
        Entity Snapshot(ISpatialEntity source, int radius)
        {
            var position = source.Position;
            if (world == WorldScenario.Clustered)
            {
                position = new Point(config.WorldWidth * 3 / 8 + position.X / 4,
                                     config.WorldHeight * 3 / 8 + position.Y / 4);
            }
            return new Entity(source.Id, position, SpatialBounds.Around(position, radius), source.Kind);
        }

        _amoebas = simulation.Amoebas.Select(a => Snapshot(a, a.Radius)).ToArray();
        _plants = simulation.Plants.Select(p => Snapshot(p, p.Radius)).ToArray();
        _kind = target == SearchTarget.Food ? SpatialEntityKind.Plant : SpatialEntityKind.Amoeba;
        _targets = target == SearchTarget.Food ? _plants : _amoebas;
        _queries = new Query[_amoebas.Length];
        int maxPartnerSmell = world == WorldScenario.LongRange ? 500 : simulation.Amoebas.Max(a => a.SmellDistance);
        for (int i = 0; i < _queries.Length; i++)
        {
            var amoeba = simulation.Amoebas[i];
            int view = world == WorldScenario.LongRange ? 500 : amoeba.ViewDistance;
            int smell = world == WorldScenario.LongRange ? 500 : amoeba.SmellDistance;
            // Core's mate interaction can depend on the sum of both smell distances.
            int radius = Math.Max(view, target == SearchTarget.Mate ? smell + maxPartnerSmell : smell);
            _queries[i] = new Query(SpatialBounds.Around(_amoebas[i].Position, radius), amoeba.Id);
        }

        _hash = new SpatialHash<Entity>(cellSize);
        Rebuild();
    }

    public void Rebuild()
    {
        _hash.Clear();
        foreach (var amoeba in _amoebas)
            _hash.Add(amoeba);
        foreach (var plant in _plants)
            _hash.Add(plant);
    }

    private void Scan(Query query, List<Entity> results)
    {
        results.Clear();
        // Core keeps each kind in its own list. The snapshots retain ascending ID order.
        foreach (var entity in _targets)
            if (entity.Id != query.Observer && entity.Bounds.Intersects(query.Area))
                results.Add(entity);
    }

    public long RunQueries(bool useHash)
    {
        long checksum = 17;
        foreach (var query in _queries)
        {
            if (useHash)
                _hash.Query(query.Area, _kind, _results, query.Observer);
            else
                Scan(query, _results);

            checksum = unchecked(checksum * 31 + _results.Count);
            foreach (var entity in _results)
                checksum = unchecked(checksum * 31 + entity.Id.Value);
        }
        return checksum;
    }

    public (long LinearBoundsChecks, long ReturnedCandidates) VerifyQueries()
    {
        List<Entity> expected = [];
        long candidates = 0;
        foreach (var query in _queries)
        {
            Scan(query, expected);
            _hash.Query(query.Area, _kind, _results, query.Observer);
            if (!expected.SequenceEqual(_results))
                throw new InvalidOperationException($"Spatial candidates differ for {_kind}, observer {query.Observer}.");

            candidates += _results.Count;
        }

        long targetsPerQuery = _targets.Length - (_kind == SpatialEntityKind.Amoeba ? 1 : 0);
        return (targetsPerQuery * _queries.Length, candidates);
    }

    // Count actual bounds tests with a separate index so instrumentation cannot affect timings.
    private sealed class CountedEntity(Entity entity) : ISpatialEntity
    {
        public EntityId Id => entity.Id;
        public Point Position => entity.Position;
        public SpatialEntityKind Kind => entity.Kind;
        public long Reads { get; private set; }
        public SpatialBounds Bounds
        {
            get
            {
                Reads++;
                return entity.Bounds;
            }
        }
    }

    public long CountHashBoundsChecks(int cellSize)
    {
        var entities = _amoebas.Concat(_plants).Select(e => new CountedEntity(e)).ToArray();
        var index = new SpatialHash<CountedEntity>(cellSize);
        foreach (var entity in entities)
            index.Add(entity);

        long buildReads = entities.Sum(e => e.Reads);
        List<CountedEntity> results = [];
        foreach (var query in _queries)
            index.Query(query.Area, _kind, results, query.Observer);

        return entities.Sum(e => e.Reads) - buildReads;
    }
}
