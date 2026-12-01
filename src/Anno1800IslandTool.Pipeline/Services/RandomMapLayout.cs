using System.Xml.Linq;
using Anno1800IslandTool.Pipeline.Export;
namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>Conservative placement: fixed islands and all special slots are immutable.
/// The single extended slot uses the same label across exports, never a per-island label.</summary>
public static class RandomMapLayout
{
 public const string ExtendedLabel="islandtool_extended";
 public sealed record Result(XDocument Document,int Removed,int X,int Y,int Footprint);
 private sealed record Obstacle(XElement Node,int X,int Y,int Size,bool Removable);
 private static int[] Numbers(string? text,int count)
 {
  var values=(text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
  if(values.Length!=count)throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Coordonnées de carte invalides."));
  return values;
 }
 public static string SizeClass(int size)=>size<=192?"Small":size<=272?"Medium":"Large";
 public static string SlotLabel(int size)=>size>384?ExtendedLabel:"islandtool_"+SizeClass(size).ToLowerInvariant();
 internal static XElement RandomIslandElement(string position, string sizeClass, string label) =>
  new("TemplateElement",new XElement("ElementType",1),new XElement("Element",
   new XElement("Position",position),new XElement("Size",sizeClass),new XElement("Difficulty"),
   new XElement("Config",new XElement("Type",new XElement("id","Normal")),new XElement("Difficulty")),
   new XElement("IslandLabel",label),new XElement("FertilityGuids"),new XElement("RandomizeFertilities",1),new XElement("MineSlotMapping")));
 public static Result AdaptWithExpansion(XDocument source,int size,Func<string,int> fixedIslandSize)
 {
  // Try the original layout first. Expansion preserves the original coordinates.
  try{return Adapt(source,size,fixedIslandSize);}catch(InvalidDataException e) when(e.Data.Contains("NoSafeSlot")){}
  var map=source.Descendants("MapTemplate").Single();var dimensions=Numbers(map.Element("Size")?.Value,2);var area=Numbers(map.Element("PlayableArea")?.Value,4);
  if(dimensions[0]!=dimensions[1])throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Carte rectangulaire non prise en charge pour l’agrandissement."));
  for(int side=((dimensions[0]+255)/256)*256+256;side<=4096;side+=256)
  {
   var candidate=new XDocument(source);var m=candidate.Descendants("MapTemplate").Single();int delta=side-dimensions[0];
   m.SetElementValue("Size",$"{side} {side}");m.SetElementValue("PlayableArea",$"{area[0]} {area[1]} {area[2]+delta} {area[3]+delta}");
   try{return Adapt(candidate,size,fixedIslandSize);}catch(InvalidDataException e) when(e.Data.Contains("NoSafeSlot")){}
  }
  throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Aucun emplacement sûr dans la limite d’agrandissement de 4096. Les îles protégées sont conservées."));
 }
 public static Result Adapt(XDocument source,int size,Func<string,int> fixedIslandSize,bool allowRemoval=true,IReadOnlyDictionary<string,int>? slotFootprints=null)
 {
  if(size<=0||size>768)throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Taille prise en charge : 1 à 768."));
  var doc=new XDocument(source);var map=doc.Descendants("MapTemplate").Single();
  var dimensions=Numbers(map.Element("Size")?.Value,2);
  var area=Numbers(map.Element("PlayableArea")?.Value,4);
  int footprint=MapPlacement.Footprint(SlotLabel(size),slotFootprints);
  const int gap=MapPlacement.Gap;
  var obstacles=new List<Obstacle>();
  foreach(var node in map.Elements("TemplateElement"))
  {
   var e=node.Element("Element")??throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Élément de carte sans données."));
   var xy=Numbers(e.Element("Position")?.Value,2);
   var elementType=node.Element("ElementType")?.Value??"0";
   var path=e.Element("MapFilePath")?.Value;
   var label=e.Element("IslandLabel")?.Value??"";
   var type=e.Element("Config")?.Element("Type")?.Element("id")?.Value??"Normal";
   int width=MapPlacement.Width(node,fixedIslandSize,slotFootprints);
   if(width<=0)throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Dimensions inconnues pour une île protégée : ")+path);
   // Never delete fixed islands, Crown Falls, Cape corners, ships, starters,
   // third parties or labelled scenario slots. Arctic's ordinary small#N is known.
   bool removable=allowRemoval && elementType=="1" && string.IsNullOrWhiteSpace(path) && type is "Normal" or "0" &&
    (label.Length==0 || label.StartsWith("small#",StringComparison.Ordinal));
   if(label==ExtendedLabel && SlotLabel(size)==ExtendedLabel)throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("La carte contient déjà l’emplacement étendu. Repartez de la carte du jeu."));
   obstacles.Add(new(node,xy[0],xy[1],width,removable));
  }
  bool Overlaps(int x,int y,Obstacle o)=>x-gap<o.X+o.Size && x+footprint+gap>o.X && y-gap<o.Y+o.Size && y+footprint+gap>o.Y;
  (int X,int Y,List<Obstacle> Removed)? best=null;
  int Align8(int value)=>checked((value+7)/8*8);
  int right=Math.Min(area[2],dimensions[0]),bottom=Math.Min(area[3],dimensions[1]);
  for(int y=Align8(Math.Max(0,area[1])+gap);y+footprint+gap<=bottom;y+=16)
   for(int x=Align8(Math.Max(0,area[0])+gap);x+footprint+gap<=right;x+=16)
   {
    var hit=obstacles.Where(o=>Overlaps(x,y,o)).ToList();
    if(hit.Any(o=>!o.Removable))continue;
    if(best is null||hit.Count<best.Value.Removed.Count)best=(x,y,hit);
   }
  if(best is null)throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Aucun emplacement sûr pour cette île dans la carte : les îles fixes, de départ et de scénario sont conservées. Une adaptation manuelle de cette carte est nécessaire.")) { Data = { ["NoSafeSlot"] = true } };
  foreach(var o in best.Value.Removed)o.Node.Remove();
  map.Add(RandomIslandElement($"{best.Value.X} {best.Value.Y}",SizeClass(size),SlotLabel(size)));
  map.SetElementValue("ElementCount",map.Elements("TemplateElement").Count());
  return new(doc,best.Value.Removed.Count,best.Value.X,best.Value.Y,footprint);
 }
}
