using Anno1800IslandTool.Core.Localization;
using System.IO.Compression;
using System.Xml.Linq;
using System.Text.Json;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Export;
namespace Anno1800IslandTool.Pipeline.Services;
public static class IslandZipArchive
{
 public static bool IsMod(string path)
 {
  using var zip=ZipFile.OpenRead(path);
  return zip.Entries.Any(e=>e.FullName.Replace('\\','/').EndsWith("modinfo.json",StringComparison.OrdinalIgnoreCase)||e.FullName.Replace('\\','/').EndsWith(RandomIslandIntegration.AssetsPath,StringComparison.OrdinalIgnoreCase));
 }
 public static RandomIslandSettings? ReadModContext(string path,string selectedInfo)
 {
  using var zip=ZipFile.OpenRead(path);
  string N(string s)=>s.Replace('\\','/');
  var selected=N(selectedInfo);
  var roots=zip.Entries.Where(e=>N(e.FullName).Equals("modinfo.json",StringComparison.OrdinalIgnoreCase)||N(e.FullName).EndsWith("/modinfo.json",StringComparison.OrdinalIgnoreCase)).Select(e=>N(e.FullName)[..^12]).ToArray();
  if(roots.Length==0)roots=zip.Entries.Where(e=>N(e.FullName).EndsWith(RandomIslandIntegration.AssetsPath,StringComparison.OrdinalIgnoreCase)).Select(e=>N(e.FullName)[..^RandomIslandIntegration.AssetsPath.Length]).ToArray();
  if(roots.Length==0)return null;
  if(roots.Length!=1)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Ce ZIP contient plusieurs mods. Ouvrez le ZIP d’un seul mod."));
  string root=roots[0];
  if(!selected.StartsWith(root,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(TextCatalog.T("Island outside mod root."));
  string islandPath=Path.ChangeExtension(selected[root.Length..],"a7m");
  if(!islandPath.StartsWith("data/",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(TextCatalog.T("Island outside data directory."));
  _=GameIslandCatalog.SafePath(Path.GetTempPath(),islandPath);
  var settings=new RandomIslandSettings{Configured=true,SourceModArchive=Path.GetFullPath(path),SourceIslandPath=islandPath};
  var entry=zip.Entries.SingleOrDefault(e=>N(e.FullName).Equals(root+RandomIslandIntegration.AssetsPath,StringComparison.OrdinalIgnoreCase));
  if(entry is null)return settings;
  using var stream=entry.Open();var assets=XDocument.Load(stream);
  var asset=assets.Descendants("Asset").SingleOrDefault(a=>N(a.Element("Values")?.Element("RandomIsland")?.Element("FilePath")?.Value??"").Equals(islandPath,StringComparison.OrdinalIgnoreCase));
  if(asset is not null){
   var values=asset.Element("Values")!;
   if(!int.TryParse(values.Element("Standard")?.Element("GUID")?.Value,out int guid)||guid<=0)throw new InvalidDataException(TextCatalog.T("Invalid island GUID."));
   settings.Guid=guid;settings.Enabled=true;settings.Region=values.Element("RandomIsland")?.Element("IslandRegion")?.Value??"";
   settings.SourceIslandAsset=asset.ToString(SaveOptions.DisableFormatting);
  }
  settings.SourceModRegions=assets.Descendants("Asset").Where(a=>a.Element("Values")?.Element("Session") is not null).Select(a=>a.Element("Values")!.Element("Text")?.Element("LocaText")?.Element("French")?.Element("Text")?.Value??a.Element("Values")!.Element("Standard")?.Element("Name")?.Value??a.Element("Values")!.Element("Standard")?.Element("GUID")?.Value??"Session").Distinct().ToList();
  return settings;
 }
 public static void AttachModContext(string interpretedZip,RandomIslandSettings settings)
 {
  using var zip=ZipFile.Open(interpretedZip,ZipArchiveMode.Update);
  // Compiled editor mods store their material set as text in .materialset behind a .lnk.
  // Resolve the exact reference; otherwise reopening a mod falls back to a missing vanilla set.
  var rd=zip.Entries.Single(e=>e.FullName.EndsWith("/rd3d.xml",StringComparison.OrdinalIgnoreCase));
  string? material;
  using(var input=rd.Open())material=XDocument.Load(input).Descendants("MaterialSetFileName").FirstOrDefault()?.Value.Replace('\\','/');
  if(!string.IsNullOrWhiteSpace(material)){
   using var source=ZipFile.OpenRead(settings.SourceModArchive!);
   var modInfo=source.Entries.SingleOrDefault(e=>e.FullName.Replace('\\','/').EndsWith("modinfo.json",StringComparison.OrdinalIgnoreCase));
   string prefix=modInfo is null?source.Entries.Single(e=>e.FullName.Replace('\\','/').EndsWith(RandomIslandIntegration.AssetsPath,StringComparison.OrdinalIgnoreCase)).FullName.Replace('\\','/')[..^RandomIslandIntegration.AssetsPath.Length]:modInfo.FullName.Replace('\\','/')[..^12];
   ZipArchiveEntry? Find(string name)=>source.Entries.SingleOrDefault(e=>e.FullName.Replace('\\','/').Equals(prefix+name,StringComparison.OrdinalIgnoreCase));
   var resource=Find(material);
   var link=Find(material.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)?material:material+".lnk");
   if(link is not null){using var reader=new StreamReader(link.Open());var target=reader.ReadToEnd().Trim().Replace('\\','/');_=GameIslandCatalog.SafePath(Path.GetTempPath(),target);resource=Find(target);}
   if(resource is not null){
    string target=material.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)?material[..^4]:material;
    _=GameIslandCatalog.SafePath(Path.GetTempPath(),target);
    zip.GetEntry(target)?.Delete();
    using var input=resource.Open();using var output=zip.CreateEntry(target).Open();input.CopyTo(output);
   }
  }

  zip.GetEntry(RandomIslandIntegration.SettingsPath)?.Delete();
  using var writer=new StreamWriter(zip.CreateEntry(RandomIslandIntegration.SettingsPath).Open());writer.Write(JsonSerializer.Serialize(settings));
 }
 public static bool IsInterpreted(string path)
 {
  using var zip=ZipFile.OpenRead(path);
  return zip.Entries.Any(e=>Path.GetFileName(e.FullName.Replace('\\','/')).Equals("rd3d.xml",StringComparison.OrdinalIgnoreCase));
 }
 public static GameIslandChoice[] CompiledChoices(string path)
 {
  using var zip=ZipFile.OpenRead(path);
  var names=zip.Entries.Select(e=>e.FullName.Replace('\\','/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
  return names.Where(n=>n.EndsWith(".a7minfo",StringComparison.OrdinalIgnoreCase)&&names.Contains(Path.ChangeExtension(n,"a7m")))
   .Order(StringComparer.OrdinalIgnoreCase).Select(n=>new GameIslandChoice(n)).ToArray();
 }
 public static void Extract(string path,string destination,CancellationToken token)
 {
  using var zip=ZipFile.OpenRead(path);
  // Validate all paths before writing any archive member.
  var entries=zip.Entries.Select(e=>(Entry:e,Target:GameIslandCatalog.SafePath(destination,e.FullName.Replace('\\','/')))).ToArray();
  foreach(var (entry,target) in entries)
  {
   token.ThrowIfCancellationRequested();
   if(entry.FullName.EndsWith("/")||entry.FullName.EndsWith("\\")){Directory.CreateDirectory(target);continue;}
   Directory.CreateDirectory(Path.GetDirectoryName(target)!);
   entry.ExtractToFile(target);
  }
 }
}
