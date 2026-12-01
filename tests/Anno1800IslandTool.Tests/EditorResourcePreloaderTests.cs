using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public sealed class EditorResourcePreloaderTests : IDisposable
{
    private readonly string temporary = Path.Combine(Path.GetTempPath(), "IslandResourceTests-" + Guid.NewGuid());
    private string Write(string path, string content)
    {
        var full = Path.Combine(temporary,path); Directory.CreateDirectory(Path.GetDirectoryName(full)!); File.WriteAllText(full,content); return full;
    }
    [Fact] public void InstallationAndMaindataResolveToSameFolder()
    {
        Write("game/maindata/data0.rda", "test");
        var root=Path.Combine(temporary,"game");
        Assert.Equal(root,RdaGameResources.NormalizeGameFolder(root));
        Assert.Equal(root,RdaGameResources.NormalizeGameFolder(Path.Combine(root,"maindata")));
        Assert.ThrowsAny<IOException>(()=>RdaGameResources.NormalizeGameFolder(temporary));
    }
    [Fact] public void IncludesDlcSceneryTerrainAndResourceSlots()
    {
        Write("data/dlc03/graphics/props/ice/test.prp","<Config/>");
        Write("data/graphics/landscape/terrain/grass.xml","<Config/>");
        Write("data/config/export/main/asset/assets.xml", "<Assets><Asset><Values><Standard><GUID>100417</GUID></Standard><Object><Variations><Item><Filename>data/graphics/clay.cfg</Filename></Item></Variations></Object></Values></Asset></Assets>");
        var refs=EditorResourcePreloader.References(Path.Combine(temporary,"data"),CancellationToken.None);
        Assert.Contains("data/dlc03/graphics/props/ice/test.prp",refs);
        Assert.Contains("data/graphics/landscape/terrain/grass.xml",refs);
        Assert.Contains("data/graphics/clay.cfg",refs);
        Assert.DoesNotContain("data/config/export/main/asset/assets.xml",refs);
        Assert.Single(EditorResourcePreloader.SceneryFiles(Path.Combine(temporary,"data")));
    }
    [Fact] public async Task CompletedCacheDoesNotLaunchExtractorAgain()
    {
        Write("game/maindata/data0.rda", "fake archive: must never be opened");
        var game=Path.Combine(temporary,"game"); var cache=Path.Combine(temporary,"cache");
        var signature=RdaGameResources.Signature(GameIslandCatalog.Archives(game));
        var target=Path.Combine("cache",signature);
        Write(Path.Combine(target,"metadata.complete"),RdaGameResources.MetadataVersion);
        Write(Path.Combine(target,"editor-preload.complete"),EditorResourcePreloader.Version+":"+RdaGameResources.MetadataVersion);
        Directory.CreateDirectory(Path.Combine(temporary,target,"data/config/engine/material_sets"));
        var resources=new RdaGameResources(new IslandToolProcess(new IslandTools("missing-extractor.exe","missing.exe","missing")));
        var root=await EditorResourcePreloader.PrepareAsync(resources,game,null,CancellationToken.None,cache);
        Assert.Equal(root,await EditorResourcePreloader.PrepareAsync(resources,game,null,CancellationToken.None,cache));
        using var cancel=new CancellationTokenSource(); cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>EditorResourcePreloader.PrepareAsync(resources,game,null,cancel.Token,cache));
        Write("game/maindata/data1.rda", "updated game");
        Assert.NotEqual(signature,RdaGameResources.Signature(GameIslandCatalog.Archives(game)));
        await Assert.ThrowsAnyAsync<Exception>(()=>EditorResourcePreloader.PrepareAsync(resources,game,null,CancellationToken.None,cache));
        var updated=Path.Combine(cache,RdaGameResources.Signature(GameIslandCatalog.Archives(game)));
        Assert.False(File.Exists(Path.Combine(updated,"editor-preload.complete")));
    }
    [Fact] public void AssetCatalogIsReusedBySubsequentTools()
    {
        var asset=Write("data/config/export/main/asset/assets.xml", "<Assets><Asset><Values><Standard><GUID>100417</GUID></Standard><Object><Variations><Item><Filename>data/graphics/clay.cfg</Filename></Item></Variations></Object></Values></Asset></Assets>");
        var root=Path.Combine(temporary,"data");
        Assert.Equal("data/graphics/clay.cfg",PreviewSceneReader.AssetModels(root,new(){"100417"},CancellationToken.None)["100417"]);
        File.WriteAllText(asset,"invalid XML; a cache hit must not read this again");
        Assert.Equal("data/graphics/clay.cfg",PreviewSceneReader.AssetModels(root,new(){"100417"},CancellationToken.None)["100417"]);
    }
    [Fact]
    public void ReopenedModelIndexCanResolveGuidsWhileTheSourceFileIsLocked()
    {
        const string relative = "data/config/export/main/asset/assets.xml";
        Write("first/metadata.complete", RdaGameResources.MetadataVersion);
        Write("first/" + relative, "<Assets><Asset><Values><Standard><GUID>5</GUID></Standard><Object><Variations><Item><Filename>data/clay.cfg</Filename></Item></Variations></Object></Values></Asset></Assets>");
        var first = Path.Combine(temporary, "first");
        var reopened = Path.Combine(temporary, "reopened");
        Assert.Equal("data/clay.cfg", PreviewSceneReader.AssetModels(Path.Combine(first, "data"), new(){"5"}, default)["5"]);
        Directory.Move(first, reopened);
        using var locked = File.Open(Path.Combine(reopened, relative), FileMode.Open, FileAccess.Read, FileShare.None);
        Assert.Equal("data/clay.cfg", PreviewSceneReader.AssetModels(Path.Combine(reopened, "data"), new(){"5"}, default)["5"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DiskModelIndexRecoversAfterSourceChangeOrDamagedCache(bool damage)
    {
        const string relative = "data/config/export/main/asset/assets.xml";
        const string xml = "<Assets><Asset><Values><Object><Variations><Item><Filename>data/clay.cfg</Filename></Item></Variations></Object><Standard><GUID>5</GUID></Standard></Values></Asset><Asset><Values><Standard><GUID>9</GUID></Standard><RandomMapObject><Swap><NewAsset>5</NewAsset></Swap></RandomMapObject></Values></Asset></Assets>";
        Write("prepared/metadata.complete", RdaGameResources.MetadataVersion);
        Write("prepared/" + relative, xml);
        var directory = Path.Combine(temporary, "prepared");
        Assert.Equal("data/clay.cfg", PreviewSceneReader.AssetModels(Path.Combine(directory,"data"), new(){"9"}, default)["9"]);
        var reopened = Path.Combine(temporary, "reopened");
        Directory.Move(directory, reopened);
        var index = Path.Combine(reopened, "preview-models-v1.json");
        Assert.True(File.Exists(index));
        if (damage) File.WriteAllText(index, "{");
        else File.WriteAllText(Path.Combine(reopened, relative), xml.Replace("clay.cfg","iron_mine.cfg"));
        string expected = damage ? "data/clay.cfg" : "data/iron_mine.cfg";
        var models = PreviewSceneReader.AssetModels(Path.Combine(reopened,"data"), new(){"5","9"}, default);
        Assert.Equal(expected, models["5"]);
        Assert.Equal(expected, models["9"]);
        Assert.Contains(expected, File.ReadAllText(index));
    }

    [Fact] public async Task PreloadedIslandPathsAreReusedWithoutAnExtractorAndInvalidatedAfterGameUpdate()
    {
        Write("game/maindata/data0.rda", "fake archive: must never be opened");
        var game=Path.Combine(temporary,"game"); var cache=Path.Combine(temporary,"island-catalog");
        var signature=RdaGameResources.Signature(GameIslandCatalog.Archives(game));
        Write(Path.Combine("island-catalog",signature,"complete"),signature);
        const string island="data/sessions/islands/pool/moderate/test.a7minfo";
        Write(Path.Combine("island-catalog",signature,island),"metadata");
        var catalog=new GameIslandCatalog(new IslandToolProcess(new IslandTools("missing-extractor.exe","missing.exe","missing")));
        var choices=await catalog.ScanAsync(game,cache,null,CancellationToken.None);
        Assert.Equal(island,Assert.Single(choices).InternalPath);
        Assert.Equal(choices,await catalog.ScanAsync(Path.Combine(game,"maindata"),cache,null,CancellationToken.None));
        using var cancel=new CancellationTokenSource();cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>catalog.ScanAsync(game,cache,null,cancel.Token));
        Write("game/maindata/data1.rda","new archive");
        await Assert.ThrowsAnyAsync<Exception>(()=>catalog.ScanAsync(game,cache,null,CancellationToken.None));
        Assert.False(File.Exists(Path.Combine(cache,RdaGameResources.Signature(GameIslandCatalog.Archives(game)),"complete")));
    }
    public void Dispose() { if(Directory.Exists(temporary)) Directory.Delete(temporary,true); }
}
