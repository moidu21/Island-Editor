using System.Text.RegularExpressions;
namespace Anno1800IslandTool.Pipeline.Services;
public static class EditorResourcePreloader
{
    public const string Version = "1";
    public static string[] SceneryFiles(string root) => Directory.EnumerateFiles(root, "*.prp", SearchOption.AllDirectories)
        .Order(StringComparer.OrdinalIgnoreCase).ToArray();
    public static string[] References(string root, CancellationToken token)
    {
        var references = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            token.ThrowIfCancellationRequested();
            var relative = "data/" + Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.EndsWith(".prp", StringComparison.OrdinalIgnoreCase) ||
                Regex.IsMatch(relative, @"(?i)/graphics/landscape/terrain/.*\.xml$")) references.Add(relative);
        }
        var guids = MineSlotService.Catalog.SelectMany(m => new[] { m.Guid, m.WorkAreaGuid })
            .Concat(new[] { "100417", "100849", "101061", "101062", "102498", "112691", "113750" }).ToHashSet();
        foreach (var model in PreviewSceneReader.AssetModels(root, guids, token).Values) references.Add(model);
        foreach (var asset in AnimatedSceneryPlacement.Catalog) references.Add(asset.File);
        return references.Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }
    public static async Task<string> PrepareAsync(RdaGameResources cache, string folder, IProgress<string>? progress, CancellationToken token, string? cacheFolder = null)
    {
        var root = await cache.PrepareAsync(folder, cacheFolder ?? RdaGameResources.CacheFolder, progress, token);
        var marker = Path.Combine(Path.GetDirectoryName(root)!, "editor-preload.complete");
        var version = Version + ":" + RdaGameResources.MetadataVersion;
        if (!File.Exists(marker) || File.ReadAllText(marker) != version)
        {
            var references = await Task.Run(() => References(root, token), token);
            await Task.Run(() => cache.EnsureAsync(folder, root, references, progress, token), token);
            token.ThrowIfCancellationRequested();
            File.WriteAllText(marker + ".tmp", version);
            File.Move(marker + ".tmp", marker, true);
        }
        return root;
    }
}
