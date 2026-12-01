using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Formats.Readers;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class RegionalGroundGasTests
{
 static MaterialSetDefinition Set(string name){Assert.True(new EmbeddedMaterialSetLibrary().TryRead(name,out var text));return new MaterialSetReader().Read(name,text);}
 static TerrainMaterialMap Map(){var m=new TerrainMaterialMap{Width=256,Height=256,MaterialIdBlockSize=2};TerrainMaterialMapCodec.EnsureExpectedArraySizes(m);return m;}
 static int Weight(TerrainMaterialCell c,int id)=>c.MaterialIds.Select((v,i)=>v==id?c.AlphaWeights[i]:0).Max();
 [Theory][InlineData("terra_01.xml",5f)][InlineData("south_america_01.xml",5f)][InlineData("arctic_01.xml",5f)][InlineData("arctic_01.xml",35f)]
 public void RegionalPatternsAreSeededOpaqueAndRepeatable(string name,float elevation)
 {
  var set=Set(name);var o=TerrainTopologyProfile.Create(set).Options;o.WorldWidth=o.WorldHeight=256;o.SurfaceSeed=125;
  var h=new CoarseHeightMap{Width=33,Height=33,SampleEncoding=TerrainHeightSampleEncoding.WorldUnits,Samples=Enumerable.Repeat(elevation,1089).ToArray()};
  var a=Map();var b=Map();TerrainTopologyMaterialPainter.Apply(a,h,o,out _);TerrainTopologyMaterialPainter.Apply(b,h,o,out _);
  Assert.Equal(a.PackedMaterialIds,b.PackedMaterialIds);Assert.Equal(a.PackedMaterialAlphas,b.PackedMaterialAlphas);
  int patches=0;for(int y=0;y<256;y++)for(int x=0;x<256;x++){
   var c=a.GetCell(x,y);Assert.Contains(31,c.AlphaWeights);Assert.All(c.MaterialIds,id=>Assert.Contains(set.Materials,m=>m.Type=="0"&&m.Id==id));
   if(o.BareSoilMaterialId is int soil && Weight(c,soil)==31&&Weight(c,o.FlatMaterialId)==0)patches++;
   if(o.SnowPatchMaterialId is int snow && Weight(c,snow)==31&&Weight(c,o.FlatMaterialId)==0)patches++;
  }Assert.True(patches>20,$"No broad patches: {name} {patches}");
  o.SurfaceSeed++;TerrainTopologyMaterialPainter.Apply(b,h,o,out _);Assert.False(a.PackedMaterialAlphas.SequenceEqual(b.PackedMaterialAlphas));
  o.SurfaceSeed--;TerrainTopologyMaterialPainter.Apply(b,h,o,out _);Assert.Equal(a.PackedMaterialAlphas,b.PackedMaterialAlphas);Assert.All(h.Samples,v=>Assert.Equal(elevation,v));
 }
 static IslandProject Project(string biome="AR"){
  var p=new IslandProject();p.Metadata.RegionHint=biome;p.Root.MapSize=64;
  p.GameData.TerrainHeightMap=new(){Width=65,Height=65,SampleEncoding=TerrainHeightSampleEncoding.WorldUnits,Samples=Enumerable.Repeat(5f,4225).ToArray()};
  p.RawContent.RootText="<Content><MapSize>64 64</MapSize><ObjectMetaInfo><SlotObjects/></ObjectMetaInfo></Content>";
  p.RawContent.GameDataText="<GameSessionManager><AreaObjectManager><GameObject><objects/></GameObject></AreaObjectManager></GameSessionManager>";return p;
 }
 [Fact]public void GasIsAConcreteNativeResourceAndCanBeMovedAndDeleted(){
  var p=Project();var ids=DepositSlotService.Add(p,new[]{new DepositPlacement(DepositKind.Gas,new(12.5f,99,12.5f)),new DepositPlacement(DepositKind.Gas,new(18.5f,99,18.5f))});
  Assert.Equal(2,ids.Count);Assert.All(new IslandRootReader().Read(p.RawContent.RootText!).SlotObjects,s=>Assert.Equal("112691",s.ObjectGuid));
  var doc=XDocument.Parse(p.RawContent.GameDataText!);Assert.Equal(2,doc.Descendants("guid").Count(e=>e.Value=="112691"));
  var slot=p.Root.SlotObjects[0];Assert.True(ResourceElementEditing.CanEdit(p,slot));ResourceElementEditing.Change(p,slot,24.5f,24.5f,0,false);
  Assert.Equal(24.5f,new IslandRootReader().Read(p.RawContent.RootText!).SlotObjects.First(s=>s.ObjectId==ids[0]).Position.X);
  ResourceElementEditing.Change(p,slot,0,0,0,true);Assert.Single(p.Root.SlotObjects);Assert.DoesNotContain(ids[0].ToString(),p.RawContent.GameDataText!);
 }
 [Theory][InlineData("OW")][InlineData("NW")][InlineData("EN")]
 public void GasRefusesNonArcticWithoutPartialModification(string biome){var p=Project(biome);var before=p.RawContent.GameDataText;Assert.Throws<ArgumentException>(()=>DepositSlotService.Add(p,new[]{new DepositPlacement(DepositKind.Clay,new(10,5,10)),new DepositPlacement(DepositKind.Gas,new(20,5,20))}));Assert.Equal(before,p.RawContent.GameDataText);Assert.Empty(p.Root.SlotObjects);}
 [Fact]public void GasRefusesSeaAndDuplicates(){var p=Project();var gas=new DepositPlacement(DepositKind.Gas,new(10,5,10));Array.Fill(p.GameData.TerrainHeightMap.Samples,-2f);Assert.Throws<ArgumentException>(()=>DepositSlotService.Add(p,new[]{gas}));Array.Fill(p.GameData.TerrainHeightMap.Samples,5f);DepositSlotService.Add(p,new[]{gas});Assert.Throws<ArgumentException>(()=>DepositSlotService.Add(p,new[]{gas}));Assert.Single(p.Root.SlotObjects);}
}
