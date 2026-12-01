namespace Anno1800IslandTool.Core.Terrain;

/// <summary>XZ bounds of short vertex runs for querying the other editable LODs of a brush stroke.</summary>
public sealed class TerrainBrushClusterIndex
{
    private const int RunLength = 256;
    private readonly Dictionary<int, List<Run>> _runs = new();
    public IReadOnlyList<int> Lods { get; }

    public TerrainBrushClusterIndex(IEnumerable<MeshPage> pages, int displayedLod, CancellationToken token = default)
    {
        foreach (var page in pages)
        {
            token.ThrowIfCancellationRequested();
            if (!_runs.TryGetValue(page.Key.Lod, out var runs)) _runs.Add(page.Key.Lod, runs = new());
            foreach (var cluster in page.Clusters)
                for (int start = 0; start < cluster.Vertices.Count; start += RunLength)
                {
                    int end = Math.Min(start + RunLength, cluster.Vertices.Count);
                    int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
                    for (int i = start; i < end; i++)
                    {
                        var v = cluster.Vertices[i];
                        minX = Math.Min(minX, v.X); maxX = Math.Max(maxX, v.X);
                        minZ = Math.Min(minZ, v.Z); maxZ = Math.Max(maxZ, v.Z);
                    }
                    runs.Add(new(page, cluster, start, end, minX, maxX, minZ, maxZ));
                }
        }
        Lods = _runs.Keys.Append(displayedLod).Distinct().Order().ToArray();
    }

    public void AppendCircle(int lod, double x, double z, double radius, List<TerrainBrushVertexHit> hits)
    {
        if (!_runs.TryGetValue(lod, out var runs)) return;
        double squaredRadius = radius * radius;
        foreach (var run in runs)
        {
            if (x + radius < run.MinX || x - radius > run.MaxX || z + radius < run.MinZ || z - radius > run.MaxZ) continue;
            for (int i = run.Start; i < run.End; i++)
            {
                var v = run.Cluster.Vertices[i];
                double dx = v.X - x, dz = v.Z - z, squaredDistance = dx * dx + dz * dz;
                if (squaredDistance <= squaredRadius)
                    hits.Add(new(run.Page, v, Math.Sqrt(squaredDistance), v.DecodedHeight));
            }
        }
    }

    private readonly record struct Run(MeshPage Page, MeshCluster Cluster, int Start, int End,
        int MinX, int MaxX, int MinZ, int MaxZ);
}
