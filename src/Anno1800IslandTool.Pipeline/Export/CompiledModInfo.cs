using System.Text.Json;
using System.IO.Compression;
using Anno1800IslandTool.Pipeline.Services;
namespace Anno1800IslandTool.Pipeline.Export;

public static class CompiledModInfo
{
    public static string ModId(string author, bool session = false, int? poolGuid = null) => $"[{(session ? "Islands-Session" : "Islands")}] {IslandAuthor.Validate(author)}" + (poolGuid.HasValue ? " " + poolGuid.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "");

    public static string Create(string author, bool session = false, int? poolGuid = null)
    {
        author = IslandAuthor.Validate(author);
        string[] languages = ["Chinese", "English", "French", "German", "Italian", "Japanese", "Korean", "Polish", "Russian", "Spanish", "Taiwanese"];
        return JsonSerializer.Serialize(new
        {
            Version = "1.0.0",
            ModID = ModId(author,session,poolGuid),
            Category = languages.ToDictionary(language => language, _ => session ? "Islands/Session" : "Islands"),
            ModName = languages.ToDictionary(language => language, _ => $"{(session ? "Islands and sessions" : "Islands")} made by {author}")
        }, new JsonSerializerOptions { WriteIndented = true });
    }

    public static void WriteArchive(string compiledRoot, string archivePath, string author, CancellationToken token, bool session = false, int? poolGuid = null)
    {
        var folder = ModId(author,session,poolGuid);
        using var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create);
        foreach (var file in Directory.EnumerateFiles(compiledRoot, "*", SearchOption.AllDirectories))
        {
            token.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(compiledRoot, file).Replace('\\', '/');
            if(!GameModPayload.IsRuntimePath(relative))continue;
            // Only runtime files are delivered.
            var entry = relative.StartsWith("data/", StringComparison.OrdinalIgnoreCase) || relative.Equals("modinfo.json", StringComparison.OrdinalIgnoreCase)
                ? folder + "/" + relative : relative;
            if(relative.Equals("modinfo.json",StringComparison.OrdinalIgnoreCase))
            {
                using var writer=new StreamWriter(archive.CreateEntry(entry,CompressionLevel.Fastest).Open());
                writer.Write(GameModPayload.RuntimeModInfo(File.ReadAllText(file)));
            }
            else archive.CreateEntryFromFile(file, entry, CompressionLevel.Fastest);
        }
    }

    public static string ResolveAuthor(string? author, string islandDirectory)
    {
        if (!string.IsNullOrWhiteSpace(author)) return IslandAuthor.Validate(author);
        var parts = islandDirectory.Replace('\\', '/').Split('/');
        // Only the editor's author/island layout identifies an author unambiguously.
        if (parts.Length == 5 && parts[0] == "data" && parts[1] == "sessions" && parts[2] == "islands")
            return IslandAuthor.Validate(parts[3]);
        throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Le nom d’utilisateur est nécessaire pour générer modinfo.json."));
    }
}
