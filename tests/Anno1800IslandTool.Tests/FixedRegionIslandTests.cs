using System.Xml.Linq;
using System.Text.Json;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class FixedRegionIslandTests
{
 static readonly Dictionary<string,int> Empty=new();
 static CustomSessionSettings Settings()=>new(){RegionSize=3072,FixedIslands=[new(100,"Petite","data/test/small.a7m",192),new(200,"Grande","data/test/large.a7m",768)]};
 [Theory]
 [InlineData(192)] [InlineData(256)] [InlineData(384)] [InlineData(768)]
 public void ExplicitlyFixedIslandKeepsItsPathAndRandomResourcesAcrossSeeds(int width){
  var s=new CustomSessionSettings{RegionSize=3072};
  var island=new RegionFixedIsland(123,"Export","data/mod/export.a7m",width);
  string label=RandomMapLayout.SlotLabel(width);
  s.IslandPositions.Add(new(label+":0",48,48));
  CustomRegionLayout.EnsureExportedIslandFixed(s,island,label);
  CustomRegionLayout.EnsureExportedIslandFixed(s,island,label);
  Assert.Single(s.FixedIslands);
  foreach(int seed in new[]{1,42,903}){
   s.LayoutSeed=seed;
   var doc=CustomRegionLayout.Build(XDocument.Parse("<Root><MapTemplate><Size>3072 3072</Size><PlayableArea>0 0 3072 3072</PlayableArea></MapTemplate></Root>"),s,Empty,Empty);
   var e=doc.Descendants("Element").Single(e=>e.Element("MapFilePath")?.Value==island.Path);
   Assert.Equal("48 48",e.Element("Position")!.Value);
   Assert.Null(e.Parent!.Element("ElementType"));Assert.Null(e.Element("IslandLabel"));
   Assert.Equal("1",e.Element("RandomizeFertilities")!.Value);
   Assert.Empty(e.Element("MineSlotMapping")!.Elements());
  }
 }
 [Fact]public void FixedIslandsHaveExactPathsAndRandomResources(){var s=Settings();var doc=CustomRegionLayout.Build(XDocument.Parse("<Root><MapTemplate><Size>3072 3072</Size><PlayableArea>0 0 3072 3072</PlayableArea></MapTemplate></Root>"),s,Empty,Empty);foreach(var island in s.FixedIslands){var e=doc.Descendants("Element").Single(e=>e.Element("MapFilePath")?.Value==island.Path);Assert.Null(e.Parent!.Element("ElementType"));Assert.Equal("1",e.Element("RandomizeFertilities")!.Value);Assert.Empty(e.Element("FertilityGuids")!.Elements());Assert.Empty(e.Element("MineSlotMapping")!.Elements());Assert.Equal("Normal",e.Element("RandomIslandConfig")!.Element("value")!.Element("Type")!.Element("id")!.Value);}}
 [Fact]public void SavedFixedPositionsAndDefinitionsSurviveCopyAndJson(){var s=Settings();var slots=CustomRegionLayout.Plan(s,Empty,Empty);s.IslandPositions=slots.Select(p=>new RegionIslandPosition(p.Id,p.X,p.Y)).ToList();s.PreserveLayout=true;var restored=JsonSerializer.Deserialize<CustomSessionSettings>(JsonSerializer.Serialize(s))!;Assert.Equal(slots,CustomRegionLayout.Plan(restored,Empty,Empty));var copy=s.Copy();copy.FixedIslands.Clear();Assert.Equal(2,s.FixedIslands.Count);foreach(var island in s.FixedIslands)Assert.Equal(island.Width,slots.Single(p=>p.Id==island.SlotId).Width);}
 [Fact]public void DuplicateAndUnsafeDefinitionsAreRejected(){var s=Settings();s.FixedIslands.Add(s.FixedIslands[0]);Assert.Throws<InvalidDataException>(()=>CustomRegionLayout.Plan(s,Empty,Empty));s=Settings();s.FixedIslands[0]=s.FixedIslands[0] with{Path="data/../bad.a7m"};Assert.Throws<InvalidDataException>(()=>CustomRegionLayout.Plan(s,Empty,Empty));}
 [Fact]public void FixedIslandCannotOverlapOtherIsland(){var s=Settings();s.IslandPositions=[new("fixed:100:0",48,48),new("fixed:200:0",48,48)];Assert.Throws<InvalidDataException>(()=>CustomRegionLayout.Plan(s,Empty,Empty));}
 [Fact]public void RemovingFixedIslandRemovesItsNativeElement(){var s=Settings();s.FixedIslands.RemoveAt(0);var doc=CustomRegionLayout.Build(XDocument.Parse("<Root><MapTemplate><Size>3072 3072</Size><PlayableArea>0 0 3072 3072</PlayableArea></MapTemplate></Root>"),s,Empty,Empty);Assert.DoesNotContain(doc.Descendants("MapFilePath"),p=>p.Value=="data/test/small.a7m");}
}


