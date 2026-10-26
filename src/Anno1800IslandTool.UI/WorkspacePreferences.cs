using System.IO;
using System.Text.Json;

namespace Anno1800IslandTool.UI;

// Display preferences only: never serialize project data or editing transactions.
internal sealed class WorkspacePreferences
{
    public double TerrainWidth { get; set; } = 350;
    public double MaterialsWidth { get; set; } = 360;
    public int Quality { get; set; } = 1;
    public bool Ocean { get; set; } = true;
    public bool Economy { get; set; } = true;
    public bool AnimateWater { get; set; } = true;
    public bool Scenery { get; set; } = true;
    public bool Rivers { get; set; } = true;
    public bool Guides { get; set; }
    public static WorkspacePreferences Current { get; } = Load();
    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Anno1800IslandTool", "workspace.json");
    private static WorkspacePreferences Load()
    {
        try { return JsonSerializer.Deserialize<WorkspacePreferences>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }
    public static double ClampWidth(double value, double fallback) => double.IsFinite(value) ? Math.Clamp(value, 310, 560) : fallback;
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(this));
            File.Move(FilePath + ".tmp", FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { System.Diagnostics.Trace.WriteLine(Anno1800IslandTool.Core.Localization.TextCatalog.T("Préférences d’affichage non enregistrées : ") + ex.Message); }
    }
}
