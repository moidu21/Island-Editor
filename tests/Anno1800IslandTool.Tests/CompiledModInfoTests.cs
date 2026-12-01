using System.Text.Json;
using Anno1800IslandTool.Pipeline.Export;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class CompiledModInfoTests
{
    [Fact] public void MatchesApprovedModelForEveryLanguage()
    {
        using var json = JsonDocument.Parse(CompiledModInfo.Create("moidu21"));
        var root = json.RootElement;
        Assert.Equal("1.0.0", root.GetProperty("Version").GetString());
        Assert.Equal("[Islands] moidu21", root.GetProperty("ModID").GetString());
        string[] languages = ["Chinese", "English", "French", "German", "Italian", "Japanese", "Korean", "Polish", "Russian", "Spanish", "Taiwanese"];
        Assert.Equal(languages, root.GetProperty("ModName").EnumerateObject().Select(p => p.Name));
        foreach (var language in languages)
        {
            Assert.Equal("Islands", root.GetProperty("Category").GetProperty(language).GetString());
            Assert.Equal("Islands made by moidu21", root.GetProperty("ModName").GetProperty(language).GetString());
        }
    }
    [Fact] public void ExplicitAuthorTakesPriorityOverSourcePath() => Assert.Equal("moidu21", CompiledModInfo.ResolveAuthor("moidu21", "data/sessions/islands/pool/old/island"));
    [Fact] public void CanRecoverAuthorFromNamespacedIslandPath() => Assert.Equal("moidu21", CompiledModInfo.ResolveAuthor(null, "data/sessions/islands/moidu21/MonIle"));
    [Fact] public void DoesNotTreatVanillaPoolAsAuthor() => Assert.Throws<InvalidDataException>(() => CompiledModInfo.ResolveAuthor(null, "data/sessions/islands/pool/moderate/island"));
    [Fact] public void CompiledZipWrapsOnlyGameFilesInExactModId()
    {
        var work = Path.Combine(Path.GetTempPath(), "mod-zip-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var source = Path.Combine(work, "compiled");
            Directory.CreateDirectory(Path.Combine(source, "data/config/export/main/asset"));
            File.WriteAllText(Path.Combine(source, "data/config/export/main/asset/assets.xml"), "<ModOps />");
            File.WriteAllText(Path.Combine(source, "modinfo.json"), CompiledModInfo.Create("moidu21"));
            File.WriteAllText(Path.Combine(source, "integration.txt"), "helper");
            var zip = Path.Combine(work, "island.zip");
            CompiledModInfo.WriteArchive(source, zip, "moidu21", CancellationToken.None);
            using var archive = System.IO.Compression.ZipFile.OpenRead(zip);
            Assert.Equal(2, archive.Entries.Count);
            Assert.NotNull(archive.GetEntry("[Islands] moidu21/data/config/export/main/asset/assets.xml"));
            Assert.NotNull(archive.GetEntry("[Islands] moidu21/modinfo.json"));
            Assert.Null(archive.GetEntry("integration.txt"));
            Assert.Null(archive.GetEntry("modinfo.json"));
        }
        finally { if (Directory.Exists(work)) Directory.Delete(work, true); }
    }
}
