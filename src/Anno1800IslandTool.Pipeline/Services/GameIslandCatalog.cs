using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Anno1800IslandTool.Pipeline.Services;

public sealed record GameIslandChoice(string InternalPath)
{
    private static readonly Lazy<Dictionary<string,(int Coasts,int Buildings)>> Survey = new(() =>
    {
        using var stream = typeof(GameIslandChoice).Assembly.GetManifestResourceStream("Anno1800IslandTool.Pipeline.Resources.NativeIslandSurvey.tsv")!;
        using var reader = new StreamReader(stream);
        var entries = new Dictionary<string,(int,int)>(StringComparer.OrdinalIgnoreCase);
        while (reader.ReadLine() is string row)
        {
            var fields = row.Split('\t');
            entries.Add(Path.ChangeExtension(fields[0], "a7minfo"), (int.Parse(fields[1]),int.Parse(fields[2])));
        }
        return entries;
    });
    // Populated only when scanning the installed game. Mod copies can have edited coasts and objects.
    public int? SurveyedCoasts { get; private init; }
    public int? SurveyedBuildings { get; private init; }
    internal static bool IsSurveyedVariant(string path) => Survey.Value.ContainsKey(path);
    internal static GameIslandChoice FromInstallation(string path) =>
        Survey.Value.TryGetValue(path, out var entry)
            ? new(path) { SurveyedCoasts=entry.Coasts, SurveyedBuildings=entry.Buildings }
            : new(path);

    public string Name => Path.GetFileNameWithoutExtension(InternalPath);
    public string Variant => Name.Contains("river", StringComparison.OrdinalIgnoreCase) ? Anno1800IslandTool.Core.Localization.TextCatalog.T("Variante rivière") : Anno1800IslandTool.Core.Localization.TextCatalog.T("Variante principale");
    public override string ToString() => Name + " — " + Variant + " — " + InternalPath;
}
public sealed class GameIslandCatalog(IslandToolProcess process)
{
    public static string CacheFolder => Path.Combine(RdaGameResources.WorkspaceFolder, "native-islands", "catalog");
    public static string[] Archives(string folder)
    {
        if (Directory.Exists(Path.Combine(folder, "maindata"))) folder = Path.Combine(folder, "maindata");
        var files = Directory.GetFiles(folder, "*.rda").Where(p => Regex.IsMatch(Path.GetFileName(p), @"^data\d+\.rda$", RegexOptions.IgnoreCase))
            .OrderBy(p => int.Parse(Regex.Match(Path.GetFileName(p), @"\d+").Value)).ToArray();
        if (files.Length == 0) throw new IOException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Aucune archive data*.rda trouvée dans ce dossier."));
        return files;
    }
    public async Task<GameIslandChoice[]> ScanAsync(string gameFolder, string cache, IProgress<string>? progress, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var archives = Archives(gameFolder);
        var signature = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", archives.Select(p => p + "|" + new FileInfo(p).Length + "|" + File.GetLastWriteTimeUtc(p).Ticks)))));
        var target = Path.Combine(cache, signature);
        if (!File.Exists(Path.Combine(target, "complete")))
        {
            Directory.CreateDirectory(target);
            await process.ExtractGameFilesAsync(archives, target, @"(?i)\.a7minfo$",
                (current, total, file) => progress?.Report(Anno1800IslandTool.Core.Localization.TextCatalog.F($"Lecture des archives : {current}/{total} — {file}")), token);
            token.ThrowIfCancellationRequested(); File.WriteAllText(Path.Combine(target, "complete"), signature);
        }
        return Directory.GetFiles(target, "*.a7minfo", SearchOption.AllDirectories)
            .Select(p => GameIslandChoice.FromInstallation(Path.GetRelativePath(target, p).Replace('\\', '/'))).OrderBy(p => p.InternalPath, StringComparer.OrdinalIgnoreCase).ToArray();
    }
    public static string ExtractionFilter(GameIslandChoice choice)
    {
        var path = choice.InternalPath.Replace('\\', '/');
        if (!path.StartsWith("data/", StringComparison.OrdinalIgnoreCase) || path.Split('/').Contains("..")) throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Chemin d’île invalide."));
        var directory = path[..(path.LastIndexOf('/') + 1)];
        return "(?i)^" + Regex.Escape(directory) + "(?:" + Regex.Escape(choice.Name) + @"\.[^/]+|_gamedata/" + Regex.Escape(choice.Name) + @"/.*)$";
    }
    public async Task<string> ExtractAsync(string gameFolder, GameIslandChoice choice, string output, IProgress<string>? progress, CancellationToken token)
    {
        var archives = Archives(gameFolder); Directory.CreateDirectory(output);
        await process.ExtractGameFilesAsync(archives, output, ExtractionFilter(choice),
            (current, total, _) => progress?.Report(Anno1800IslandTool.Core.Localization.TextCatalog.F($"Extraction de {choice.Name} : {current}/{total}")), token);
        var info = SafePath(output, choice.InternalPath);
        if (!File.Exists(info) || !File.Exists(Path.ChangeExtension(info, ".a7m"))) throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Les fichiers de l’île sont incomplets."));
        return info;
    }
    public static string SafePath(string root, string relative)
    {
        var prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var result = Path.GetFullPath(Path.Combine(prefix, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!result.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Chemin hors du dossier de travail."));
        return result;
    }
}
