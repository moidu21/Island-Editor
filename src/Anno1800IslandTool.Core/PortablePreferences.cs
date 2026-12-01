using System.Text.Json;
using System.Text.Json.Nodes;
namespace Anno1800IslandTool.Core;
/// <summary>Portable preferences; legacy locations are read only on first creation.</summary>
public sealed class PortablePreferences
{
    public static PortablePreferences Default { get; } = new(AppContext.BaseDirectory,
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
    private readonly object gate = new();
    private readonly string roaming, local, workspace;
    public string FilePath { get; }
    public PortablePreferences(string programDirectory, string roamingDirectory, string localDirectory)
    {
        workspace = Path.Combine(programDirectory, "workspace");
        FilePath = Path.Combine(workspace, "preferences.json");
        roaming = Path.Combine(roamingDirectory, "Anno1800IslandTool");
        local = Path.Combine(localDirectory, "Anno1800IslandTool");
    }
    public T Get<T>(string key, T fallback = default)
    {
        lock (gate) { var data = Load(); return data[key] is null ? fallback : data[key]!.Deserialize<T>(); }
    }
    public void Set<T>(string key, T value)
    {
        lock (gate) { var data = Load(); data[key] = JsonSerializer.SerializeToNode(value); Write(data); }
    }
    private JsonObject Load()
    {
        if (File.Exists(FilePath))
            return JsonNode.Parse(File.ReadAllText(FilePath)) as JsonObject ?? throw new JsonException("Invalid preferences object.");
        string Legacy(params string[] paths)
        {
            foreach (var path in paths) if (File.Exists(path)) return File.ReadAllText(path).Trim();
            return "";
        }
        var recovery = Legacy(Path.Combine(roaming, "recovery-enabled.txt"));
        var data = new JsonObject
        {
            ["UserName"] = Legacy(Path.Combine(roaming, "user-name.txt")),
            ["Language"] = Legacy(Path.Combine(roaming, "ui-language.txt")),
            ["GameFolder"] = Legacy(Path.Combine(roaming, "game-folder.txt"), Path.Combine(workspace, "game-folder.txt"), Path.Combine(local, "native-islands", "game-folder.txt")),
            ["RecoveryEnabled"] = !bool.TryParse(recovery, out var enabled) || enabled
        };
        var display = Path.Combine(local, "workspace.json");
        if (File.Exists(display))
        {
            try { data["Display"] = JsonNode.Parse(File.ReadAllText(display)); }
            catch (JsonException) { }
        }
        Write(data);
        return data;
    }
    private void Write(JsonObject data)
    {
        Directory.CreateDirectory(workspace);
        var temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, data.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, FilePath, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
