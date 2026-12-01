using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>The same deterministic slot plan is rendered by the editor and serialized for the game.</summary>
public static class CustomRegionLayout
{
 // Verified in vanilla MapGenerator 2002538 and the native large island files.
 public const int VanillaLargeFootprint=384;
 public sealed record Slot(string Label,string Category,int X,int Y,int Width){public string Id {get;init;}="";}
 public static void PrepareExportedIsland(CustomSessionSettings settings, RegionFixedIsland island, string pool)
 {
  if (island.Width != IslandTemplatePools.SharedTerrainSize || settings.FixedIslands.Any(i => i.Guid == island.Guid))
   EnsureExportedIslandFixed(settings, island, pool);
 }
 public static void EnsureExportedIslandFixed(CustomSessionSettings settings,RegionFixedIsland island,string formerPoolLabel)
 {
  int index=settings.FixedIslands.FindIndex(i=>i.Guid==island.Guid);
  if(index>=0){settings.FixedIslands[index]=island;return;}
  settings.FixedIslands.Add(island);
  // Preserve the position already chosen for the former random slot.
  if(!settings.IslandPositions.Any(p=>p.Id==island.SlotId)){
   int position=settings.IslandPositions.FindIndex(p=>p.Id==formerPoolLabel+":0");
   if(position>=0)settings.IslandPositions[position]=settings.IslandPositions[position] with{Id=island.SlotId};
  }
 }
 public static int MerchantLimit(string biome)=>biome=="Moderate"?3:biome=="Colony01"?1:0;
 public static bool SupportsPirates(string biome)=>biome is "Moderate" or "Colony01";
 public static IReadOnlyList<Slot> Plan(CustomSessionSettings settings,IReadOnlyDictionary<string,int> footprints,IReadOnlyDictionary<string,int> counts)
 {
  int side=settings.RegionSize;
  if(side is not (2048 or 2304 or 2560 or 2816 or CustomSessionSettings.MaximumRegionSize))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Taille de région invalide."));
  if(settings.MerchantCount<0||settings.MerchantCount>MerchantLimit(settings.Biome)||settings.IncludePirates&&!SupportsPirates(settings.Biome))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Marchands ou pirates indisponibles pour ce biome."));
  if(settings.Merchants.Distinct().Count()!=settings.Merchants.Count)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Marchand ajouté plusieurs fois."));
  if(settings.FixedIslands.GroupBy(i=>i.Guid).Any(g=>g.Count()>1))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Île fixe ajoutée plusieurs fois."));
  foreach(var island in settings.FixedIslands)if(island.Guid<=0||island.Width<=0||island.Width>768||!island.Path.StartsWith("data/",StringComparison.Ordinal)||!island.Path.EndsWith(".a7m",StringComparison.OrdinalIgnoreCase)||island.Path.Split('/','\\').Contains(".."))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Île fixe invalide : ")+island.Name);
  var rng=new Random(settings.LayoutSeed);var result=new List<Slot>();
  var requests=new List<(string Label,string Category,int Width,bool Required)>();
  foreach(var pair in counts.OrderBy(p=>p.Key,StringComparer.Ordinal))
  {
   if(pair.Value<=0 || pair.Key==IslandTemplatePools.SharedLabel && settings.FixedIslands.Any(i=>i.Width==768))continue;
   int width=MapPlacement.Footprint(pair.Key,footprints);
   string category=pair.Key==IslandTemplatePools.SharedLabel?"768":pair.Key.EndsWith("small")?"Small":pair.Key.EndsWith("medium")?"Medium":"Large";
   int number=pair.Key.EndsWith("_extended",StringComparison.Ordinal)?1:Math.Min(4,pair.Value);
   for(int i=0;i<number;i++)requests.Add((pair.Key,category,width,true));
  }
  foreach(var island in settings.FixedIslands)requests.Add((island.SlotLabel,island.Width>384?"768":island.Width>272?"Large":island.Width>192?"Medium":"Small",island.Width,true));
  foreach(var id in settings.Merchants){var merchant=RegionMerchants.Get(id);requests.Add(("merchant:"+id,"ThirdParty",merchant.Width,true));}
  for(int i=0;i<settings.MerchantCount;i++)requests.Add(("","ThirdParty",128,true));
  if(settings.IncludePirates)requests.Add(("","Pirate",256,true));
  double factor=(double)side*side/(2048*2048);
  foreach(var (category,width,number) in new[]{("Large",VanillaLargeFootprint,(int)Math.Round(3*factor)),("Medium",320,(int)Math.Round(4*factor)),("Small",192,(int)Math.Round(6*factor))})
   for(int i=0;i<number;i++)requests.Add(("",category,width,false));
  var occurrences=new Dictionary<string,int>();
  var identified=requests.Select(r=>{string key=r.Label.Length>0?r.Label:r.Category;int index=occurrences.GetValueOrDefault(key);occurrences[key]=index+1;return (Request:r,Id:key+":"+index);}).ToArray();
  if(settings.IslandPositions.GroupBy(p=>p.Id).Any(g=>g.Count()>1))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Positions d’îles dupliquées."));
  var saved=settings.IslandPositions.ToDictionary(p=>p.Id);
  foreach(var item in identified.Where(i=>saved.ContainsKey(i.Id)))
  {
   var p=saved[item.Id];var r=item.Request;var slot=new Slot(r.Label,r.Category,p.X,p.Y,r.Width){Id=item.Id};
   if(!CanPlace(slot,result,side))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Placement enregistré invalide : ")+item.Id+Anno1800IslandTool.Core.Localization.TextCatalog.T(". Ouvrez la vue 2D pour réinitialiser la disposition."));
   result.Add(slot);
  }
  foreach(var item in identified.Where(i=>!saved.ContainsKey(i.Id)&&(!settings.PreserveLayout||i.Request.Required)).OrderByDescending(i=>i.Request.Required).ThenByDescending(i=>i.Request.Width))

  {
   var request=item.Request;
   MapPlacement.Box? best=null;double bestScore=double.NegativeInfinity;
   for(int y=48;y+request.Width+48<=side;y+=32)
   for(int x=48;x+request.Width+48<=side;x+=32)
   {
    var box=new MapPlacement.Box(x,y,request.Width);
    if(result.Any(s=>box.Conflicts(new(s.X,s.Y,s.Width))))continue;
    double clearance=Math.Min(Math.Min(x,y),Math.Min(side-x-request.Width,side-y-request.Width));
    foreach(var s in result){double dx=Math.Max(0,Math.Max(s.X-x-request.Width,x-s.X-s.Width));double dy=Math.Max(0,Math.Max(s.Y-y-request.Width,y-s.Y-s.Width));clearance=Math.Min(clearance,Math.Sqrt(dx*dx+dy*dy));}
    double score=clearance*(.55+rng.NextDouble()*.9);
    if(score>bestScore){bestScore=score;best=box;}
   }
   if(best is null){if(request.Required)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Pas assez d’espace libre. Déplacez ou retirez un emplacement ordinaire dans la vue 2D, réinitialisez les positions ou choisissez une région plus grande."));continue;}
   result.Add(new(request.Label,request.Category,best.Value.X,best.Value.Y,request.Width){Id=item.Id});
  }
  return result.OrderBy(s=>Array.FindIndex(identified,i=>i.Id==s.Id)).ToArray();
 }
 public static bool CanPlace(Slot slot,IEnumerable<Slot> others,int side)=>slot.X%8==0&&slot.Y%8==0&&slot.X>=48&&slot.Y>=48&&slot.X+slot.Width+48<=side&&slot.Y+slot.Width+48<=side&&!others.Where(s=>s.Id!=slot.Id).Any(s=>new MapPlacement.Box(slot.X,slot.Y,slot.Width).Conflicts(new(s.X,s.Y,s.Width)));
 public static XDocument Build(XDocument native,CustomSessionSettings settings,IReadOnlyDictionary<string,int> footprints,IReadOnlyDictionary<string,int> counts)
 {
  var doc=CustomSessionExport.CleanLayout(native);var map=doc.Descendants("MapTemplate").Single();map.Elements("TemplateElement").Remove();
  int side=settings.RegionSize;map.SetElementValue("Size",$"{side} {side}");map.SetElementValue("PlayableArea",$"0 0 {side} {side}");
  foreach(var slot in Plan(settings,footprints,counts))
  {
   var fixedIsland=settings.FixedIslands.SingleOrDefault(i=>i.SlotId==slot.Id);
   if(fixedIsland is not null){map.Add(RegionalMapEdit.FixedIslandElement($"{slot.X} {slot.Y}",fixedIsland.Path));continue;}
   var merchant=RegionMerchants.FromSlot(slot.Id);
   if(merchant is not null){
    var fixedElement=new XElement("Element",new XElement("Position",$"{slot.X} {slot.Y}"),new XElement("MapFilePath",merchant.Path),new XElement("Rotation90",0),new XElement("FertilityGuids"),new XElement("MineSlotMapping"),new XElement("RandomIslandConfig",new XElement("value",new XElement("Type",new XElement("id","ThirdParty")),new XElement("Difficulty",new XElement("id","Normal")))));
    if(merchant.Label.Length>0)fixedElement.Add(new XElement("IslandLabel",merchant.Label));
    map.Add(new XElement("TemplateElement",fixedElement));continue;
   }
   var e=new XElement("Element",new XElement("Position",$"{slot.X} {slot.Y}"),new XElement("Size",slot.Category=="768"?"Large":slot.Category),new XElement("Difficulty"),new XElement("Config",new XElement("Type",new XElement("id",slot.Category is "ThirdParty" or "Pirate"?slot.Category:"Normal")),new XElement("Difficulty")),new XElement("FertilityGuids"),new XElement("RandomizeFertilities",1),new XElement("MineSlotMapping"));
   if(slot.Category is "ThirdParty" or "Pirate")e.Element("Size")!.Remove();
   if(slot.Label.Length>0)e.Add(new XElement("IslandLabel",slot.Label));
   map.Add(new XElement("TemplateElement",new XElement("ElementType",1),e));
  }
  if(settings.EnableShipPoint){var point=RegionNavigation.Spawn(settings,Plan(settings,footprints,counts));map.Add(new XElement("TemplateElement",new XElement("ElementType",2),new XElement("Element",new XElement("Position",$"{point.X} {point.Y}"))));}
  map.SetElementValue("ElementCount",map.Elements("TemplateElement").Count());return doc;
 }
}
