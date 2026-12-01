namespace Anno1800IslandTool.Core.Models;

public sealed class MaterialDefinition
{
    public int Id { get; set; }
    public string? Type { get; set; }
    public string? FileName { get; set; }
    public float? Repetition { get; set; }
    public float? AlphaSharpness { get; set; }
    public string? GroundType { get; set; }
    public string? ObjectFileName { get; set; }
    // MaterialIDs2 stores five bits. Object entries can also have IDs below 32.
    public bool IsPaintableSurface() => Id is >= 0 and < 32
        && (Type?.Trim() == "0" || (string.IsNullOrWhiteSpace(Type) && !string.IsNullOrWhiteSpace(FileName)));

    public Dictionary<string, string> RawFields { get; set; } = new();
}
