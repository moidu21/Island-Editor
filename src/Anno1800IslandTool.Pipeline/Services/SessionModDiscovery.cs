using System.Xml.Linq;
using System.Xml.XPath;
namespace Anno1800IslandTool.Pipeline.Services;

// Read-only discovery. Never rewrite an installed mod or execute its scripts.
public static class SessionModDiscovery
{
 public static string[] Roots(string game)=>new[]{Path.Combine(game,"mods"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Anno 1800","mods"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments),"..","mod.io","4169","mods")}.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
 public static void Apply(SessionWorldMap world,IEnumerable<string> roots)
 {
  var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  foreach(string root in roots.Where(Directory.Exists))
  foreach(string file in Directory.EnumerateFiles(root,"assets.xml",SearchOption.AllDirectories).OrderBy(p=>p,StringComparer.OrdinalIgnoreCase))
  {
   if(!file.Replace('\\','/').EndsWith("/data/config/export/main/asset/assets.xml",StringComparison.OrdinalIgnoreCase)||Path.GetRelativePath(root,file).Split(Path.DirectorySeparatorChar).Any(p=>p.StartsWith("-"))||!seen.Add(Path.GetFullPath(file)))continue;
   string mod=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!,"../../../../.."));
   try
   {
    var doc=XDocument.Load(file);var found=new List<int>();
    foreach(var a in Documents(file,mod,new HashSet<string>(StringComparer.OrdinalIgnoreCase)).SelectMany(d=>d.Descendants("Asset")))
    {
     if(a.Ancestors("ModOp").Any(o=>o.Attribute("Condition") is not null||o.Attribute("ModID") is not null)){world.Diagnostics.Add(Anno1800IslandTool.Core.Localization.TextCatalog.T("Définition conditionnelle à vérifier : ")+file);continue;}
     if(!int.TryParse(a.Element("Values")?.Element("Standard")?.Element("GUID")?.Value,out int id))continue;
     // Resolve explicit inheritance from assets already loaded; report unresolved dependencies.
     XElement resolved=new(a);
     if(int.TryParse(a.Element("BaseAssetGUID")?.Value,out int parent))
     {if(world.Assets.TryGetValue(parent,out var source)){resolved=new(source);Merge(resolved,a);}else{world.Diagnostics.Add(Anno1800IslandTool.Core.Localization.TextCatalog.F($"Héritage non résolu {parent} : {file}"));continue;}}
     world.AssetIds.Add(id);
     if(resolved.Element("Values")?.Element("Session") is null)continue;
     world.Assets[id]=resolved;found.Add(id);world.ModOrigins[id]=mod;
    }
    if(found.Count==0)continue;
    string patch=Path.Combine(mod,CustomSessionExport.WorldPatch.Replace('/',Path.DirectorySeparatorChar));
    if(File.Exists(patch))ApplyPatch(world.Native,XDocument.Load(patch),world.Diagnostics,patch);
    else world.Diagnostics.Add(Anno1800IslandTool.Core.Localization.TextCatalog.F($"Position worldmap absente : {mod}"));
    world.Diagnostics.Add($"{Path.GetFileName(mod)} : {string.Join(", ",found)}");
   }
   catch(Exception ex) when(ex is System.Xml.XmlException or IOException or UnauthorizedAccessException or XPathException){world.Diagnostics.Add(Anno1800IslandTool.Core.Localization.TextCatalog.F($"Lecture incomplète {file} : {ex.Message}"));}
  }
  world.Rebuild();
  foreach(int id in world.ModOrigins.Keys.Where(id=>!world.Ports.ContainsKey(id)))world.Diagnostics.Add(Anno1800IslandTool.Core.Localization.TextCatalog.F($"Session {id} sans position exploitable : aucun trajet inventé."));
 }
 static IEnumerable<XDocument> Documents(string file,string mod,HashSet<string> visited)
 {
  file=Path.GetFullPath(file);if(!visited.Add(file))yield break;var doc=XDocument.Load(file);yield return doc;
  foreach(var include in doc.Descendants("Include"))
  {string? name=(string?)include.Attribute("File");if(string.IsNullOrWhiteSpace(name))continue;
   string child=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!,name.Replace('/',Path.DirectorySeparatorChar)));
   if(!child.StartsWith(mod+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Include hors du mod : ")+name);
   foreach(var nested in Documents(child,mod,visited))yield return nested;
  }
 }
 static void Merge(XElement target,XElement patch)
 {foreach(var child in patch.Elements()){var existing=target.Element(child.Name);if(existing is null)target.Add(new XElement(child));else if(child.HasElements)Merge(existing,child);else existing.Value=child.Value;}}
 static void ApplyPatch(XElement world,XDocument patch,List<string> warnings,string file)
 {
  foreach(var op in patch.Root!.Elements("ModOp"))
  {
   string path=(string?)op.Attribute("Path")??"",type=(string?)op.Attribute("Type")??"";
   if(!path.StartsWith("/DummyRoot")&&!path.StartsWith("/SplineData"))continue;
   if(op.Attribute("Condition") is not null){warnings.Add(Anno1800IslandTool.Core.Localization.TextCatalog.T("Patch conditionnel non appliqué : ")+file);continue;}
   var targets=world.XPathSelectElements("."+path).ToArray();
   if(targets.Length==0){warnings.Add(Anno1800IslandTool.Core.Localization.TextCatalog.T("Cible de patch introuvable : ")+path+" dans "+file);continue;}
   foreach(var target in targets)
    if(type=="add")target.Add(op.Elements().Select(e=>new XElement(e)));
    else if(type=="replace")target.ReplaceWith(op.Elements().Select(e=>new XElement(e)));
    else if(type=="remove")target.Remove();
    else if(type=="merge")Merge(target,op);
    else warnings.Add(Anno1800IslandTool.Core.Localization.TextCatalog.T("Opération worldmap non prise en charge : ")+type+" dans "+file);
  }
 }
}
