using Anno1800IslandTool.Core.Localization;
using System.Xml.Linq;
namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>Plans against the global generator size limits, including native random slots.</summary>
public static class RegionalPlacement
{
 public const string LargeLimit = "$generator_large";
 public static bool Random(XElement n)=>n.Element("ElementType")?.Value=="1";
 public static bool Continental(XElement n)=>new[]{"moderate_c_01","colony01_c_01","colony03_a03_01"}.Contains(Path.GetFileNameWithoutExtension(n.Element("Element")?.Element("MapFilePath")?.Value??""));
 static XElement Map(XDocument d)=>d.Descendants("MapTemplate").Single();
 static int Side(XDocument d)=>MapPlacement.Numbers(Map(d).Element("Size")!.Value)[0];
 static void Shift(XElement n,int delta){var e=n.Element("Element")!;var p=MapPlacement.Numbers(e.Element("Position")!.Value);e.SetElementValue("Position",$"{p[0]+delta} {p[1]+delta}");}
 static string Identity(XElement n){var copy=new XElement(n);copy.Element("Element")?.Element("Position")?.Remove();return copy.ToString(SaveOptions.DisableFormatting);}
 // Only replace native coordinates when every native element still matches the original.
 // Foreign edits must not be silently discarded.
 public static XDocument Rebase(XDocument original,XDocument existing)
 {
  var originals=Map(original).Elements("TemplateElement").ToArray();
  var natives=Map(existing).Elements("TemplateElement").Where(n=>!MapPlacement.Owned(n)).ToArray();
  if(originals.Length!=natives.Length || !originals.Select(Identity).SequenceEqual(natives.Select(Identity)))
   throw new InvalidDataException(TextCatalog.T("La carte régionale contient des modifications externes : sa reconstruction automatique les écraserait."));
  var result=new XDocument(original);
  Map(result).Add(Map(existing).Elements("TemplateElement").Where(n=>MapPlacement.Owned(n)&&Random(n)).Select(n=>new XElement(n)));
  Map(result).SetElementValue("ElementCount",Map(result).Elements("TemplateElement").Count());return result;
 }
 // Rebuild counts from unique assets, so repeated exports never accumulate slots.
 public static XDocument PlanPools(XDocument source,Func<string,int> fixedSize,IReadOnlyDictionary<string,int> slots,IReadOnlyDictionary<string,int> counts)
 {
  var candidate=new XDocument(source);var map=Map(candidate);var extras=new List<XElement>();
  foreach(var pair in counts.OrderBy(p=>p.Key,StringComparer.Ordinal))
  {
   var existing=map.Elements("TemplateElement").Where(n=>Random(n)&&n.Element("Element")?.Element("IslandLabel")?.Value==pair.Key).ToArray();
   if(existing.Length==0)
   {
    string category=pair.Key switch {"islandtool_small"=>"Small","islandtool_medium"=>"Medium","islandtool_large" or RandomMapLayout.ExtendedLabel=>"Large",_=>""};
    if(category.Length==0)continue;
    var first=new XElement("TemplateElement",new XElement("ElementType",1),new XElement("Element",new XElement("Position","0 0"),new XElement("Size",category),new XElement("Difficulty"),new XElement("Config",new XElement("Type",new XElement("id","Normal")),new XElement("Difficulty")),new XElement("IslandLabel",pair.Key),new XElement("FertilityGuids"),new XElement("RandomizeFertilities",1),new XElement("MineSlotMapping")));
    map.Add(first);existing=[first];
   }
   int desired=pair.Key==RandomMapLayout.ExtendedLabel?1:Math.Clamp(pair.Value,1,4);
   foreach(var n in existing.Skip(desired))n.Remove();
   for(int i=existing.Length;i<desired;i++){var n=new XElement(existing[0]);n.Element("Element")!.SetElementValue("Position","0 0");map.Add(n);extras.Add(n);}
  }
  while(true)
  {
   map.SetElementValue("ElementCount",map.Elements("TemplateElement").Count());
   try{return Plan(candidate,fixedSize,slots);}
   catch(InvalidDataException e) when(e.Data.Contains("NoRegionalSpace") && extras.Count>0)
   {extras[^1].Remove();extras.RemoveAt(extras.Count-1);}
  }
 }
 public static XDocument Plan(XDocument source,Func<string,int> fixedSize,IReadOnlyDictionary<string,int> slots)
 {
  int old=Side(source);var area=MapPlacement.Numbers(Map(source).Element("PlayableArea")!.Value);
  bool north=Map(source).Elements("TemplateElement").Any(Continental);
  for(int side=old;side<=4096;side=(side+255)/256*256+256)
  {
   var doc=new XDocument(source);var map=Map(doc);int delta=side-old;
   map.SetElementValue("Size",$"{side} {side}");map.SetElementValue("PlayableArea",$"{area[0]} {area[1]} {area[2]+delta} {area[3]+delta}");
   var nodes=map.Elements("TemplateElement").ToArray();if(north)foreach(var n in nodes.Where(n=>!MapPlacement.Owned(n)))Shift(n,delta);
   var fixedNodes=nodes.Where(n=>!Random(n)).ToArray();
   foreach(var c in fixedNodes.Where(Continental))
   {
    int width=MapPlacement.Width(c,fixedSize,slots);var p=MapPlacement.Numbers(c.Element("Element")!.Element("Position")!.Value);
    if(p[0]!=side-width||p[1]!=side-width)throw new InvalidDataException(TextCatalog.T("Une île continentale n’est pas ancrée au coin nord."));
   }
   var occupied=fixedNodes.Select(n=>MapPlacement.Bounds(n,fixedSize,slots)).ToList();var pending=new List<XElement>();
   foreach(var n in nodes.Where(Random).OrderByDescending(n=>MapPlacement.Owned(n)).ThenByDescending(n=>MapPlacement.Width(n,fixedSize,slots)))
   {
    var b=MapPlacement.Bounds(n,fixedSize,slots);
    if(Inside(b,map)&&!occupied.Any(o=>b.Conflicts(o)))occupied.Add(b);else pending.Add(n);
   }
   bool success=true;
   foreach(var n in pending)
   {
    var b=MapPlacement.Bounds(n,fixedSize,slots);var target=MapPlacement.Owned(n)?MapPlacement.FindDistributed(map,b.Size,occupied):FindNearest(map,b,occupied);
    if(target is null){success=false;break;}
    n.Element("Element")!.SetElementValue("Position",$"{target.Value.X} {target.Value.Y}");occupied.Add(target.Value);
   }
   if(success){RepairShipPoints(doc,fixedSize,slots);Validate(doc,fixedSize,slots);return doc;}
  }
  throw new InvalidDataException(TextCatalog.T("Aucun placement régional sans chevauchement ne tient dans 4096 cases.")) { Data = { ["NoRegionalSpace"] = true } };
 }
 static bool Inside(MapPlacement.Box b,XElement map){var a=MapPlacement.Numbers(map.Element("PlayableArea")!.Value);return b.X>=a[0]+MapPlacement.Gap&&b.Y>=a[1]+MapPlacement.Gap&&b.X+b.Size+MapPlacement.Gap<=a[2]&&b.Y+b.Size+MapPlacement.Gap<=a[3]&&b.X%8==0&&b.Y%8==0;}
 static MapPlacement.Box? FindNearest(XElement map,MapPlacement.Box preferred,List<MapPlacement.Box> occupied)
 {
  var a=MapPlacement.Numbers(map.Element("PlayableArea")!.Value);MapPlacement.Box? best=null;long distance=long.MaxValue;
  for(int y=(a[1]+MapPlacement.Gap+7)/8*8;y+preferred.Size+MapPlacement.Gap<=a[3];y+=16)
  for(int x=(a[0]+MapPlacement.Gap+7)/8*8;x+preferred.Size+MapPlacement.Gap<=a[2];x+=16)
  {long d=(long)(x-preferred.X)*(x-preferred.X)+(long)(y-preferred.Y)*(y-preferred.Y);if(d>=distance)continue;var b=new MapPlacement.Box(x,y,preferred.Size);if(occupied.Any(o=>b.Conflicts(o)))continue;best=b;distance=d;}
  return best;
 }
 // Native starts stay in place unless an expanded fixed island makes them unsafe.
 public static void RepairShipPoints(XDocument doc,Func<string,int> fixedSize,IReadOnlyDictionary<string,int> slots)
 {
  var map=Map(doc);int side=Side(doc);
  var islands=map.Elements("TemplateElement").Where(n=>n.Element("ElementType")?.Value!="2")
   .Select((n,i)=>{var b=MapPlacement.Bounds(n,fixedSize,slots);return new CustomRegionLayout.Slot("","",b.X,b.Y,b.Size){Id=i.ToString()};}).ToArray();
  foreach(var ship in map.Elements("TemplateElement").Where(n=>n.Element("ElementType")?.Value=="2"))
  {
   var p=MapPlacement.Numbers(ship.Element("Element")!.Element("Position")!.Value);
   var point=new Anno1800IslandTool.Core.Models.RegionShipPoint(p[0],p[1]);
   if(RegionNavigation.Safe(point,islands,side))continue;
   var settings=new Anno1800IslandTool.Core.Models.CustomSessionSettings{RegionSize=side,Rotation=Math.Atan2(p[0]-side/2d,p[1]-side/2d)*180/Math.PI};
   // Preserve the planner navigation gap around the relocated start.
   point=RegionNavigation.Spawn(settings,islands.Select(i=>i with{X=i.X-32,Y=i.Y-32,Width=i.Width+64}).ToArray());
   ship.Element("Element")!.SetElementValue("Position",$"{point.X} {point.Y}");
  }
 }
 public static void Validate(XDocument doc,Func<string,int> fixedSize,IReadOnlyDictionary<string,int> slots)
 {
  var map=Map(doc);var nodes=map.Elements("TemplateElement").ToArray();
  foreach(var n in nodes.Where(Random))
  {
   var b=MapPlacement.Bounds(n,fixedSize,slots);if(!Inside(b,map))throw new InvalidDataException(TextCatalog.T("Un emplacement aléatoire dépasse les limites de placement."));
   foreach(var other in nodes.Where(o=>o!=n))if(b.Conflicts(MapPlacement.Bounds(other,fixedSize,slots)))throw new InvalidDataException(TextCatalog.T("Un emplacement aléatoire chevauche une île ou sa marge de navigation."));
  }
  foreach(var n in nodes.Where(Continental)){int xy=Side(doc)-fixedSize(n.Element("Element")!.Element("MapFilePath")!.Value);if(n.Element("Element")!.Element("Position")!.Value!=$"{xy} {xy}")throw new InvalidDataException(TextCatalog.T("L’île continentale doit rester dans le coin nord."));}
 }
}
