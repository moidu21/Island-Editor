namespace Anno1800IslandTool.Core.Models;

public sealed class MaterialSetDefinition
{
    public string FileName { get; set; } = string.Empty;
    public int? ShaderType { get; set; }

    public bool UsesArcticShading(string fallbackName) => ShaderType.HasValue
        ? ShaderType.Value == 1
        : (Path.GetFileNameWithoutExtension(fallbackName) ?? string.Empty).StartsWith("arctic", StringComparison.OrdinalIgnoreCase);

    public List<MaterialDefinition> Materials { get; set; } = new();
}
