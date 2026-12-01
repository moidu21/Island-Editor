using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public sealed class GameInstallDiscoveryTests:IDisposable
{
 readonly string root=Path.Combine(Path.GetTempPath(),"anno-detection-"+Guid.NewGuid());
 string Game(string relative,bool executable=true){var p=Path.GetFullPath(Path.Combine(root,relative));Directory.CreateDirectory(Path.Combine(p,"maindata"));File.WriteAllText(Path.Combine(p,"maindata","data0.rda"),"fixture");if(executable){Directory.CreateDirectory(Path.Combine(p,"Bin","Win64"));File.WriteAllText(Path.Combine(p,"Bin","Win64","Anno1800.exe"),"fixture");}return p;}
 [Fact]public void UbisoftInstallCandidateRequiresGameAndArchives(){var bad=Game("other",false);var valid=Game("Ubisoft/games/Anno 1800");Assert.Equal(valid,GameInstallDiscovery.FindIn([bad,valid],[]));}
 [Fact]public void DetectsDefaultSteamLibrary(){var steam=Path.Combine(root,"Steam");var valid=Game("Steam/steamapps/common/Anno 1800");Assert.Equal(valid,GameInstallDiscovery.FindIn([], [steam]));}
 [Theory][InlineData(false)][InlineData(true)]public void DetectsSecondaryLibraryAndCustomInstallDirectory(bool legacy){var steam=Path.Combine(root,"Steam");var library=Path.Combine(root,"Secondary library");var valid=Game("Secondary library/steamapps/common/Custom Anno folder");Directory.CreateDirectory(Path.Combine(steam,"steamapps"));var escaped=library.Replace("\\","\\\\");File.WriteAllText(Path.Combine(steam,"steamapps","libraryfolders.vdf"),legacy?$"\"LibraryFolders\" {{ \"1\" \"{escaped}\" }}":$"\"libraryfolders\" {{ \"1\" {{ \"path\" \"{escaped}\" \"apps\" {{ \"123\" \"1000\" }} }} }}");File.WriteAllText(Path.Combine(library,"steamapps","appmanifest_123.acf"),"\"AppState\" { \"name\" \"Anno 1800\" \"installdir\" \"Custom Anno folder\" }");Assert.Equal(valid,GameInstallDiscovery.FindIn([], [steam]));}
 [Fact]public void MissingAndStaleInstallationsReturnNull(){Assert.Null(GameInstallDiscovery.FindIn([Path.Combine(root,"missing")],[Path.Combine(root,"missingSteam")]));}
 [Fact]public void CancellationIsObserved(){using var token=new CancellationTokenSource();token.Cancel();Assert.Throws<OperationCanceledException>(()=>GameInstallDiscovery.FindIn([root],[],token.Token));}
 [Fact]public void SavedValidChoiceTakesPriority(){var valid=Game("custom");Assert.Equal(valid,GameInstallDiscovery.Find(Path.Combine(valid,"maindata")));}
 [Fact]public void ManifestCannotEscapeLibrary(){var steam=Path.Combine(root,"Steam");Directory.CreateDirectory(Path.Combine(steam,"steamapps"));File.WriteAllText(Path.Combine(steam,"steamapps","appmanifest_123.acf"),"\"name\" \"Anno 1800\" \"installdir\" \"../../../escape\"");Assert.DoesNotContain(GameInstallDiscovery.SteamCandidates([steam]),p=>p.Contains("escape"));}
 public void Dispose(){if(Directory.Exists(root))Directory.Delete(root,true);}
}

