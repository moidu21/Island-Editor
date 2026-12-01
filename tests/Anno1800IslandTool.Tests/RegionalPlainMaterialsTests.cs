using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Formats.Readers;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class RegionalPlainMaterialsTests
{
 [Theory]
 [InlineData("terra_01.xml")][InlineData("south_america_01.xml")][InlineData("arctic_01.xml")]
 public void FlatPlainsAndHighPlateausNeverExposeCliffLayers(string name)
 {
  Assert.True(new EmbeddedMaterialSetLibrary().TryRead(name,out var xml));
  var set=new MaterialSetReader().Read(name,xml);var o=TerrainTopologyProfile.Create(set).Options;
  o.WorldWidth=o.WorldHeight=128;Assert.True(o.GroundOnlyPlains);
  var rockIds=set.Materials.Where(m=>m.Type=="0"&&new[]{"mountain","rock","hill"}.Any(w=>(m.FileName??"").Contains(w))).Select(m=>m.Id).ToHashSet();
  foreach(float altitude in new[]{3f,5f,35f})foreach(int seed in new[]{1,2,125})
  {
   o.SurfaceSeed=seed;var map=new TerrainMaterialMap{Width=64,Height=64,MaterialIdBlockSize=2};TerrainMaterialMapCodec.EnsureExpectedArraySizes(map);
   var heights=new CoarseHeightMap{Width=33,Height=33,SampleEncoding=TerrainHeightSampleEncoding.WorldUnits,Samples=Enumerable.Repeat(altitude,1089).ToArray()};
   TerrainTopologyMaterialPainter.Apply(map,heights,o,out _);
   for(int y=0;y<64;y++)for(int x=0;x<64;x++)
   {
    var cell=map.GetCell(x,y);Assert.Contains(31,cell.AlphaWeights);
    for(int i=0;i<6;i++)if(rockIds.Contains(cell.MaterialIds[i]))Assert.Equal(0,cell.AlphaWeights[i]);
   }
   Assert.All(heights.Samples,h=>Assert.Equal(altitude,h));
  }
 }
 [Theory][InlineData("terra_01.xml")][InlineData("south_america_01.xml")][InlineData("arctic_01.xml")]
 public void SteepSlopesRetainRock(string name)
 {
  Assert.True(new EmbeddedMaterialSetLibrary().TryRead(name,out var xml));var o=TerrainTopologyProfile.Create(new MaterialSetReader().Read(name,xml)).Options;
  o.WorldWidth=o.WorldHeight=32;var map=new TerrainMaterialMap{Width=32,Height=32,MaterialIdBlockSize=2};TerrainMaterialMapCodec.EnsureExpectedArraySizes(map);
  var heights=new CoarseHeightMap{Width=33,Height=33,SampleEncoding=TerrainHeightSampleEncoding.WorldUnits,Samples=Enumerable.Range(0,1089).Select(i=>5f+2*(i%33)).ToArray()};
  TerrainTopologyMaterialPainter.Apply(map,heights,o,out _);var cell=map.GetCell(16,16);
  Assert.Contains(Enumerable.Range(0,6),i=>cell.MaterialIds[i]==o.SteepSlopeMaterialId&&cell.AlphaWeights[i]>20);
 }
 [Fact]public void EnbesaKeepsItsExistingSpecializedMixture()
 {
  Assert.True(new EmbeddedMaterialSetLibrary().TryRead("colony02_01.xml",out var xml));
  Assert.False(TerrainTopologyProfile.Create(new MaterialSetReader().Read("colony02_01.xml",xml)).Options.GroundOnlyPlains);
 }
}
