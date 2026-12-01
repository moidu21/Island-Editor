using Anno1800IslandTool.Core;
using System.Text.Json;
using Xunit;
namespace Anno1800IslandTool.Tests;
public sealed class PortablePreferencesTests : IDisposable
{
    readonly string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    PortablePreferences Store() => new(Path.Combine(root,"program"),Path.Combine(root,"roaming"),Path.Combine(root,"local"));
    void Put(string path,string text) { var file=Path.Combine(root,path);Directory.CreateDirectory(Path.GetDirectoryName(file)!);File.WriteAllText(file,text); }
    [Fact] public void MigratesAllLegacyPreferencesOnce()
    {
        Put("roaming/Anno1800IslandTool/user-name.txt","Auteur");
        Put("roaming/Anno1800IslandTool/ui-language.txt","German");
        Put("roaming/Anno1800IslandTool/game-folder.txt","G:/Anno");
        Put("roaming/Anno1800IslandTool/recovery-enabled.txt","False");
        Put("local/Anno1800IslandTool/workspace.json","{\"TerrainWidth\":420}");
        var s=Store();Assert.Equal("Auteur",s.Get<string>("UserName"));
        Assert.Equal("German",s.Get<string>("Language"));Assert.Equal("G:/Anno",s.Get<string>("GameFolder"));
        Assert.False(s.Get("RecoveryEnabled",true));Assert.Equal(420,s.Get<JsonElement>("Display").GetProperty("TerrainWidth").GetInt32());
        s.Set("UserName","Nouvel auteur");Put("roaming/Anno1800IslandTool/user-name.txt","Ancien");
        Assert.Equal("Nouvel auteur",Store().Get<string>("UserName"));
        Assert.Equal("Ancien",File.ReadAllText(Path.Combine(root,"roaming/Anno1800IslandTool/user-name.txt")));
    }
    [Fact] public void UpdatesPreserveOtherFieldsAndSurviveRelaunch()
    {
        var s=Store();s.Set("UserName","Émilie");s.Set("Language","French");s.Set("GameFolder","H:/Jeux/Anno");s.Set("RecoveryEnabled",false);
        var next=Store();Assert.Equal("Émilie",next.Get<string>("UserName"));Assert.Equal("French",next.Get<string>("Language"));
        Assert.Equal("H:/Jeux/Anno",next.Get<string>("GameFolder"));Assert.False(next.Get("RecoveryEnabled",true));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(s.FilePath)!,"*.tmp"));
    }
    [Fact] public void CorruptPortableFileIsNotOverwrittenOrReplacedByLegacy()
    {
        Put("program/workspace/preferences.json","{broken");var s=Store();
        Assert.ThrowsAny<JsonException>(()=>s.Set("UserName","Other"));
        Assert.Equal("{broken",File.ReadAllText(s.FilePath));
    }
    [Fact] public void FreshInstallCreatesPortableDefaultsAndMigratesOldGamePath()
    {
        Put("program/workspace/game-folder.txt","D:/Anno");var s=Store();
        Assert.Equal("D:/Anno",s.Get<string>("GameFolder"));Assert.True(s.Get("RecoveryEnabled",false));
        Assert.Equal("",s.Get<string>("UserName"));Assert.True(File.Exists(s.FilePath));
    }
    public void Dispose(){if(Directory.Exists(root))Directory.Delete(root,true);}
}
