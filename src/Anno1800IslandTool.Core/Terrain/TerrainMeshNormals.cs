using System.Numerics;

namespace Anno1800IslandTool.Core.Terrain;

/// <summary>Incident faces in mesh order, for exact normal updates after moving vertices.</summary>
public sealed class TerrainMeshNormals
{
    private readonly int[] _starts;
    private readonly int[] _faces;

    public TerrainMeshNormals(int vertexCount, IReadOnlyList<int> indices)
    {
        _starts = new int[vertexCount + 1];
        int count = indices.Count - indices.Count % 3;
        for (int i = 0; i < count; i++) _starts[indices[i] + 1]++;
        for (int i = 1; i < _starts.Length; i++) _starts[i] += _starts[i - 1];
        _faces = new int[count];
        var cursor = (int[])_starts.Clone();
        for (int i = 0; i < count; i += 3)
            for (int corner = 0; corner < 3; corner++)
                _faces[cursor[indices[i + corner]]++] = i;
    }

    public static Vector3[] Compute(IReadOnlyList<Vector3> positions, IReadOnlyList<int> indices)
    {
        var normals = new Vector3[positions.Count];
        for (int i = 0; i + 2 < indices.Count; i += 3)
        {
            int a = indices[i], b = indices[i + 1], c = indices[i + 2];
            var normal = FaceNormal(positions[a], positions[b], positions[c]);
            normals[a] += normal;
            normals[b] += normal;
            normals[c] += normal;
        }
        for (int i = 0; i < normals.Length; i++) normals[i] = Normalize(normals[i]);
        return normals;
    }

    public HashSet<int> Update(IReadOnlyList<Vector3> positions, IReadOnlyList<int> indices,
        IList<Vector3> normals, IReadOnlyCollection<int> movedVertices)
    {
        var affected = new HashSet<int>(movedVertices);
        foreach (int vertex in movedVertices)
        {
            for (int j = _starts[vertex]; j < _starts[vertex + 1]; j++)
            {
                int face = _faces[j];
                affected.Add(indices[face]);
                affected.Add(indices[face + 1]);
                affected.Add(indices[face + 2]);
            }
        }
        foreach (int vertex in affected)
        {
            var sum = Vector3.Zero;
            for (int j = _starts[vertex]; j < _starts[vertex + 1]; j++)
            {
                int face = _faces[j];
                sum += FaceNormal(positions[indices[face]], positions[indices[face + 1]],
                    positions[indices[face + 2]]);
            }
            normals[vertex] = Normalize(sum);
        }
        return affected;
    }

    private static Vector3 FaceNormal(Vector3 a, Vector3 b, Vector3 c)
    {
        var face = Vector3.Cross(b - a, c - a);
        return face.LengthSquared() > 0.000001f && float.IsFinite(face.X) &&
            float.IsFinite(face.Y) && float.IsFinite(face.Z) ? face : Vector3.Zero;
    }

    private static Vector3 Normalize(Vector3 sum)
    {
        var normal = sum.LengthSquared() > 0.000001f ? Vector3.Normalize(sum) : Vector3.UnitY;
        return normal.Y < 0 ? -normal : normal;
    }
}
