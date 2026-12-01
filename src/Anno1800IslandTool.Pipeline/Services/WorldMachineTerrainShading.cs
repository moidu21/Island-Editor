using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;
namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>One geometric normal field for all LODs; no changes to positions, UVs or indices.</summary>
public static class WorldMachineTerrainShading
{
    public static int Apply(IslandProject project, WorldMachinePackage source)
    {
        // Anno obtains fine normal detail from material textures and its height pages.
        // A tangent-space detail texture must not replace the geometric vertex basis:
        // the close shader combines that basis with the global height-derived normal.
        var sampler = new WorldMachineSampler(source);
        var pages = project.MeshPages.Values.Where(p => MeshPageClassifier.IsGeometryCandidateLod(p.Key));
        if (source.Size >= 768 && project.WorldMachineImport?.CleanImport == true)
        {
            // The importer builds separate vertices per page, including the duplicated skirt edges.
            // Reuse a bounded, page-local sampling cache on each worker.
            int total = 0;
            var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount) };
            Parallel.ForEach(pages, options, () => new Dictionary<(int X, int Z), Float3>(), (page, _, cache) =>
            {
                cache.Clear();
                Interlocked.Add(ref total, ShadePage(page, sampler, cache));
                return cache;
            }, _ => { });
            return total;
        }

        var samples = new Dictionary<(int X, int Z), Float3>();
        return pages.Sum(page => ShadePage(page, sampler, samples));
    }

    private static int ShadePage(MeshPage page, WorldMachineSampler sampler, Dictionary<(int X, int Z), Float3> cache)
    {
        int count = 0;
        foreach (var cluster in page.Clusters)
        foreach (var vertex in cluster.Vertices)
        {
            var key = (vertex.X, vertex.Z);
            if (!cache.TryGetValue(key, out var normal))
            {
                if (!sampler.Sample(vertex.X / 32f, vertex.Z / 32f, out _, out var n, out _)) continue;
                cache[key] = normal = new Float3(n.X, n.Y, n.Z);
            }
            TerrainVertexAttributeCodec.EncodeNormalAndTangentPreserveUv(vertex, normal, new Float3(-1, 0, 0));
            count++;
        }
        return count;
    }
}
