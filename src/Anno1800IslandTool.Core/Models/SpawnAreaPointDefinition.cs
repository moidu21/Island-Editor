using Anno1800IslandTool.Core.Common;

namespace Anno1800IslandTool.Core.Models;

public sealed class SpawnAreaPointDefinition
{
    public Float3 Position { get; set; }
    public string? Tag { get; set; }
    public int? CategoryId { get; set; }
    public int? AreaId { get; set; }
    public RectI? Bounds { get; set; }
    public int GridWidth { get; set; }
    public int GridHeight { get; set; }
    public int[] Cells { get; set; } = [];

    public SpawnAreaPointDefinition AtPosition(Float3 position, string? tag)
    {
        int dx = (int)Math.Round(position.X - Position.X), dz = (int)Math.Round(position.Z - Position.Z);
        var bounds = Bounds is { } r ? new RectI(r.Left + dx, r.Top + dz, r.Right + dx, r.Bottom + dz) : (RectI?)null;
        if (bounds is { } b && (b.Left < 0 || b.Top < 0 || b.Right > GridWidth || b.Bottom > GridHeight))
            throw new ArgumentOutOfRangeException(nameof(position), Anno1800IslandTool.Core.Localization.TextCatalog.T("La zone d’apparition doit rester dans la carte."));
        return new SpawnAreaPointDefinition
        {
            Position = Bounds is null ? position : new Float3(Position.X + dx, position.Y, Position.Z + dz),
            Tag = tag, CategoryId = CategoryId, AreaId = AreaId, Bounds = bounds,
            GridWidth = GridWidth, GridHeight = GridHeight,
            Cells = Cells.Select(i => checked(i + dz * GridWidth + dx)).ToArray()
        };
    }
}
