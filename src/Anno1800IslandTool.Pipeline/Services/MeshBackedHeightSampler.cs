using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;

namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>
/// Sampler hauteur haute résolution basé sur les vertices mesh d'un LOD source.
///
/// Raison v26.4 : la cNodeHeightMap proche ne doit pas être reconstruite uniquement depuis
/// la coarse GameData heightmap. Cette coarse map est trop basse résolution et peut garder des
/// échantillons de l'ancien relief entre les vertices réellement modifiés. Le jeu utilise ensuite
/// la height page proche et la montagne peut réapparaître quand la caméra se rapproche.
///
/// Ce sampler utilise le LOD mesh en mémoire comme source de vérité locale, typiquement LOD2 après
/// édition 3D, puis retombe sur la coarse heightmap quand aucun vertex proche n'est disponible.
/// </summary>
public sealed class MeshBackedHeightSampler
{
    private List<SurfaceTriangle> _faces = [];
    private List<SourceFace>? _liveFaces;
    private TerrainBrushSpatialIndex? _liveVertices;
    private int[] _bucketStarts = [], _bucketTriangles = [];
    private Dictionary<int, List<int>>? _sparseBuckets;
    private int _bucketWidth, _bucketHeight;
    private const int TriangleCellSize = 32;
    private readonly Dictionary<(int X, int Z), List<VertexSample>> _cells;
    private readonly double _cellSize;
    private readonly double _defaultRadius;
    private readonly int _maxRing;
    private readonly int _minCellX, _maxCellX, _minCellZ, _maxCellZ;

    private MeshBackedHeightSampler(Dictionary<(int X, int Z), List<VertexSample>> cells, double cellSize, double defaultRadius, int maxRing)
    {
        _cells = cells;
        _minCellX = cells.Keys.Min(k => k.X);
        _maxCellX = cells.Keys.Max(k => k.X);
        _minCellZ = cells.Keys.Min(k => k.Z);
        _maxCellZ = cells.Keys.Max(k => k.Z);
        _cellSize = Math.Max(1.0, cellSize);
        _defaultRadius = Math.Max(_cellSize, defaultRadius);
        _maxRing = Math.Max(1, maxRing);
    }

    public int SampleCount { get; private init; }
    public bool HasSamples => SampleCount > 0;

    public static MeshBackedHeightSampler? Create(IslandProject project, int lod)
        => Create(project, lod, null);

    // The viewport edits Y in place. Reuse its topology until the pages or the LOD change.
    public static MeshBackedHeightSampler? CreateLive(IslandProject project, TerrainBrushSpatialIndex vertices)
        => Create(project, vertices.Lod, vertices);

    private static MeshBackedHeightSampler? Create(IslandProject project, int lod, TerrainBrushSpatialIndex? liveVertices)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (lod < 0)
        {
            return null;
        }

        var pages = project.MeshPages.Values
            .Where(page => page.Key.Lod == lod)
            .Where(page => !project.SuppressedTerrainPagePaths.Contains(page.OriginalRelativePath))
            .Where(MeshPageClassifier.CanEditGeometry)
            .Where(page => page.Clusters.Any(cluster => cluster.Vertices.Count > 0))
            .ToList();

        if (pages.Count == 0)
        {
            return null;
        }

        // Keep the highest vertex at each X/Z in first-seen coordinate order.
        var surface = new Dictionary<(int X, int Z), MeshVertex>();
        foreach (var page in pages)
        foreach (var cluster in page.Clusters)
        foreach (var vertex in cluster.Vertices)
        {
            var key = (vertex.X, vertex.Z);
            if (!surface.TryGetValue(key, out var previous) || vertex.WorldHeight > previous.WorldHeight)
                surface[key] = vertex;
        }
        var allVertices = surface.Values;
        var spacing = EstimateMedianSpacing(allVertices);
        var cellSize = Math.Clamp(spacing * 2.0, 16.0, 128.0);
        var radius = Math.Clamp(spacing * 3.0, 32.0, 256.0);
        var maxRing = Math.Clamp((int)Math.Ceiling(radius / cellSize) + 1, 2, 8);
        var cells = new Dictionary<(int X, int Z), List<VertexSample>>();

        foreach (var vertex in allVertices)
        {
            var sample = new VertexSample(vertex.X, vertex.Z, vertex.WorldHeight);
            var key = ToCell(sample.X, sample.Z, cellSize);
            if (!cells.TryGetValue(key, out var list))
            {
                list = new List<VertexSample>();
                cells[key] = list;
            }
            list.Add(sample);
        }

        var sampler = new MeshBackedHeightSampler(cells, cellSize, radius, maxRing)
        {
            SampleCount = surface.Count,
            _liveVertices = liveVertices
        };
        // Packed indices keep one triangle per face. The stable fill order matters
        // for coincident faces and for samples that lie exactly on a shared edge.
        int width = allVertices.Max(v => v.X) / TriangleCellSize + 1;
        int height = allVertices.Max(v => v.Z) / TriangleCellSize + 1;
        int capacity = pages.Sum(p => p.Clusters.Sum(c => c.Indices.Count / 3));
        int slots = checked(width * height);
        var sparse = slots > 65536 && slots > 16L * capacity ? new Dictionary<int, List<int>>() : null;
        var starts = sparse is null ? new int[slots + 1] : Array.Empty<int>();
        var surfaces = new List<SurfaceTriangle>(liveVertices is null ? capacity : 0);
        var liveFaces = liveVertices is null ? null : new List<SourceFace>(capacity);
        foreach (var cluster in pages.SelectMany(page => page.Clusters))
        {
            for (var i = 0; i + 2 < cluster.Indices.Count; i += 3)
            {
                var ia = cluster.Indices[i];
                var ib = cluster.Indices[i + 1];
                var ic = cluster.Indices[i + 2];
                if ((uint)ia >= cluster.Vertices.Count || (uint)ib >= cluster.Vertices.Count || (uint)ic >= cluster.Vertices.Count) continue;
                var a = cluster.Vertices[ia];
                var b = cluster.Vertices[ib];
                var c = cluster.Vertices[ic];
                // A lower duplicate X/Z is not necessarily a skirt: clipping and
                // quantization can give adjacent surface triangles slightly different
                // heights. Reject only vertical (zero projected area) triangles below.
                var triangle = new SurfaceTriangle(a, b, c);
                if (Math.Abs(triangle.Determinant) < 1e-9) continue;
                int faceIndex = liveFaces?.Count ?? surfaces.Count;
                if (liveFaces is null) surfaces.Add(triangle);
                else liveFaces.Add(new SourceFace(cluster, i));
                for (int z = triangle.MinZ / TriangleCellSize; z <= triangle.MaxZ / TriangleCellSize; z++)
                for (int x = triangle.MinX / TriangleCellSize; x <= triangle.MaxX / TriangleCellSize; x++)
                {
                    int slot = z * width + x;
                    if (sparse is null) starts[slot + 1]++;
                    else
                    {
                        if (!sparse.TryGetValue(slot, out var bucket)) sparse[slot] = bucket = new();
                        bucket.Add(faceIndex);
                    }
                }
            }
        }
        sampler._faces = surfaces;
        sampler._liveFaces = liveFaces;
        sampler._bucketWidth = width; sampler._bucketHeight = height;
        if (sparse is not null)
        {
            sampler._sparseBuckets = sparse;
            return sampler;
        }
        for (int i = 1; i < starts.Length; i++) starts[i] = checked(starts[i] + starts[i - 1]);
        var cursor = (int[])starts.Clone();
        var ids = new int[starts[^1]];
        // Read directly from the list during construction, without copying its backing array.
        var faces = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(surfaces);
        int faceCount = liveFaces?.Count ?? faces.Length;
        for (int i = 0; i < faceCount; i++)
        {
            var face = liveFaces is null ? faces[i] : liveFaces[i].Read();
            for (int z = face.MinZ / TriangleCellSize; z <= face.MaxZ / TriangleCellSize; z++)
            for (int x = face.MinX / TriangleCellSize; x <= face.MaxX / TriangleCellSize; x++)
                ids[cursor[z * width + x]++] = i;
        }
        sampler._bucketStarts = starts; sampler._bucketTriangles = ids;
        return sampler;
    }

    public bool TrySample(double x, double z, out float height)
    {
        // Un grand triangle plat peut ne posséder aucun sommet dans le rayon de
        // recherche. Retomber alors sur GameData réintroduisait l'ancienne montagne
        // dans les autres LOD. Interpoler la surface avant le secours par proximité.
        var cell = ToCell(x, z, TriangleCellSize);
        if ((uint)cell.X < (uint)_bucketWidth && (uint)cell.Z < (uint)_bucketHeight)
        {
            int slot = cell.Z * _bucketWidth + cell.X;
            var faces = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_faces);
            foreach (int id in Bucket(slot))
            {
                var face = _liveFaces is null ? faces[id] : _liveFaces[id].Read();
                if (face.TrySample(x, z, out height)) return true;
            }
        }
        return TrySampleNearest(x, z, out height);
    }

    // All samples in a run share a bucket and a Z coordinate. Process its faces in
    // insertion order, filling only uncovered positions (the same tie rule as TrySample).
    internal void SampleRow(double[] xs, int[] columns, int width, double z, Span<float> heights)
    {
        heights.Fill(float.NaN);
        if (_liveFaces is not null)
        {
            for (int i = 0; i < width; i++)
                if (TrySample(xs[i], z, out float value)) heights[i] = value;
            return;
        }
        int bucketZ = (int)Math.Floor(z / TriangleCellSize);
        if ((uint)bucketZ < (uint)_bucketHeight)
        {
            var faces = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_faces);
            for (int start = 0; start < width;)
            {
                int column = columns[start], end = start + 1;
                while (end < width && columns[end] == column) end++;
                if ((uint)column < (uint)_bucketWidth)
                {
                    int bucket = bucketZ * _bucketWidth + column;
                    int missing = end - start;
                    foreach (int id in Bucket(bucket))
                    {
                        if (missing == 0) break;
                        ref readonly var triangle = ref faces[id];
                        if (z < triangle.MinZ - 1 || z > triangle.MaxZ + 1) continue;
                        missing -= triangle.SampleRun(xs, z, heights, start, end);
                    }
                }
                start = end;
            }
        }
        for (int i = 0; i < width; i++)
            if (float.IsNaN(heights[i]) && TrySampleNearest(xs[i], z, out float value)) heights[i] = value;
    }

    private ReadOnlySpan<int> Bucket(int slot)
    {
        if (_sparseBuckets is not null)
            return System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_sparseBuckets.GetValueOrDefault(slot));
        return _bucketTriangles.AsSpan(_bucketStarts[slot], _bucketStarts[slot + 1] - _bucketStarts[slot]);
    }

    internal static int BucketColumn(double x) => (int)Math.Floor(x / TriangleCellSize);

    private bool TrySampleNearest(double x, double z, out float height)
    {
        var baseCell = ToCell(x, z, _cellSize);
        // Far LOD gutters can extend well beyond every populated search cell.
        if (baseCell.X < _minCellX - _maxRing || baseCell.X > _maxCellX + _maxRing ||
            baseCell.Z < _minCellZ - _maxRing || baseCell.Z > _maxCellZ + _maxRing)
        {
            height = 0;
            return false;
        }
        var radiusSq = _defaultRadius * _defaultRadius;
        var best = new NearestAccumulator(stackalloc double[8], stackalloc float[8]);

        for (var ring = 0; ring <= _maxRing; ring++)
        {
            for (var dz = -ring; dz <= ring; dz++)
            {
                for (var dx = -ring; dx <= ring; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring)
                    {
                        continue;
                    }

                    if (!_cells.TryGetValue((baseCell.X + dx, baseCell.Z + dz), out var list))
                    {
                        continue;
                    }

                    foreach (var sample in list)
                    {
                        var sx = sample.X - x;
                        var sz = sample.Z - z;
                        var distSq = (sx * sx) + (sz * sz);
                        if (distSq <= 1e-8)
                        {
                            height = ReadHeight(sample);
                            return true;
                        }

                        if (distSq <= radiusSq)
                        {
                            best.Add(distSq, ReadHeight(sample));
                        }
                    }
                }
            }

            if (best.Count >= 4)
            {
                break;
            }
        }

        if (best.TryGetWeightedHeight(out height))
        {
            return true;
        }

        height = 0f;
        return false;
    }

    private static (int X, int Z) ToCell(double x, double z, double cellSize)
        => ((int)Math.Floor(x / cellSize), (int)Math.Floor(z / cellSize));

    private static double EstimateMedianSpacing(IEnumerable<MeshVertex> vertices)
    {
        var xs = vertices.Select(v => v.X).Distinct().OrderBy(v => v).ToList();
        var zs = vertices.Select(v => v.Z).Distinct().OrderBy(v => v).ToList();
        var dx = MedianPositiveStep(xs);
        var dz = MedianPositiveStep(zs);
        var spacing = Math.Min(dx, dz);
        if (!double.IsFinite(spacing) || spacing <= 0)
        {
            spacing = Math.Max(dx, dz);
        }
        if (!double.IsFinite(spacing) || spacing <= 0)
        {
            spacing = 32.0;
        }
        return spacing;
    }

    private static double MedianPositiveStep(IReadOnlyList<int> values)
    {
        if (values.Count < 2)
        {
            return double.NaN;
        }

        var steps = new List<int>();
        for (var i = 1; i < values.Count; i++)
        {
            var step = values[i] - values[i - 1];
            if (step > 0)
            {
                steps.Add(step);
            }
        }

        if (steps.Count == 0)
        {
            return double.NaN;
        }

        steps.Sort();
        return steps[steps.Count / 2];
    }

    private float ReadHeight(VertexSample sample)
        => _liveVertices is not null && _liveVertices.TryGetColumnSurfaceHeight((int)sample.X, (int)sample.Z, out float value)
            ? value : sample.Height;

    private readonly record struct VertexSample(double X, double Z, float Height);

    private readonly record struct SourceFace(MeshCluster Cluster, int Offset)
    {
        public SurfaceTriangle Read() => new(Cluster.Vertices[Cluster.Indices[Offset]],
            Cluster.Vertices[Cluster.Indices[Offset + 1]], Cluster.Vertices[Cluster.Indices[Offset + 2]]);
    }

    private readonly struct SurfaceTriangle
    {
        public readonly ushort MinX, MaxX, MinZ, MaxZ;
        private readonly ushort _cx, _cz;
        private readonly int _bzCz, _cxBx, _czAz, _axCx;
        private readonly float _ah, _bh, _ch;
        public readonly double Determinant;

        public SurfaceTriangle(MeshVertex a, MeshVertex b, MeshVertex c)
        {
            MinX = (ushort)Math.Min(a.X, Math.Min(b.X, c.X)); MaxX = (ushort)Math.Max(a.X, Math.Max(b.X, c.X));
            MinZ = (ushort)Math.Min(a.Z, Math.Min(b.Z, c.Z)); MaxZ = (ushort)Math.Max(a.Z, Math.Max(b.Z, c.Z));
            _cx = (ushort)c.X; _cz = (ushort)c.Z;
            _bzCz = b.Z - c.Z; _cxBx = c.X - b.X; _czAz = c.Z - a.Z; _axCx = a.X - c.X;
            _ah = a.WorldHeight; _bh = b.WorldHeight; _ch = c.WorldHeight;
            Determinant = (double)_bzCz * _axCx - (double)_cxBx * _czAz;
        }

        public int SampleRun(double[] xs, double z, Span<float> heights, int start, int end)
        {
            int filled = 0;
            double az = _cxBx * (z - _cz), bz = _axCx * (z - _cz);
            for (int i = start; i < end; i++)
            {
                if (!float.IsNaN(heights[i])) continue;
                double x = xs[i];
                if (x < MinX - 1 || x > MaxX + 1) continue;
                double dx = x - _cx;
                double a = (_bzCz * dx + az) / Determinant;
                double b = (_czAz * dx + bz) / Determinant;
                double c = 1d - a - b;
                if (a >= -1e-7 && b >= -1e-7 && c >= -1e-7)
                {
                    heights[i] = (float)(a * _ah + b * _bh + c * _ch);
                    filled++;
                }
            }
            return filled;
        }

        public bool TrySample(double x, double z, out float height)
        {
            height = 0;
            // The barycentric tolerance can extend the projection by at most
            // 2 * 1e-7 * 65535 raw units. Leave a full unit around the box.
            if (x < MinX - 1 || x > MaxX + 1 || z < MinZ - 1 || z > MaxZ + 1) return false;
            double dx = x - _cx, dz = z - _cz;
            double a = (_bzCz * dx + _cxBx * dz) / Determinant;
            double b = (_czAz * dx + _axCx * dz) / Determinant;
            double c = 1d - a - b;
            if (!(a >= -1e-7 && b >= -1e-7 && c >= -1e-7)) return false;
            height = (float)(a * _ah + b * _bh + c * _ch);
            return true;
        }
    }

    private ref struct NearestAccumulator
    {
        private readonly int _capacity;
        private readonly Span<double> _distances;
        private readonly Span<float> _heights;

        public int Count { get; private set; }

        public NearestAccumulator(Span<double> distances, Span<float> heights)
        {
            _capacity = distances.Length;
            _distances = distances;
            _heights = heights;
            Count = 0;
        }

        public void Add(double distanceSq, float height)
        {
            if (!double.IsFinite(distanceSq) || !float.IsFinite(height))
            {
                return;
            }

            if (Count < _capacity)
            {
                _distances[Count] = distanceSq;
                _heights[Count] = height;
                Count++;
                return;
            }

            var worstIndex = 0;
            var worstDistance = _distances[0];
            for (var i = 1; i < Count; i++)
            {
                if (_distances[i] > worstDistance)
                {
                    worstDistance = _distances[i];
                    worstIndex = i;
                }
            }

            if (distanceSq < worstDistance)
            {
                _distances[worstIndex] = distanceSq;
                _heights[worstIndex] = height;
            }
        }

        public bool TryGetWeightedHeight(out float height)
        {
            if (Count <= 0)
            {
                height = 0f;
                return false;
            }

            double sum = 0.0;
            double weightSum = 0.0;
            for (var i = 0; i < Count; i++)
            {
                var w = 1.0 / Math.Max(1e-6, _distances[i]);
                sum += _heights[i] * w;
                weightSum += w;
            }

            height = weightSum > 1e-12 ? (float)(sum / weightSum) : _heights[0];
            return true;
        }
    }
}

