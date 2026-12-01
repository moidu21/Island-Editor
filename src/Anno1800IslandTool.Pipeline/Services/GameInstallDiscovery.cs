using System.Text.RegularExpressions;
using Microsoft.Win32;
namespace Anno1800IslandTool.Pipeline.Services;
public static class GameInstallDiscovery
{
 public static string? Find(string? saved=null,CancellationToken token=default)
 {
  if(!string.IsNullOrWhiteSpace(saved)){try{return RdaGameResources.NormalizeGameFolder(saved);}catch(Exception ex) when(IsUnavailable(ex)){}}
  var steam=new List<string>();var games=new List<string>();var launchers=new List<string>();
  if(OperatingSystem.IsWindows())foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
  {
   token.ThrowIfCancellationRequested();
   try{using var root=RegistryKey.OpenBaseKey(hive,view);
    using(var key=root.OpenSubKey(@"Software\Valve\Steam")){Add(steam,key?.GetValue("SteamPath"));Add(steam,key?.GetValue("InstallPath"));}
    using(var key=root.OpenSubKey(@"Software\Ubisoft\Launcher"))Add(launchers,key?.GetValue("InstallDir"));
    using(var installs=root.OpenSubKey(@"Software\Ubisoft\Launcher\Installs"))if(installs is not null)foreach(var id in installs.GetSubKeyNames()){using var key=installs.OpenSubKey(id);Add(games,key?.GetValue("InstallDir"));}
    using(var uninstall=root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall"))if(uninstall is not null)foreach(var id in uninstall.GetSubKeyNames()){token.ThrowIfCancellationRequested();using var key=uninstall.OpenSubKey(id);if(IsAnno(key?.GetValue("DisplayName") as string))Add(games,key?.GetValue("InstallLocation"));}
   }catch(Exception ex) when(IsUnavailable(ex)){}
  }
  foreach(var pf in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)}.Where(p=>p.Length>0)){steam.Add(Path.Combine(pf,"Steam"));launchers.Add(Path.Combine(pf,"Ubisoft","Ubisoft Game Launcher"));}
  // Bounded fallbacks for moved libraries when a launcher registry entry is absent.
  foreach(var drive in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed)){token.ThrowIfCancellationRequested();steam.Add(Path.Combine(drive.Name,"SteamLibrary"));steam.Add(Path.Combine(drive.Name,"Steam"));games.Add(Path.Combine(drive.Name,"Ubisoft","Ubisoft Game Launcher","games","Anno 1800"));games.Add(Path.Combine(drive.Name,"Ubisoft Games","Anno 1800"));}
  foreach(var launcher in launchers)games.Add(Path.Combine(launcher,"games","Anno 1800"));
  return FindIn(games,steam,token);
 }
 public static string? FindIn(IEnumerable<string> candidates,IEnumerable<string> steamRoots,CancellationToken token=default)
 {
  foreach(var path in candidates.Concat(SteamCandidates(steamRoots,token)).Distinct(StringComparer.OrdinalIgnoreCase)){token.ThrowIfCancellationRequested();try{var folder=RdaGameResources.NormalizeGameFolder(path);if(new[]{"Anno1800.exe","Bin/Win64/Anno1800.exe","Bin/Win64/Anno 1800.exe"}.Any(p=>File.Exists(Path.Combine(folder,p))))return folder;}catch(Exception ex) when(IsUnavailable(ex)){}}
  return null;
 }
 public static IEnumerable<string> SteamCandidates(IEnumerable<string> roots,CancellationToken token=default)
 {
  var libraries=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  foreach(var root in roots.Distinct(StringComparer.OrdinalIgnoreCase)){token.ThrowIfCancellationRequested();libraries.Add(root);foreach(var vdf in new[]{Path.Combine(root,"steamapps","libraryfolders.vdf"),Path.Combine(root,"config","libraryfolders.vdf")}){var text=Read(vdf);foreach(Match m in Regex.Matches(text,"\\\"(?:path|[0-9]+)\\\"\\s+\\\"([^\\\"]+)\\\"",RegexOptions.IgnoreCase)){var p=Unescape(m.Groups[1].Value);if(Path.IsPathFullyQualified(p))libraries.Add(p);}}}
  foreach(var library in libraries){token.ThrowIfCancellationRequested();var apps=Path.Combine(library,"steamapps");yield return Path.Combine(apps,"common","Anno 1800");string[] manifests;try{manifests=Directory.GetFiles(apps,"appmanifest_*.acf");}catch(Exception ex) when(IsUnavailable(ex)){continue;}
   foreach(var file in manifests){token.ThrowIfCancellationRequested();var text=Read(file);string Value(string key)=>Unescape(Regex.Match(text,"\\\""+key+"\\\"\\s+\\\"([^\\\"]+)\\\"",RegexOptions.IgnoreCase).Groups[1].Value);if(!IsAnno(Value("name")))continue;var directory=Value("installdir");if(directory.Length>0&&!Path.IsPathRooted(directory)&&!directory.Split('/','\\').Contains(".."))yield return Path.Combine(apps,"common",directory);}
  }
 }
 static string Unescape(string s)=>s.Replace("\\\\","\\").Replace("\\\"","\"");
 static bool IsAnno(string? s)=>s is not null&&Regex.IsMatch(s,@"^Anno\s*1800(?:\b|$)",RegexOptions.IgnoreCase);
 static void Add(List<string> list,object? value){if(value is string s&&!string.IsNullOrWhiteSpace(s))list.Add(Environment.ExpandEnvironmentVariables(s.Trim().Trim('"')));}
 static bool IsUnavailable(Exception ex)=>ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException;
 static string Read(string path){try{return File.ReadAllText(path);}catch(Exception ex) when(IsUnavailable(ex)){return "";}}
}
