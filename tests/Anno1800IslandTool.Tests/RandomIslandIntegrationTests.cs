using System.Xml.Linq;
using System.Text.Json;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Export;
using Xunit;
using Anno1800IslandTool.Pipeline.Services;
namespace Anno1800IslandTool.Tests;
public class RandomIslandIntegrationTests
{
 [Theory][InlineData("Moderate")][InlineData("Colony01")][InlineData("Africa")][InlineData("Arctic")]
 public void GeneratesValidRegionSpecificRandomAsset(string region)
 {
  var p=new IslandProject{AuthorName="Author",RandomIsland=new(){Enabled=true,Guid=1500000000,Region=region}};p.Root.MapSize=192;p.Root.ActiveMapRect=new(0,0,192,192);p.Metadata.IslandInternalName="Island";
  var files=IslandIntegrationTemplates.Create(p);var doc=XElement.Parse(files[RandomIslandIntegration.AssetsPath]);var asset=doc.Descendants("Asset").Single();
  Assert.Equal("RandomIsland",asset.Element("Template")!.Value);Assert.Equal("1500000000",asset.Descendants("GUID").Single().Value);
  var random=asset.Element("Values")!.Element("RandomIsland")!;
  Assert.Equal(region,random.Element("IslandRegion")!.Value);Assert.Equal("Normal",random.Element("IslandType")!.Value);Assert.Equal("Normal;Hard",random.Element("IslandDifficulty")!.Value);
  Assert.Equal("data/sessions/islands/Author/island/island.a7m",random.Element("FilePath")!.Value);
  Assert.Equal(region=="Arctic"?"small":null,random.Element("AllowedIslandTemplateLabel")?.Value);
  Assert.DoesNotContain(doc.Elements(),e=>e.Attribute("GUID")?.Value=="2002538");
  Assert.Null(random.Element("AllowedGameType"));Assert.Null(random.Element("ThirdPartyParticipant"));
  var restored=JsonSerializer.Deserialize<RandomIslandSettings>(files[RandomIslandIntegration.SettingsPath])!;Assert.Equal(region,restored.Region);Assert.Equal(p.RandomIsland.Guid,restored.Guid);Assert.True(restored.Enabled);
  Assert.Contains("<Template>Island</Template>",files["addtoasset.xml"]);
 }
 [Theory]
 [InlineData(192)] [InlineData(272)] [InlineData(384)]
 public void StandardIslandsUseNativeBiomeSlotsWithoutMapPatches(int activeSize)
 {
  foreach (var region in RandomIslandIntegration.Regions)
  {
   var p = new IslandProject { RandomIsland = new() { Enabled=true,Guid=1500000000,Region=region } };
   p.Root.MapSize = 384;
   p.Root.ActiveMapRect = new(0,0,activeSize,activeSize);
   var xml = XElement.Parse(RandomIslandIntegration.Create(p,"data/island.a7m","Island"));
   bool passage = region == "Arctic" && activeSize == 384;
   Assert.Equal(passage ? 2 : 1,xml.Elements().Count());
   if (passage) Assert.Equal("Small;Large",xml.Descendants("AllowedIslandSize").Single().Value);
   var op = Assert.Single(xml.Elements().Where(e => e.Attribute("Type")?.Value == "add"));
   Assert.Equal("add",op.Attribute("Type")!.Value);
   var asset = Assert.Single(op.Descendants("RandomIsland"));
   Assert.Equal(region,asset.Element("IslandRegion")!.Value);
   var expected = (region,activeSize) switch
   {
    ("Arctic",192) => ("Normal","small"),
    ("Arctic",272) => ("Starter","starter_island"),
    ("Arctic",384) => ("Normal",ArcticPassageExport.Label),
    ("Africa",384) => ("Starter","Afrika_Starter"),
    _ => ("Normal",(string?)null)
   };
   Assert.Equal(expected.Item1,asset.Element("IslandType")!.Value);
   Assert.Equal(expected.Item2,asset.Element("AllowedIslandTemplateLabel")?.Value);
  }
 }
 [Theory][InlineData("terra_01.xml","Moderate")][InlineData("south_america_01.xml","Colony01")][InlineData("colony02_01.xml","Africa")][InlineData("enbesa_01.xml","Africa")][InlineData("arctic_01.xml","Arctic")]
 public void DetectsBiome(string material,string region){var p=new IslandProject{EffectiveMaterialSetName=material};Assert.Equal(region,RandomIslandIntegration.DetectRegion(p));}
 [Fact] public void UnknownBiomeIsNotSilentlyAssigned(){Assert.Equal("",RandomIslandIntegration.DetectRegion(new IslandProject { EffectiveMaterialSetName="custom_unknown.xml" }));}
 [Theory][InlineData(0)][InlineData(-1)][InlineData(769)][InlineData(2040)]
 public void RejectsUnsupportedStandardPoolSize(int size){Assert.NotNull(RandomIslandIntegration.Validate(new(){Enabled=true,Guid=1234567,Region="Moderate"},size));}
 [Theory][InlineData(192)][InlineData(272)][InlineData(384)][InlineData(768)]
 public void AcceptsStandardSizes(int size){Assert.Null(RandomIslandIntegration.Validate(new(){Enabled=true,Guid=1234567,Region="Moderate"},size));}
 [Fact] public void RejectsMissingGuidAndRegion(){Assert.NotNull(RandomIslandIntegration.Validate(new(){Enabled=true,Region="Moderate"},192));Assert.NotNull(RandomIslandIntegration.Validate(new(){Enabled=true,Guid=1234567,Region="Invalid"},192));}
 [Fact] public void DisablingRemovesGeneratedRegistration(){var p=new IslandProject();p.Root.MapSize=768;Assert.Empty(XElement.Parse(RandomIslandIntegration.Create(p,"some/path.a7m","Island")).Elements());}
 [Theory][InlineData("terra_01.xml","Moderate")][InlineData("south_america_01.xml","Colony01")][InlineData("colony02_01.xml","Africa")][InlineData("arctic_01.xml","Arctic")]
 public void AutomaticRegionFollowsChangedBiomeInsteadOfSavedExportRegion(string material,string expected)
 {
  var p=new IslandProject{EffectiveMaterialSetName=material,RandomIsland=new(){Configured=true,Enabled=true,Guid=1234567,Region="Obsolete"}};
  Assert.Equal(expected,RandomIslandIntegration.DetectRegion(p));
 }
 [Fact] public void UnknownBiomeDoesNotReusePreviouslySavedRegion()
 {
  var p=new IslandProject{EffectiveMaterialSetName="custom_unknown.xml",RandomIsland=new(){Configured=true,Region="Moderate"}};
  Assert.Equal("",RandomIslandIntegration.DetectRegion(p));
 }
 [Theory]
 [InlineData(1,"Small","islandtool_small")]
 [InlineData(191,"Small","islandtool_small")]
 [InlineData(192,"Small","islandtool_small")]
 [InlineData(193,"Medium","islandtool_medium")]
 [InlineData(271,"Medium","islandtool_medium")]
 [InlineData(272,"Medium","islandtool_medium")]
 [InlineData(273,"Large","islandtool_large")]
 [InlineData(384,"Large","islandtool_large")]
 [InlineData(385,"Large","islandtool_extended")]
 [InlineData(768,"Large","islandtool_extended")]
 public void WorldMachineExportAssetAndMapAgreeAtEveryPoolBoundary(int extent,string category,string label)
 {
  foreach(string region in RandomIslandIntegration.Regions)
  foreach(bool vertical in new[]{false,true})
  {
   var p=new IslandProject{WorldMachineImport=new(){Size=768},RandomIsland=new(){Enabled=true,Guid=1500000000,Region=region}};
   p.Root.MapSize=768;p.Root.ActiveMapRect=new(0,0,vertical?1:extent,vertical?extent:1);
   int size=RandomIslandIntegration.ActiveSize(p);
   var asset=XElement.Parse(RandomIslandIntegration.Create(p,"data/island.a7m","WorldMachine"));
   Assert.Equal(label,RandomMapLayout.SlotLabel(size));
   Assert.Equal(category,RandomMapLayout.SizeClass(size));
   Assert.Equal(IslandTemplatePools.SharedLabel,asset.Descendants("AllowedIslandTemplateLabel").Single().Value);
   var map=new XDocument(new XElement("Content",new XElement("MapTemplate",new XElement("Size","2048 2048"),new XElement("PlayableArea","0 0 2048 2048"),new XElement("ElementCount",0))));
   var result=RandomMapLayout.Adapt(map,IslandTemplatePools.SlotSize(p.Root.MapSize,size),_=>0,slotFootprints:new Dictionary<string,int>{{IslandTemplatePools.SharedLabel,192}});
   var added=result.Document.Descendants("TemplateElement").Single().Element("Element")!;
   Assert.Equal("Large",added.Element("Size")!.Value);Assert.Equal(IslandTemplatePools.SharedLabel,added.Element("IslandLabel")!.Value);
   Assert.Equal(768,result.Footprint); // Classification must not shrink the terrain reserved on the world map.
  }
 }
 [Theory][InlineData(24,"islandtool_small")][InlineData(25,"islandtool_medium")][InlineData(34,"islandtool_medium")][InlineData(35,"islandtool_large")][InlineData(48,"islandtool_large")][InlineData(49,"islandtool_extended")]
 public void Imported768FootprintsShareThePoolAcrossEveryActiveSize(int cells,string label)
 {
  var p=new IslandProject{WorldMachineImport=new(){Size=768},RandomIsland=new(){Enabled=true,Guid=1500000000,Region="Colony01"}};
  p.Root.MapSize=768;p.Root.ActiveMapGrid=new(96,96);
  var mask=new bool[96*96];for(int y=10;y<10+cells;y++)for(int x=10;x<10+cells;x++)mask[y*96+x]=true;
  Anno1800IslandTool.Pipeline.Services.WorldMachineFootprint.Apply(p,mask);
  Assert.Equal(cells*8,RandomIslandIntegration.ActiveSize(p));
  Assert.Equal(label,RandomMapLayout.SlotLabel(cells*8));
  Assert.Equal(IslandTemplatePools.SharedLabel,XElement.Parse(RandomIslandIntegration.Create(p,"data/island.a7m","WorldMachine")).Descendants("AllowedIslandTemplateLabel").Single().Value);
 }
}
