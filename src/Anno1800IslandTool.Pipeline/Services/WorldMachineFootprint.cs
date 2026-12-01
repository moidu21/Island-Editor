using Anno1800IslandTool.Core.Localization;
using System.Numerics;
using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;

namespace Anno1800IslandTool.Pipeline.Services;

public static class WorldMachineFootprint
{
    // Clip each triangle at sea level before projecting it: submerged corners
    // must not expand the footprint to the full source ocean rectangle.
    public static bool[] Build(WorldMachinePackage source, Int2 grid)
    {
        if(source.Relief is null)return Build(source.Positions,source.Triangles,source.Minimum,source.Size,source.SeaLevel,grid);
        var mesh=source.Relief.Mesh(source.Size,2);
        return Build(mesh.Positions.Select(p=>new Vector3(p.X/32,p.Y,p.Z/32)).ToArray(),mesh.Triangles,Vector3.Zero,source.Size,0,grid);
    }

    public static bool[] Build(IReadOnlyList<Vector3> positions,
        IEnumerable<(int A, int B, int C)> triangles, Vector3 minimum,
        float size, float seaLevel, Int2 grid)
    {
        if (grid.X <= 0 || grid.Y <= 0 || size <= 0) throw new ArgumentException(TextCatalog.T("Invalid footprint dimensions"));
        var land = new bool[checked(grid.X * grid.Y)];
        foreach (var (a, b, c) in triangles)
        {
            var input = new[] { positions[a], positions[b], positions[c] };
            if (input.All(p => p.Y <= seaLevel)) continue;
            var clipped = new List<Vector2>(4);
            for (int i = 0; i < 3; i++)
            {
                var p = input[i]; var q = input[(i + 1) % 3];
                void Add(Vector3 v) => clipped.Add(new((v.X - minimum.X) / size * grid.X, (v.Z - minimum.Z) / size * grid.Y));
                if (p.Y >= seaLevel) Add(p);
                if ((p.Y < seaLevel && q.Y > seaLevel) || (p.Y > seaLevel && q.Y < seaLevel))
                    Add(Vector3.Lerp(p, q, (seaLevel - p.Y) / (q.Y - p.Y)));
            }
            if (clipped.Count < 3) continue;
            int x0 = Math.Clamp((int)MathF.Floor(clipped.Min(p => p.X)), 0, grid.X - 1);
            int x1 = Math.Clamp((int)MathF.Floor(clipped.Max(p => p.X)), 0, grid.X - 1);
            int y0 = Math.Clamp((int)MathF.Floor(clipped.Min(p => p.Y)), 0, grid.Y - 1);
            int y1 = Math.Clamp((int)MathF.Floor(clipped.Max(p => p.Y)), 0, grid.Y - 1);
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                if (Intersects(clipped, x, y)) land[y * grid.X + x] = true;
        }
        if (!land.Any(v => v)) throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("World Machine : aucune terre émergée pour définir l’emprise."));
        // One grid cell of coastal allowance; no mesh or height edits.
        var mask = (bool[])land.Clone();
        for (int y = 0; y < grid.Y; y++) for (int x = 0; x < grid.X; x++)
            if (land[y * grid.X + x])
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                    if (x + dx >= 0 && x + dx < grid.X && y + dy >= 0 && y + dy < grid.Y)
                        mask[(y + dy) * grid.X + x + dx] = true;
        return mask;
    }

    private static bool Intersects(List<Vector2> polygon, int x, int y)
    {
        var center = new Vector2(x + .5f, y + .5f);
        for (int i = 0; i < polygon.Count; i++)
        {
            var edge = polygon[(i + 1) % polygon.Count] - polygon[i];
            var axis = new Vector2(-edge.Y, edge.X);
            float min = float.PositiveInfinity, max = float.NegativeInfinity;
            foreach (var p in polygon) { float d = Vector2.Dot(p - center, axis); min = Math.Min(min, d); max = Math.Max(max, d); }
            float radius = .5f * (Math.Abs(axis.X) + Math.Abs(axis.Y));
            if (min > radius + 1e-5f || max < -radius - 1e-5f) return false;
        }
        return true;
    }

    public static void Apply(IslandProject project, bool[] mask)
    {
        var grid = project.Root.ActiveMapGrid;
        if (mask.Length != grid.X * grid.Y || !mask.Any(v => v)) throw new ArgumentException(TextCatalog.T("Invalid footprint mask"));
        project.Root.ActiveMapGridBits = ActiveMapGridMaskCodec.Encode(grid, mask);
        project.Metadata.ActiveMapGrid = grid;
        project.Root.ActiveMapRect = project.Metadata.ActiveMapRect = ActiveMapGridMaskCodec.ComputeActiveRect(grid, mask, project.Root.ActiveMapRect);
        project.ModifiedSections.UnionWith(new[] { "Root", "ActiveMapGrid" });
        project.IsModified = true;
    }
}
