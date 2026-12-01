using System.IO;
using System.Windows;
using Anno1800IslandTool.Pipeline.Services;
namespace Anno1800IslandTool.UI;
internal static class GameResourcesUi
{
    private static (RdaGameResources Cache, string Folder, string Root)? preparedSession;
    private static string signature = "";
    private static string[] sceneryFiles = [];
    internal static string[] SceneryFiles(string root) => preparedSession is { } session && session.Root == root
        ? sceneryFiles : EditorResourcePreloader.SceneryFiles(root);
    private static readonly SemaphoreSlim preloadGate = new(1, 1);
    internal static async Task PreloadAsync(string folder, IProgress<string>? progress, CancellationToken token)
    {
        await preloadGate.WaitAsync(token);
        try { await PreloadCoreAsync(folder, progress, token); }
        finally { preloadGate.Release(); }
    }
    private static async Task PreloadCoreAsync(string folder, IProgress<string>? progress, CancellationToken token)
    {
        folder = RdaGameResources.NormalizeGameFolder(folder);
        var currentSignature = RdaGameResources.Signature(GameIslandCatalog.Archives(folder));
        if (preparedSession is { } existing && string.Equals(existing.Folder, folder, StringComparison.OrdinalIgnoreCase) && signature == currentSignature && Directory.Exists(existing.Root)) return;
        var previousRoot = RdaGameResources.ActiveDataRoot;
        try
        {
            var tools = await new IslandToolInstaller().EnsureAsync(Path.Combine(AppContext.BaseDirectory, "tools"), progress, token);
            var process = new IslandToolProcess(tools, Environment.ProcessPath);
            var cache = new RdaGameResources(process);
            var root = await EditorResourcePreloader.PrepareAsync(cache, folder, progress, token);
            // Prepare the same persistent island-path catalog used by the game-island browser.
            await new GameIslandCatalog(process).ScanAsync(folder, GameIslandCatalog.CacheFolder, progress, token);
            progress?.Report(Anno1800IslandTool.Core.Localization.TextCatalog.T("Préparation des ressources de la carte du monde…"));
            // Share the exact cache used by CustomSessionWindow. The signature and
            // completion markers avoid extracting unchanged archives at every start.
            var worldRoot = await CustomSessionExport.PrepareAsync(process, folder,
                Path.Combine(RdaGameResources.WorkspaceFolder, "session-worldmap"), progress, token);
            await CustomSessionExport.PreparePreviewAsync(process, folder, worldRoot, progress, token);
            progress?.Report(Anno1800IslandTool.Core.Localization.TextCatalog.T("Ressources de la carte du monde prêtes."));
            var files = await Task.Run(() => EditorResourcePreloader.SceneryFiles(root), token);
            token.ThrowIfCancellationRequested();
            RdaGameResources.SaveGameFolder(folder);
            RdaGameResources.RestoreActiveDataRoot(root);
            preparedSession = (cache, folder, root);
            signature = RdaGameResources.Signature(GameIslandCatalog.Archives(folder));
            sceneryFiles = files;
        }
        catch { RdaGameResources.RestoreActiveDataRoot(previousRoot); throw; }
    }
    internal static Task<(RdaGameResources Cache, string Folder, string Root)> PrepareAsync(Window owner,IProgress<string>? progress,CancellationToken token,bool choose=false)
        => PrepareCoreAsync(owner,progress,token,choose,null);
    internal static Task<(RdaGameResources Cache, string Folder, string Root)> PrepareNormalsAsync(Window owner,IProgress<string>? progress,CancellationToken token,IEnumerable<string> materials,bool choose=false)
        => PrepareCoreAsync(owner,progress,token,choose,materials);
    private static async Task<(RdaGameResources Cache, string Folder, string Root)> PrepareCoreAsync(Window owner,IProgress<string>? progress,CancellationToken token,bool choose,IEnumerable<string>? materials)
    {
        token.ThrowIfCancellationRequested();
        if (choose && new GameSetupWindow(true) { Owner = owner }.ShowDialog() != true) throw new OperationCanceledException();
        var folder = RdaGameResources.SavedGameFolder();
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            throw new InvalidOperationException(UserProfile.L("Configurez le dossier du jeu dans la barre latérale.", "Configure the game folder in the sidebar.", "Wählen Sie den Spielordner in der Seitenleiste."));
        folder = RdaGameResources.NormalizeGameFolder(folder);
        var currentSignature = RdaGameResources.Signature(GameIslandCatalog.Archives(folder));
        if (preparedSession is not { } ready || !string.Equals(ready.Folder, folder, StringComparison.OrdinalIgnoreCase) || signature != currentSignature || !Directory.Exists(ready.Root))
            await PreloadAsync(folder, progress, token);
        var result = preparedSession!.Value;
        if (materials is not null) await result.Cache.PrepareNormalsAsync(folder, RdaGameResources.CacheFolder, materials, progress, token);
        return result;
    }
}

