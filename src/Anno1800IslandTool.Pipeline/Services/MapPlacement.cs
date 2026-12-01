using Anno1800IslandTool.Core.Localization;
using System.Xml.Linq;
namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>Full terrain footprints, independent of active-land size classifications.</summary>
public static class MapPlacement
{
 public const int Gap = 48;
 public static bool Owned(XElement node) => node.Element("Element")?.Element("IslandLabel")?.Value.StartsWith("islandtool_", StringComparison.Ordinal) == true;
 public static int[] Numbers(string value) => value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
 public static int Footprint(string label, IReadOnlyDictionary<string,int>? slots = null) =>
  label == IslandTemplatePools.SharedLabel ? IslandTemplatePools.SharedTerrainSize :
  label == ArcticPassageExport.Label ? ArcticPassageExport.Footprint :
  slots is not null && slots.TryGetValue(label,out var size) ? size : label switch {
   "islandtool_large" => 512, "islandtool_medium" => 384, _ => 192 };
 public static int Width(XElement node, Func<string,int> fixedSize, IReadOnlyDictionary<string,int>? slots = null)
 {
  var e=node.Element("Element")!;var path=e.Element("MapFilePath")?.Value;var label=e.Element("IslandLabel")?.Value??"";
  int width=!string.IsNullOrWhiteSpace(path)?fixedSize(path):node.Element("ElementType")?.Value=="2"?32:
   label.StartsWith("islandtool_",StringComparison.Ordinal)?Footprint(label,slots):
   slots is not null&&e.Element("Config")?.Element("Type")?.Element("id")?.Value is string npc&&slots.TryGetValue("$npc_"+npc,out int npcSize)?npcSize:
   e.Element("Size")?.Value switch {"Medium" or "1"=>320,"Large" or "2"=>slots?.GetValueOrDefault(RegionalPlacement.LargeLimit,384)??384,_=>192};
  if(width<=0)throw new InvalidDataException(TextCatalog.T("Dimensions inconnues pour une île : ")+path);
  return width;
 }
 public readonly record struct Box(int X,int Y,int Size)
 {
  public bool Conflicts(Box b,int gap=Gap)=>X-gap<b.X+b.Size && X+Size+gap>b.X && Y-gap<b.Y+b.Size && Y+Size+gap>b.Y;
 }
 public static Box Bounds(XElement node,Func<string,int> fixedSize,IReadOnlyDictionary<string,int>? slots=null)
 {var xy=Numbers(node.Element("Element")!.Element("Position")!.Value);return new(xy[0],xy[1],Width(node,fixedSize,slots));}
 static bool Inside(Box b,XElement map)
 {var a=Numbers(map.Element("PlayableArea")!.Value);var s=Numbers(map.Element("Size")!.Value);return b.X>=Math.Max(0,a[0])+Gap && b.Y>=Math.Max(0,a[1])+Gap && b.X+b.Size+Gap<=Math.Min(a[2],s[0]) && b.Y+b.Size+Gap<=Math.Min(a[3],s[1]);}
 public static Box? Find(XElement map,int size,IReadOnlyList<Box> occupied)
 {
  var a=Numbers(map.Element("PlayableArea")!.Value);var s=Numbers(map.Element("Size")!.Value);
  for(int y=(Math.Max(0,a[1])+Gap+7)/8*8;y+size+Gap<=Math.Min(a[3],s[1]);y+=16)
   for(int x=(Math.Max(0,a[0])+Gap+7)/8*8;x+size+Gap<=Math.Min(a[2],s[0]);x+=16)
   {var b=new Box(x,y,size);if(!occupied.Any(o=>b.Conflicts(o)))return b;}
  return null;
 }
 // Maximize clearance to neighbours and edges; deterministic and aligned to the native grid.
 public static Box? FindDistributed(XElement map,int size,IReadOnlyList<Box> occupied,int gap=Gap,Func<Box,bool>? allowed=null)
 {
  var a=Numbers(map.Element("PlayableArea")!.Value);var dimensions=Numbers(map.Element("Size")!.Value);
  int right=Math.Min(a[2],dimensions[0]),bottom=Math.Min(a[3],dimensions[1]);
  Box? best=null;double score=double.NegativeInfinity;
  for(int y=(Math.Max(0,a[1])+gap+7)/8*8;y+size+gap<=bottom;y+=32)
  for(int x=(Math.Max(0,a[0])+gap+7)/8*8;x+size+gap<=right;x+=32)
  {
   var b=new Box(x,y,size);if(allowed is not null&&!allowed(b)||occupied.Any(o=>b.Conflicts(o,gap)))continue;
   double clearance=Math.Min(Math.Min(x-a[0],y-a[1]),Math.Min(right-x-size,bottom-y-size));
   foreach(var o in occupied){double dx=Math.Max(0,Math.Max(o.X-x-size,x-o.X-o.Size));double dy=Math.Max(0,Math.Max(o.Y-y-size,y-o.Y-o.Size));clearance=Math.Min(clearance,Math.Sqrt(dx*dx+dy*dy));}
   if(clearance>score){best=b;score=clearance;}
  }
  return best;
 }
 /// <summary>Keep all native elements intact; only relocate unsafe generated additions.</summary>
 public static XDocument Repair(XDocument source,Func<string,int> fixedSize,IReadOnlyDictionary<string,int>? slots=null)
 {
  var doc=new XDocument(source);var map=doc.Descendants("MapTemplate").Single();
  var nodes=map.Elements("TemplateElement").ToArray();var occupied=nodes.Where(n=>!Owned(n)).Select(n=>Bounds(n,fixedSize,slots)).ToList();
  foreach(var group in nodes.Where(Owned).GroupBy(n=>string.IsNullOrWhiteSpace(n.Element("Element")!.Element("MapFilePath")?.Value)?0:1).OrderBy(g=>g.Key))
  {
  var pending=new List<XElement>();
  foreach(var n in group)
  {
   var b=Bounds(n,fixedSize,slots);
   if(b.X%8==0 && b.Y%8==0 && Inside(b,map) && !occupied.Any(o=>b.Conflicts(o)))occupied.Add(b);else pending.Add(n);
  }
  foreach(var n in pending)
  {
   var width=Width(n,fixedSize,slots);Box? place;
   while((place=Find(map,width,occupied)) is null)
   {
    var s=Numbers(map.Element("Size")!.Value);var a=Numbers(map.Element("PlayableArea")!.Value);
    if(s[0]!=s[1] || s[0]>=4096)throw new InvalidDataException(TextCatalog.T("Aucun emplacement sûr pour l’île ajoutée : ")+n.Element("Element")!.Element("IslandLabel")?.Value);
    int side=Math.Min(4096,(s[0]+255)/256*256+256),delta=side-s[0];
    map.SetElementValue("Size",$"{side} {side}");map.SetElementValue("PlayableArea",$"{a[0]} {a[1]} {a[2]+delta} {a[3]+delta}");
   }
   n.Element("Element")!.SetElementValue("Position",$"{place.Value.X} {place.Value.Y}");occupied.Add(place.Value);
  }
  }
  Validate(doc,fixedSize,slots);return doc;
 }
 public static void Validate(XDocument doc,Func<string,int> fixedSize,IReadOnlyDictionary<string,int>? slots=null)
 {
  var map=doc.Descendants("MapTemplate").Single();var nodes=map.Elements("TemplateElement").ToArray();
  for(int i=0;i<nodes.Length;i++)
  {
   var a=Bounds(nodes[i],fixedSize,slots);
   if(Owned(nodes[i]) && (!Inside(a,map)||a.X%8!=0||a.Y%8!=0))throw new InvalidDataException(TextCatalog.T("Une île ajoutée dépasse les limites de placement de la carte."));
   for(int j=i+1;j<nodes.Length;j++)if((Owned(nodes[i])||Owned(nodes[j])) && a.Conflicts(Bounds(nodes[j],fixedSize,slots)))throw new InvalidDataException(TextCatalog.T("Une île ajoutée chevauche une autre île ou sa marge de navigation."));
  }
 }
}
