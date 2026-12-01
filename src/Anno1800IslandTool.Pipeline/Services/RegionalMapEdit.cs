using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
namespace Anno1800IslandTool.Pipeline.Services;
public sealed class RegionalMapEdit(string path,XDocument source,IReadOnlyDictionary<string,int> sizes,IReadOnlyDictionary<string,int> footprints,IReadOnlyList<RegionFixedIsland> islands)
{
 readonly HashSet<XElement> changed=new();
 public string Path {get;}=path;
 public XDocument Document {get;}=new(source);
 public IReadOnlyList<RegionFixedIsland> Islands {get;}=islands;
 public XElement Map=>Document.Descendants("MapTemplate").Single();
 public int Width=>MapPlacement.Numbers(Map.Element("Size")!.Value)[0];
 public int Height=>MapPlacement.Numbers(Map.Element("Size")!.Value)[1];
 public IEnumerable<XElement> Elements=>Map.Elements("TemplateElement");
 public int Size(XElement n)=>MapPlacement.Width(n,p=>sizes[p],footprints);
 public bool Editable(XElement n){var e=n.Element("Element")!;var file=e.Element("MapFilePath")?.Value;return !RegionalPlacement.Continental(n)&&n.Element("ElementType")?.Value!="2"&&(RegionalPlacement.Random(n)||file is not null&&(Islands.Any(i=>i.Path==file)||file.Contains("/islands/pool/",StringComparison.OrdinalIgnoreCase)));}
 public string Name(XElement n){if(IsSharedSlot(n))return Anno1800IslandTool.Core.Localization.TextCatalog.T("Île de 768 au hasard");var e=n.Element("Element")!;var file=e.Element("MapFilePath")?.Value;return file is not null?(Islands.FirstOrDefault(i=>i.Path==file)?.Name??System.IO.Path.GetFileNameWithoutExtension(file)):e.Element("IslandLabel")?.Value??e.Element("Size")?.Value??Anno1800IslandTool.Core.Localization.TextCatalog.T("Spécial");}
 public bool CanMove(XElement n,int x,int y){var area=MapPlacement.Numbers(Map.Element("PlayableArea")!.Value);int size=Size(n);var box=new MapPlacement.Box(x,y,size);return Editable(n)&&x%8==0&&y%8==0&&x>=area[0]+48&&y>=area[1]+48&&x+size+48<=area[2]&&y+size+48<=area[3]&&!Elements.Where(o=>o!=n).Any(o=>box.Conflicts(MapPlacement.Bounds(o,p=>sizes[p],footprints)));}
 public void Move(XElement n,int x,int y){if(!CanMove(n,x,y))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Placement invalide : limites ou chevauchement."));n.Element("Element")!.SetElementValue("Position",$"{x} {y}");changed.Add(n);}
 public void Remove(XElement n){if(!Editable(n))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Élément scénarisé protégé."));changed.Remove(n);n.Remove();UpdateCount();}
 public void Add(RegionFixedIsland island)
 {
  if(!Islands.Contains(island))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Île absente du mod."));
  if(Elements.Any(n=>n.Element("Element")?.Element("MapFilePath")?.Value==island.Path))
   throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Cette île est déjà placée en fixe."));

  var pool = island.Width == 768 ? Elements.FirstOrDefault(IsSharedSlot) : null;
  string position;
  if (pool != null) position = pool.Element("Element")!.Element("Position")!.Value;
  else
  {
   var place=MapPlacement.FindDistributed(Map,island.Width,Elements.Select(n=>MapPlacement.Bounds(n,p=>sizes[p],footprints)).ToList())
    ??throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Pas de place libre : retirez ou déplacez un emplacement."));
   position=$"{place.X} {place.Y}";
  }
  var node = FixedIslandElement(position, island.Path);
  if (pool == null) Map.Add(node);
  else { changed.Remove(pool); pool.ReplaceWith(node); }
  changed.Add(node);
  UpdateCount();
 }
 internal static XElement FixedIslandElement(string position, string path) =>
  new("TemplateElement", new XElement("Element", new XElement("Position",position), new XElement("MapFilePath",path),
   new XElement("Rotation90",0), new XElement("FertilityGuids"), new XElement("RandomizeFertilities",1), new XElement("MineSlotMapping"),
   new XElement("RandomIslandConfig",new XElement("value",new XElement("Type",new XElement("id","Normal")),new XElement("Difficulty",new XElement("id","Normal"))))));

 static bool IsSharedSlot(XElement node) => RegionalPlacement.Random(node) &&
  node.Element("Element")?.Element("IslandLabel")?.Value == IslandTemplatePools.SharedLabel &&
  node.Element("Element")?.Element("MapFilePath") == null &&
  (node.Element("Element")?.Element("Config")?.Element("Type")?.Element("id")?.Value is null or "Normal" or "0");

 public bool CanUseSharedPool(XElement node) => node.Parent == Map && Editable(node) &&
  Islands.Any(i=>i.Width==768 && i.Path==node.Element("Element")?.Element("MapFilePath")?.Value) && !Elements.Any(IsSharedSlot);

 public void UseSharedPool(XElement node)
 {
  if (!CanUseSharedPool(node)) throw new InvalidOperationException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Sélectionnez une île fixe de 768 pour rétablir le tirage."));
  var slot = RandomMapLayout.RandomIslandElement(node.Element("Element")!.Element("Position")!.Value,"Large",IslandTemplatePools.SharedLabel);
  changed.Remove(node);
  node.ReplaceWith(slot);
  changed.Add(slot);
 }
 void UpdateCount()=>Map.SetElementValue("ElementCount",Elements.Count());
 public void Validate(){UpdateCount();foreach(var n in changed){var xy=MapPlacement.Numbers(n.Element("Element")!.Element("Position")!.Value);if(!CanMove(n,xy[0],xy[1]))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Placement invalide : ")+Name(n));}}
}
public sealed record RegionalMapReview(Func<IReadOnlyList<string>,Task<IReadOnlySet<string>>> Select,Func<RegionalMapEdit,Task<XDocument>> Edit);
