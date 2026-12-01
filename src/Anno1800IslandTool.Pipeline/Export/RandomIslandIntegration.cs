using Anno1800IslandTool.Core.Localization;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
namespace Anno1800IslandTool.Pipeline.Export;
public static class RandomIslandIntegration
{
 public const string AssetsPath="data/config/export/main/asset/assets.xml";
 public const string SettingsPath="_anno1800islandtool/random-island.json";
 public static readonly string[] Regions=["Moderate","Colony01","Africa","Arctic"];
 public static string DetectRegion(IslandProject p)
 {
  string? Map(string? value)=>value?.ToUpperInvariant() switch {"OW" or "MODERATE"=>"Moderate","NW" or "JUNGLE" or "COLONY01"=>"Colony01","EN" or "AFRICA" or "COLONY02"=>"Africa","AR" or "ARCTIC"=>"Arctic",_=>null};
  var resolved=Map(MaterialSetEnvironmentSynchronizer.ResolveCurrentBiome(p));
  if(resolved is not null)return resolved;
  resolved=Map(p.WorldMachineImport?.Biome)??Map(p.Metadata.RegionHint);
  if(resolved is not null)return resolved;
  var material=(p.Rd3d.MaterialSetFileName??p.EffectiveMaterialSetName??"").ToLowerInvariant();
  if(material.Contains("enbesa")||material.Contains("africa"))return "Africa";
  return "";
 }
 public static int ActiveSize(IslandProject p)
 {
  var a=p.Root.ActiveMapRect;
  return Math.Max(a.Right-a.Left,a.Bottom-a.Top);
 }
 public static string? Validate(RandomIslandSettings s,int size,int? terrainSize=null)
 {
  if(!s.Enabled)return null;
  if(s.CustomSession is not null && s.CustomSession.Validate(s.Guid) is string error)return error;
  if(s.Guid<=0)return "Saisissez un GUID numérique positif de votre plage réservée.";
  if(PassageMapPool.Reserved(s.Guid) || (s.CustomSession is {} session && (PassageMapPool.Reserved(session.Guid) || PassageMapPool.Reserved(session.Guid+1))))
   return TextCatalog.T("Ce GUID est réservé aux cartes partagées du Passage.");
  if(!Regions.Contains(s.Region))return "Sélectionnez la région de destination.";
  if(size<=0 || size>768)return "La zone active de cette île dépasse la limite de 768 ou est invalide.";
  if(s.CustomSession == null && s.Region == "Arctic" && size is > 272 and <= 384 &&
     terrainSize is > ArcticPassageExport.Footprint and not 768 && CanRegisterInPassage(s.SourceIslandAsset))
   return "Le terrain dépasse l’emprise réservée aux grandes îles du Passage.";
  if(s.CustomSession == null && s.SourceIslandAsset == null && (terrainSize ?? size) != 768 && size > 384)
   return "Pour une zone active de plus de 384 cases, choisissez une région personnalisée ou désactivez le tirage aléatoire.";
  return null;
 }
 // The size filter is native. Two DLCs use starter slots for a standard size.
 internal static void SetVanillaPool(XElement registration, string region, int activeSize)
 {
  var size = RandomMapLayout.SizeClass(activeSize);
  var (type, label) = (region, size) switch
  {
   ("Arctic", "Small") => ("Normal", "small"),
   ("Arctic", "Medium") => ("Starter", "starter_island"),
   ("Arctic", "Large") when activeSize <= 384 => ("Normal", ArcticPassageExport.Label),
   ("Africa", "Large") => ("Starter", "Afrika_Starter"),
   _ => ("Normal", (string?)null)
  };
  registration.SetElementValue("IslandRegion", region);
  registration.SetElementValue("IslandType", type);
  registration.SetElementValue("AllowedIslandTemplateLabel", label);
 }

 internal static bool IsEditorVanillaRegistration(XElement registration, string guid) =>
  registration.Element("IslandBaseName")?.Value == "custom_" + guid &&
  registration.Element("AllowedIslandTemplateLabel")?.Value is (null or "small" or "starter_island" or "Afrika_Starter" or ArcticPassageExport.Label) &&
  registration.Element("IslandType")?.Value is ("Normal" or "Starter");

 private const string ArcticResourceSets = "116937,116938,116939,116940,115977,116933,116935,116936,116927,116929,116930,116932";
 internal static XElement ExtendedSizePatch() =>
  new("ModOp", new XAttribute("Type","merge"), new XAttribute("GUID","2002538"), new XAttribute("Path","/Values/MapGenerator/IslandSizes/Large"), new XElement("MaxWidth",768), new XElement("MaxHeight",768));
 internal static XElement ArcticResourcePatch() =>
  new("ModOp", new XAttribute("Type","replace"), new XAttribute("GUID",ArcticResourceSets), new XAttribute("Path","/Values/ResourceSetCondition/AllowedIslandSize"), new XElement("AllowedIslandSize","Small;Medium;Large"));

 internal static bool IsPassageLarge(XElement registration) =>
  registration.Element("IslandRegion")?.Value == "Arctic" &&
  registration.Element("AllowedIslandTemplateLabel")?.Value == ArcticPassageExport.Label;

 public static bool CanRegisterInPassage(string? sourceAsset)
 {
  if (sourceAsset == null) return true;
  var values = XElement.Parse(sourceAsset).Element("Values");
  return values?.Element("RandomIsland") is {} island &&
   (IsPassageLarge(island) || IsEditorVanillaRegistration(island, values.Element("Standard")?.Element("GUID")?.Value));
 }

 internal static XElement PassageResourcePatch() =>
  new("ModOp", new XAttribute("Type","replace"), new XAttribute("GUID",ArcticResourceSets),
   new XAttribute("Path","/Values/ResourceSetCondition/AllowedIslandSize[.='Small']"), new XElement("AllowedIslandSize","Small;Large"));

 internal static void AddPassageResources(XElement root, XElement registration, int terrainSize)
 {
  if (!IsPassageLarge(registration)) return;
  if (terrainSize > ArcticPassageExport.Footprint)
   throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Le terrain dépasse l’emprise réservée aux grandes îles du Passage."));
  var op = PassageResourcePatch();
  if (!root.Elements("ModOp").Any(existing => XNode.DeepEquals(existing,op))) root.Add(op);
 }

 public static string Create(IslandProject p,string path,string name)
 {
  var settings=p.RandomIsland;
  var error=Validate(settings,ActiveSize(p),p.Root.MapSize);if(error is not null)throw new InvalidDataException(error);
  var root=new XElement("ModOps");
  if(settings.Enabled)
  {
   bool shared = IslandTemplatePools.UsesSharedPool(p.Root.MapSize, settings);
   if (p.Root.MapSize == 768 && settings.CustomSession != null)
    root.Add(ExtendedSizePatch());
   if(settings.CustomSession is null && settings.SourceIslandAsset is string sourceAsset){
    var preserved=XElement.Parse(sourceAsset);var values=preserved.Element("Values")!;
    string? originalGuid=values.Element("Standard")?.Element("GUID")?.Value;
    values.Element("Standard")!.SetElementValue("GUID",settings.Guid);
    var registration = values.Element("RandomIsland")!;
    registration.SetElementValue("FilePath",path);
    bool editorIsland = registration.Element("IslandBaseName")?.Value == "custom_" + originalGuid;
    if (shared) {
     registration.SetElementValue("AllowedIslandTemplateLabel", IslandTemplatePools.SharedLabel);
     registration.SetElementValue("IslandRegion", settings.Region);
    }
    else if (p.Root.MapSize != 768 && ActiveSize(p) <= 384 && IsEditorVanillaRegistration(registration,originalGuid))
     SetVanillaPool(registration,settings.Region,ActiveSize(p));
    if(editorIsland) registration.SetElementValue("IslandBaseName","custom_"+settings.Guid);
    AddPassageResources(root, registration, p.Root.MapSize);
    root.Add(new XElement("ModOp",new XAttribute("Type","add"),new XAttribute("Path","//Assets[Asset/Values/Standard/GUID='112140']"),preserved));
    return root.ToString();
   }
   var random=new XElement("RandomIsland",new XElement("FilePath",path),new XElement("IslandRegion",settings.Region),new XElement("IslandDifficulty","Normal;Hard"),new XElement("IslandType","Normal"),new XElement("IslandBaseName",$"custom_{settings.Guid}"));
   random.Add(new XElement("AvoidIslandMoving","1"));
   if (shared || settings.CustomSession != null)
   {
    var label = IslandTemplatePools.LayoutLabel(p.Root.MapSize, ActiveSize(p), settings.CustomSession);
    random.Add(new XElement("AllowedIslandTemplateLabel", IslandTemplatePools.NativeLabel(label, settings.CustomSession)));
   }
   else SetVanillaPool(random,settings.Region,ActiveSize(p));
   if(settings.CustomSession == null) AddPassageResources(root, random, p.Root.MapSize);
   if(settings.CustomSession != null && settings.Region=="Arctic")root.Add(ArcticResourcePatch());
   root.Add(new XElement("ModOp",new XAttribute("Type","add"),new XAttribute("Path","//Assets[Asset/Values/Standard/GUID='112140']"),new XElement("Asset",new XElement("Template","RandomIsland"),new XElement("Values",new XElement("Standard",new XElement("GUID",settings.Guid),new XElement("Name",name)),random))));
  }
  return root.ToString();
 }
}
