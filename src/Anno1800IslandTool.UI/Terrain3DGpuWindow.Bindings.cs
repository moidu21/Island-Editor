using Anno1800IslandTool.Core.Terrain;

namespace Anno1800IslandTool.UI;

public partial class Terrain3DGpuWindow
{
    // A welded position can have several source vertices on different pages. Keep their
    // original order, including coincident skirts, in a single packed array.
    private sealed class GpuVertexBindings(int capacity)
    {
        public readonly Dictionary<MeshVertex, int> Positions = new(capacity, ReferenceEqualityComparer.Instance);
        private int[] _starts = [];
        private MeshVertex[] _sources = [];

        public void Pack(IReadOnlyList<MeshPage> pages, IReadOnlyList<int> counts, int[] sourceRemap, CancellationToken token)
        {
            _starts = new int[counts.Count + 1];
            for (int i = 0; i < counts.Count; i++) _starts[i + 1] = _starts[i] + counts[i];
            _sources = new MeshVertex[_starts[^1]];
            var cursor = (int[])_starts.Clone();
            int sourceIndex = 0;
            foreach (var page in pages)
            {
                token.ThrowIfCancellationRequested();
                foreach (var cluster in page.Clusters)
                    foreach (var vertex in cluster.Vertices)
                    {
                        int index = sourceRemap[sourceIndex++];
                        Positions[vertex] = index;
                        _sources[cursor[index]++] = vertex;
                    }
            }
        }

        public ReadOnlySpan<MeshVertex> Sources(int index)
            => _sources.AsSpan(_starts[index], _starts[index + 1] - _starts[index]);
    }
}
