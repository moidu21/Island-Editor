using System.Numerics;

namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>Split triangles at cluster boundaries without resampling their surface.</summary>
public static class TerrainMeshPartitioner
{
    public static (Vector3[] Positions, List<(int A, int B, int C)> Triangles) Split(
        Vector3[] positions, IReadOnlyList<(int A, int B, int C)> triangles, float stepX, float stepZ)
    {
        if (stepX <= 0 || stepZ <= 0) throw new ArgumentOutOfRangeException(nameof(stepX));
        var output = new List<Vector3>(positions.Length);
        var faces = new List<(int, int, int)>(triangles.Count);
        var indices = new Dictionary<Vector3, int>();
        int Add(Vector3 p)
        {
            if (indices.TryGetValue(p, out var index)) return index;
            index = output.Count; output.Add(p); indices.Add(p, index); return index;
        }
        // Shared source vertices inside a cell need only one coordinate lookup.
        var sourceIndices = new int[positions.Length];
        int AddSource(int source)
        {
            ref int encoded = ref sourceIndices[source];
            if (encoded == 0) encoded = Add(positions[source]) + 1;
            return encoded - 1;
        }
        Span<Vector3> points = stackalloc Vector3[3];
        Span<Vector3> first = stackalloc Vector3[12];
        Span<Vector3> second = stackalloc Vector3[12];
        foreach (var (a, b, c) in triangles)
        {
            points[0] = positions[a]; points[1] = positions[b]; points[2] = positions[c];
            var minX = (int)MathF.Floor(MathF.Min(points[0].X, MathF.Min(points[1].X, points[2].X)) / stepX);
            var maxX = (int)MathF.Floor(MathF.Max(points[0].X, MathF.Max(points[1].X, points[2].X)) / stepX);
            var minZ = (int)MathF.Floor(MathF.Min(points[0].Z, MathF.Min(points[1].Z, points[2].Z)) / stepZ);
            var maxZ = (int)MathF.Floor(MathF.Max(points[0].Z, MathF.Max(points[1].Z, points[2].Z)) / stepZ);
            // A triangle fully inside one cell survives all four clipping passes unchanged.
            if (minX == maxX && minZ == maxZ)
            {
                if (!(Vector3.Cross(points[1] - points[0], points[2] - points[0]).LengthSquared() < 1e-12f))
                    faces.Add((AddSource(a), AddSource(b), AddSource(c)));
                continue;
            }
            for (var z = minZ; z <= maxZ; z++)
            for (var x = minX; x <= maxX; x++)
            {
                var count = Clip(points, first, x * stepX, true, true);
                count = Clip(first[..count], second, (x + 1) * stepX, true, false);
                count = Clip(second[..count], first, z * stepZ, false, true);
                count = Clip(first[..count], second, (z + 1) * stepZ, false, false);
                var polygon = second[..count];
                for (var i = 1; i + 1 < count; i++)
                {
                    if (Vector3.Cross(polygon[i] - polygon[0], polygon[i + 1] - polygon[0]).LengthSquared() < 1e-12f) continue;
                    faces.Add((Add(polygon[0]), Add(polygon[i]), Add(polygon[i + 1])));
                }
            }
        }
        return (output.ToArray(), faces);
    }

    private static int Clip(ReadOnlySpan<Vector3> input, Span<Vector3> result, float edge, bool xAxis, bool lower)
    {
        int count = 0;
        if (input.IsEmpty) return count;
        float Coordinate(Vector3 p) => xAxis ? p.X : p.Z;
        var previous = input[^1];
        var previousInside = lower ? Coordinate(previous) >= edge : Coordinate(previous) <= edge;
        foreach (var current in input)
        {
            var inside = lower ? Coordinate(current) >= edge : Coordinate(current) <= edge;
            if (inside != previousInside)
            {
                // Canonical edge order gives adjacent source faces identical intersections.
                var lo = Coordinate(previous) < Coordinate(current) ? previous : current;
                var hi = Coordinate(previous) < Coordinate(current) ? current : previous;
                var point = Vector3.Lerp(lo, hi, (edge - Coordinate(lo)) / (Coordinate(hi) - Coordinate(lo)));
                if (xAxis) point.X = edge; else point.Z = edge;
                result[count++] = point;
            }
            if (inside) result[count++] = current;
            previous = current; previousInside = inside;
        }
        return count;
    }
}
