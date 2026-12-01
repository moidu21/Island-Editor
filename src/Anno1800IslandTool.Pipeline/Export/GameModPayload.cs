using Anno1800IslandTool.Core.Localization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
namespace Anno1800IslandTool.Pipeline.Export;
public static class GameModPayload
{
 // Strip only our private metadata, preserving all fields owned by the mod author.
 public static string RuntimeModInfo(string json)
 {
  var doc=JsonNode.Parse(json)!.AsObject();
  if(!doc.Remove("IslandEditor"))return json;
  return doc.ToJsonString(new JsonSerializerOptions{WriteIndented=true});
 }
 public static void CleanRuntimeModInfo(string root)
 {
  var path=Path.Combine(root,"modinfo.json");
  if(File.Exists(path)){var original=File.ReadAllText(path);var clean=RuntimeModInfo(original);if(clean!=original)File.WriteAllText(path,clean);}
 }
 public static bool IsRuntimePath(string path){path=path.Replace('\\','/');return path.Equals("modinfo.json",StringComparison.OrdinalIgnoreCase)||path.StartsWith("data/",StringComparison.OrdinalIgnoreCase)&&!path.Split('/').Any(p=>p.Equals("_anno1800islandtool",StringComparison.OrdinalIgnoreCase))&&!new[]{".glb",".gltf",".obj",".tmd",".a7me",".a7te"}.Contains(Path.GetExtension(path).ToLowerInvariant());}
 static JsonObject Read(string root)=>JsonNode.Parse(File.ReadAllText(Path.Combine(root,"modinfo.json")))!.AsObject();
 static JsonObject Editor(JsonObject doc){if(doc["IslandEditor"] is not JsonObject)doc["IslandEditor"]=new JsonObject();return doc["IslandEditor"]!.AsObject();}
 static void Save(string root,JsonObject doc)=>File.WriteAllText(Path.Combine(root,"modinfo.json"),doc.ToJsonString(new JsonSerializerOptions{WriteIndented=true}));
 public static void Remember(string root,CustomSessionSettings? session=null,string? adaptedRegion=null){var doc=Read(root);var editor=Editor(doc);if(session is not null){var list=editor["Sessions"] as JsonObject??new JsonObject();editor["Sessions"]=null;list[session.Guid.ToString()]=JsonSerializer.SerializeToNode(session);editor["Sessions"]=list;}if(adaptedRegion is not null){var regions=editor["AdaptedRegions"] as JsonObject??new JsonObject();editor["AdaptedRegions"]=null;regions[adaptedRegion]=true;editor["AdaptedRegions"]=regions;}Save(root,doc);}
 public static CustomSessionSettings[] Sessions(string json){var doc=JsonNode.Parse(json);return (doc?["IslandEditor"]?["Sessions"] as JsonObject)?.Select(p=>p.Value!.Deserialize<CustomSessionSettings>()!).ToArray()??[];}
 public static bool WasAdapted(string? root,string region){if(root is null||!File.Exists(Path.Combine(root,"modinfo.json")))return false;if(Read(root)["IslandEditor"]?["AdaptedRegions"]?[region]?.GetValue<bool>()==true)return true;
 // Compatibility with mods made before metadata was moved to modinfo.
 var assets=Path.Combine(root,RandomIslandIntegration.AssetsPath);if(!File.Exists(assets))return false;
 return System.Xml.Linq.XDocument.Load(assets).Descendants("RandomIsland").Any(i=>i.Element("IslandRegion")?.Value==region&&(i.Element("AllowedIslandTemplateLabel")?.Value is RandomMapLayout.ExtendedLabel or "islandtool_small" or "islandtool_medium" or "islandtool_large"))&&Directory.EnumerateFiles(root,"*.a7tinfo",SearchOption.AllDirectories).Any(p=>LegacyIslandPoolMaps.IsVanillaMapOfRegion(Path.GetRelativePath(root,p).Replace('\\','/'),region));}
 public static void MergeMetadata(string oldRoot,string newRoot,string result){if(!File.Exists(Path.Combine(newRoot,"modinfo.json")))return;var text=File.ReadAllText(Path.Combine(newRoot,"modinfo.json"));if(!text.Contains("\"IslandEditor\""))return;var incoming=JsonNode.Parse(text)?["IslandEditor"] as JsonObject;if(incoming is null)return;var doc=Read(oldRoot);var editor=Editor(doc);foreach(var field in incoming){var target=editor[field.Key] as JsonObject??new JsonObject();editor[field.Key]=null;foreach(var entry in field.Value!.AsObject())target[entry.Key]=entry.Value?.DeepClone();editor[field.Key]=target;}Save(result,doc);}
 public static void CleanLegacyEditorFiles(string root){
 // Only known editor artifacts, never unrelated files belonging to an existing mod.
 foreach(var file in Directory.GetFiles(root,"*.json",SearchOption.AllDirectories).Where(p=>p.Replace('\\','/').Contains("/_anno1800islandtool/sessions/"))){var session=JsonSerializer.Deserialize<CustomSessionSettings>(File.ReadAllText(file));if(session is not null && !Sessions(File.ReadAllText(Path.Combine(root,"modinfo.json"))).Any(s=>s.Guid==session.Guid))Remember(root,session);}
 var helpers=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"addtoasset.xml","formaptemplate.xml","formaptemplate_filedb.xml","integration.txt","cartes-adaptees.txt","sessions-detectees.txt"};
 foreach(var file in Directory.GetFiles(root,"*",SearchOption.AllDirectories)){var rel=Path.GetRelativePath(root,file).Replace('\\','/');if(rel.Split('/').Contains("_anno1800islandtool")||helpers.Contains(Path.GetFileName(file))||Path.GetFileName(file).StartsWith("voyages-region-")||new[]{".glb",".gltf",".obj",".tmd",".a7me",".a7te"}.Contains(Path.GetExtension(file).ToLowerInvariant()))File.Delete(file);}
 foreach(var dir in Directory.GetDirectories(root,"*",SearchOption.AllDirectories).OrderByDescending(p=>p.Length))if(!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir);
 }
 public static void CleanGenerated(string root){var full=Path.GetFullPath(root)+Path.DirectorySeparatorChar;foreach(var file in Directory.GetFiles(root,"*",SearchOption.AllDirectories)){if(!Path.GetFullPath(file).StartsWith(full,StringComparison.OrdinalIgnoreCase))throw new IOException(TextCatalog.T("Chemin hors export."));if(!IsRuntimePath(Path.GetRelativePath(root,file)))File.Delete(file);}foreach(var dir in Directory.GetDirectories(root,"*",SearchOption.AllDirectories).OrderByDescending(p=>p.Length))if(!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir);}
}

