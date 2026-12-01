using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Export;
namespace Anno1800IslandTool.Pipeline.Services;

public static class CustomSessionExport
{
 public const string WorldPatch=SessionWorldMap.WorldFile+".xml";
 public static string Manifest(CustomSessionSettings s)=>$"_anno1800islandtool/sessions/{s.Guid}.json";
 public static async Task<string> PrepareAsync(IslandToolProcess process,string gameFolder,string cache,IProgress<string>? progress,CancellationToken token)
 {
  var archives=GameIslandCatalog.Archives(gameFolder);var target=Path.Combine(cache,RdaGameResources.Signature(archives));Directory.CreateDirectory(target);
  var marker=Path.Combine(target,"worldmap.complete");
  if(!File.Exists(marker))
  {
   await process.ExtractGameFilesAsync(archives,target,@"(?i)^(data/config/export/main/asset/assets\.xml|data/graphics/ui/3d_objects/world_map/.*\.(fc|cfg|rdm|dds))$",
       (current,total,_)=>progress?.Report(Anno1800IslandTool.Core.Localization.TextCatalog.F($"Carte du monde : lecture {current}/{total}")),token);
   token.ThrowIfCancellationRequested();File.WriteAllText(marker,"1");
  }
  return target;
 }
 public static async Task PreparePreviewAsync(IslandToolProcess process,string gameFolder,string root,IProgress<string>? progress,CancellationToken token)
 {
  string marker=Path.Combine(root,"preview-dependencies.complete");if(File.Exists(marker))return;
  var archives=GameIslandCatalog.Archives(gameFolder);var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  var resources=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  var pending=Directory.GetFiles(Path.Combine(root,"data","graphics","ui","3d_objects","world_map"),"*.cfg",SearchOption.AllDirectories).Select(p=>Path.GetRelativePath(root,p).Replace('\\','/')).ToArray();
  async Task Extract(string[] names)
  {
   var missing=names.Where(n=>!File.Exists(GameIslandCatalog.SafePath(root,n))).ToArray();
   await process.ExtractGameFilesAsync(archives,root,missing,
       (current,total,_)=>progress?.Report(Anno1800IslandTool.Core.Localization.TextCatalog.F($"Modèles du comptoir : {current}/{total}")),token);
  }
  for(int depth=0;pending.Length>0&&depth<12;depth++)
  {
   await Extract(pending);var next=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(var name in pending)
   {
    if(!visited.Add(name))continue;string file=GameIslandCatalog.SafePath(root,name);if(!File.Exists(file))continue;
    foreach(Match match in Regex.Matches(File.ReadAllText(file),@"(?i)data[/\\][^<>\r\n""']+\.(?:cfg|rdm|psd|png|dds|tga)"))
     foreach(var reference in RdaGameResources.ReferenceCandidates(match.Value.Replace('\\','/')))
      if(reference.EndsWith(".cfg",StringComparison.OrdinalIgnoreCase)){if(!visited.Contains(reference))next.Add(reference);}else if(reference.EndsWith(".rdm",StringComparison.OrdinalIgnoreCase)||reference.EndsWith(".dds",StringComparison.OrdinalIgnoreCase))resources.Add(reference);
   }
   pending=next.ToArray();
  }
  await Extract(resources.ToArray());token.ThrowIfCancellationRequested();File.WriteAllText(marker,"1");
 }
 public static int BaseSession(string region)=>region switch {"Moderate"=>180023,"Colony01"=>180025,"Africa"=>112132,"Arctic"=>180045,_=>throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Biome de région inconnu."))};
 public static XElement Assets(CustomSessionSettings s,string region,SessionWorldMap world,SessionWorldMap.Route[] routes)
 {
  int original=BaseSession(region);
  // A fresh asset: only explicitly selected presentation resources may come from vanilla.
  // Never inherit a session asset or copy arbitrary Values / Session properties.
  var presentation=world.Assets[original].Element("Values")!;
  var standard=new XElement("Standard",new XElement("GUID",s.Guid),new XElement("Name","IslandTool.Session."+s.Guid),new XElement("IconFilename",presentation.Element("Standard")!.Element("IconFilename")!.Value));
  var session=new XElement("Session",new XElement("Region",region switch {"Moderate"=>5000000,"Colony01"=>5000001,"Africa"=>114327,_=>160001}),
   new XElement("MapTemplate",s.Guid+1),new XElement("MapTemplateForMultiplayer",s.Guid+1),new XElement("SpawnStartShipAndKontor",0),new XElement("SecondPartiesMaySettleHere",0),
   new XElement("CameraLoopSequence1",11),new XElement("CameraLoopSequence2",10),new XElement("AllowAdvancedCameraSettings",1),
   new XElement("TransferData",routes.Select(r=>Transfer(r.Destination,r.Duration,RegionNavigation.Exit(s,r.Destination,r.Direction)))));
  foreach(string field in new[]{"WorldMapCardBackground","WorldMapAsset"})if(presentation.Element("Session")?.Element(field) is XElement visual)session.Add(new XElement(visual));
  var locked=new XElement("Locked",new XElement("DefaultLockedState",0));
  int dependency=region switch {"Africa"=>410071,"Arctic"=>410042,_=>0};if(dependency!=0)locked.Add(new XElement("DLCDependency",dependency));
  var values=new XElement("Values",standard,session,locked);
  var asset=new XElement("Asset",new XElement("Template",region switch {"Moderate"=>"SessionModerate","Arctic"=>"SessionArctic",_=>"SessionSouthAmerica"}),values);
  values.Element("Text")?.Remove();values.Add(new XElement("Text",new XElement("LocaText",new[]{"English","French","German","Italian","Spanish","Polish","Russian","Japanese","Korean","Chinese","Taiwanese","Portuguese","Brazilian"}.Select(l=>new XElement(l,new XElement("Text",s.Name),new XElement("Status","Exported"))))));
  var root=new XElement("ModOps",new XElement("ModOp",new XAttribute("Type","add"),new XAttribute("Path",$"//Assets[Asset/Values/Standard/GUID='{original}']"),asset));
  var map=new XElement("Asset",new XElement("Template","MapTemplate"),new XElement("Values",new XElement("Standard",new XElement("GUID",s.Guid+1),new XElement("Name","IslandTool.Map."+s.Guid)),new XElement("MapTemplate",new XElement("IslandSize","Large"),new XElement("TemplateFilename",s.MapPath),new XElement("TemplateSize","Large"),new XElement("TemplateRegion",region))));
  root.Add(new XElement("ModOp",new XAttribute("Type","add"),new XAttribute("Path","//Assets[Asset/Values/Standard/GUID='110933']"),map));
  void Add(int id,string path,XElement child)=>root.Add(new XElement("ModOp",new XAttribute("Type","add"),new XAttribute("GUID",id),new XAttribute("Path",path),child));
  Add(180036,"/Values/WorldMap/ReleaseSessions",new XElement("Item",new XElement("Session",s.Guid)));
  var sourceScene=world.Assets[501680].Descendants("SessionList").Elements("Item").Single(i=>i.Element("Session")?.Value==original.ToString());var scene=new XElement("Item",new XElement("Session",s.Guid),new XElement("Text",s.Guid));foreach(string field in new[]{"Background","StatisticScreenBackground","TradeRouteBackground","SessionTransferBackground","QuickNavigationBackground","DarkSessionIcon"})if(sourceScene.Element(field) is XElement visual)scene.Add(new XElement(visual));Add(501680,"/Values/SessionScene/SessionList",scene);
  Add(500927,"/Values/SideNotificationsArchive/CoopSessionIcons",new XElement("Item",new XElement("Session",s.Guid),new XElement("Icon",standard.Element("IconFilename")!.Value)));
  foreach(var route in routes)
  {
   // Replace only our connection, preserving every vanilla duration and destination.
   if(world.Assets[route.Destination].Element("Values")?.Element("Session") is null)continue;
   root.Add(new XElement("ModOp",new XAttribute("Type","remove"),new XAttribute("GUID",route.Destination),new XAttribute("Path",$"/Values/Session/TransferData/Item[Session='{s.Guid}']")));
   Add(route.Destination,"/Values/Session/TransferData",Transfer(s.Guid,route.Duration,route.ReturnDirection));
  }
  return root;
 }
 // UI names are read from TextExport, not just the fallback LocaText in assets.xml.
 public static readonly string[] TextLanguages=["english","french","german","italian","spanish","polish","russian","japanese","korean","chinese","taiwanese","portuguese","brazilian"];
 public static bool IsSessionTextPath(string path)=>TextLanguages.Any(l=>path.Equals($"data/config/gui/texts_{l}.xml",StringComparison.OrdinalIgnoreCase));
 public static XElement NameTexts(CustomSessionSettings s)
 {
  string marker="IslandTool.SessionName."+s.Guid;
  return new XElement("ModOps",
   new XElement("ModOp",new XAttribute("Type","remove"),new XAttribute("Path",$"/TextExport/Texts/Text[GUID='{s.Guid}']"),new XComment(marker)),
   new XElement("ModOp",new XAttribute("Type","add"),new XAttribute("Path","/TextExport/Texts"),new XComment(marker),new XElement("Text",new XElement("GUID",s.Guid),new XElement("Text",s.Name))));
 }
 public static string MergeNameTexts(string existing,string incoming)
 {
  var old=XElement.Parse(existing);var next=XElement.Parse(incoming);
  if(old.Name!="ModOps"||next.Name!="ModOps")throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Le fichier de textes doit avoir une racine ModOps."));
  var markers=next.Elements("ModOp").SelectMany(o=>o.Nodes().OfType<XComment>()).Select(c=>c.Value).Where(v=>v.StartsWith("IslandTool.SessionName.",StringComparison.Ordinal)).ToHashSet();
  foreach(var op in old.Elements("ModOp").Where(o=>o.Nodes().OfType<XComment>().Any(c=>markers.Contains(c.Value))).ToArray())op.Remove();
  old.Add(next.Elements());return old.ToString();
 }
 public static void WriteNameTexts(string root,CustomSessionSettings s)
 {
  string incoming=NameTexts(s).ToString();
  foreach(string language in TextLanguages){string path=GameIslandCatalog.SafePath(root,$"data/config/gui/texts_{language}.xml");Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,File.Exists(path)?MergeNameTexts(File.ReadAllText(path),incoming):incoming);}
 }
 public static void WriteAssets(string path,XDocument document)=>File.WriteAllText(path,document.Root!.ToString());
 public static XDocument IndependentLayout(XDocument original,XDocument existing)
 {
  var result=CleanLayout(original);var map=result.Descendants("MapTemplate").Single();
  map.Add(CleanLayout(existing).Descendants("TemplateElement").Where(n=>n.Element("Element")?.Element("IslandLabel")?.Value.StartsWith("islandtool_",StringComparison.Ordinal)==true).Select(n=>new XElement(n)));
  map.SetElementValue("ElementCount",map.Elements("TemplateElement").Count());return result;
 }
 public static XDocument CleanLayout(XDocument source)
 {
  var doc=new XDocument(source);var map=doc.Descendants("MapTemplate").Single();
  var clean=new XElement("MapTemplate",new XElement(map.Element("Size")!),new XElement(map.Element("PlayableArea")!),new XElement("RandomlyPlacedThirdParties"));
  foreach(var node in map.Elements("TemplateElement").Where(RegionalPlacement.Random))
  {
   var e=node.Element("Element")!;string label=e.Element("IslandLabel")?.Value??"";
   // Keep only regular random slots, with freshly constructed neutral configuration.
   var next=new XElement("Element",new XElement("Position",e.Element("Position")?.Value??"0 0"),new XElement("Size",e.Element("Size")?.Value??"Large"),new XElement("Difficulty"),new XElement("Config",new XElement("Type",new XElement("id","Normal")),new XElement("Difficulty")),new XElement("FertilityGuids"),new XElement("RandomizeFertilities",1),new XElement("MineSlotMapping"));
   if(label.StartsWith("islandtool_",StringComparison.Ordinal))next.Add(new XElement("IslandLabel",label));
   clean.Add(new XElement("TemplateElement",new XElement("ElementType",1),next));
  }
  clean.AddFirst(new XElement("ElementCount",clean.Elements("TemplateElement").Count()));map.ReplaceWith(clean);return doc;
 }
 static XElement Transfer(int destination,int ms,string direction)=>new("Item",new XElement("Session",destination),new XElement("Duration",ms),new XElement("Direction",direction));
 public static async Task ApplyAsync(RandomIslandSettings settings,string gameFolder,string compiledRoot,IslandToolProcess process,IProgress<string>? progress,CancellationToken token)
 {
  var s=settings.CustomSession!;var problem=s.Validate(settings.Guid);if(problem is not null)throw new InvalidDataException(problem);
  var root=await PrepareAsync(process,gameFolder,Path.Combine(RdaGameResources.WorkspaceFolder,"session-worldmap"),progress,token);
  var world=new SessionWorldMap(GameIslandCatalog.SafePath(root,RandomIslandIntegration.AssetsPath),GameIslandCatalog.SafePath(root,SessionWorldMap.WorldFile));
  SessionModDiscovery.Apply(world,SessionModDiscovery.Roots(gameFolder));
  if((world.AssetIds.Contains(s.Guid)||world.AssetIds.Contains(s.Guid+1))&&!(world.Assets.TryGetValue(s.Guid,out var existingSession)&&existingSession.Element("Values")?.Element("Standard")?.Element("Name")?.Value=="IslandTool.Session."+s.Guid))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Les GUID de région correspondent à des assets du jeu."));
  await PreparePreviewAsync(process,gameFolder,root,progress,token);
  world.Navigation=await Task.Run(()=>WorldSeaNavigation.Load(Path.Combine(root,"data"),token),token);
  File.WriteAllLines(Path.Combine(compiledRoot,"sessions-detectees.txt"),world.Diagnostics);
  var routes=world.Routes(s);var assets=GameIslandCatalog.SafePath(compiledRoot,RandomIslandIntegration.AssetsPath);var doc=XDocument.Load(assets);doc.Root!.Add(Assets(s,settings.Region,world,routes).Elements());WriteAssets(assets,doc);WriteNameTexts(compiledRoot,s);
  var patch=GameIslandCatalog.SafePath(compiledRoot,WorldPatch);Directory.CreateDirectory(Path.GetDirectoryName(patch)!);world.Patch(s,routes).Save(patch);
  var manifest=GameIslandCatalog.SafePath(compiledRoot,Manifest(s));Directory.CreateDirectory(Path.GetDirectoryName(manifest)!);File.WriteAllText(manifest,JsonSerializer.Serialize(s,new JsonSerializerOptions{WriteIndented=true}));
  File.WriteAllLines(Path.Combine(compiledRoot,$"voyages-region-{s.Guid}.txt"),routes.Select(r=>Anno1800IslandTool.Core.Localization.TextCatalog.F($"{s.Name} ↔ {world.Name(r.Destination)} : {r.Duration/1000}s (durée de référence, hors vitesse propre du navire)")));
 }
 public static string MergeWorldPatch(string oldText,string newText)
 {
  var old=XElement.Parse(oldText);var next=XElement.Parse(newText);if(old.Name!="ModOps"||next.Name!="ModOps")throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Le patch de carte du monde existant n’est pas au format ModOps."));
  var names=next.Descendants("Name").Select(n=>n.Value).ToHashSet();
  foreach(var op in old.Elements("ModOp").Where(o=>(string?)o.Attribute("Path") is "/DummyRoot/Groups" or "/SplineData"))
   foreach(var n in op.Elements().ToArray())if(n.Name=="k"&&names.Contains(n.Value)||n.Element("Name") is XElement name&&names.Contains(name.Value))n.Remove();
  foreach(var op in old.Elements().Where(o=>!o.HasElements).ToArray())if((string?)op.Attribute("Type")=="add")op.Remove();
  old.Add(next.Elements());return old.ToString();
 }
}

