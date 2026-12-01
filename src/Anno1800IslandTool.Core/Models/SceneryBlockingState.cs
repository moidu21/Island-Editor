namespace Anno1800IslandTool.Core.Models;
public sealed class SceneryBlockingState
{
    public Dictionary<string, float[]> Bounds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<long, string> Animated { get; set; } = new();
    public Dictionary<int, int> PreviousCells { get; set; } = new();
    public int Width { get; set; }
    public int Height { get; set; }
    public int BlockedArea { get; set; }
}
