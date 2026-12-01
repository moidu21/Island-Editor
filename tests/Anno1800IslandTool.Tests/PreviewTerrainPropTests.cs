using System.Numerics;
using Anno1800IslandTool.Pipeline.Services;
using Anno1800IslandTool.Formats.Readers;
using Anno1800IslandTool.Core.Terrain;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class PreviewTerrainPropTests
{
 [Fact]public void TerrainTextureIsReadOnlyWhenEnabled()
 {
  string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());Directory.CreateDirectory(root);
  try{
   File.WriteAllBytes(Path.Combine(root,"mesh.rdm"),new byte[1]);File.WriteAllBytes(Path.Combine(root,"ground_0.dds"),new byte[1]);
   string Config(int enabled)=>$"<Prop><MeshFileName>data/mesh.rdm</MeshFileName><Materials><Material><ENABLE_TERRAIN_MATERIAL>{enabled}</ENABLE_TERRAIN_MATERIAL><cPropTerrainDiffuseTex>data/ground.psd</cPropTerrainDiffuseTex><cTerrainTexRepetition>8</cTerrainTexRepetition></Material></Materials></Prop>";
   File.WriteAllText(Path.Combine(root,"rock.prp"),Config(1));var p=Assert.Single(PreviewSceneReader.Model(root,"data/rock.prp",default));Assert.EndsWith("ground_0.dds",p.TerrainDiffuse);Assert.Equal(8,p.TerrainRepetition);
   File.WriteAllText(Path.Combine(root,"rock.prp"),Config(0));Assert.Null(Assert.Single(PreviewSceneReader.Model(root,"data/rock.prp",default)).TerrainDiffuse);
  }finally{Directory.Delete(root,true);}
 }
 [Fact]public void BakingUsesTerrainAlbedoAndPreservesOriginalMesh()
 {
  var mesh=new PreviewRdmMesh(new[]{Vector3.Zero,Vector3.UnitX,Vector3.UnitZ},Enumerable.Repeat(Vector3.UnitY,3).ToArray(),new Vector2[3],new[]{0,1,2},new[]{new PreviewRdmPart(0,3,0)});
  var baked=PreviewTerrainPropBaker.Bake(mesh,0,new(1,1,new byte[]{100,80,60,0},4),4);
  Assert.Equal(mesh.Positions,baked.Mesh.Positions);Assert.All(mesh.Uvs,uv=>Assert.Equal(Vector2.Zero,uv));
  for(int i=0;i<baked.Texture.Rgba.Length;i+=4){Assert.Equal(100,baked.Texture.Rgba[i]);Assert.Equal(80,baked.Texture.Rgba[i+1]);Assert.Equal(60,baked.Texture.Rgba[i+2]);Assert.Equal(255,baked.Texture.Rgba[i+3]);}
 }
 [Fact]public void TropicalClearingsUseSandAndBrownMud()
 {
  Assert.True(new EmbeddedMaterialSetLibrary().TryRead("south_america_01.xml",out var xml));var set=new MaterialSetReader().Read("south_america_01.xml",xml);
  var o=TerrainTopologyProfile.Create(set).Options;Assert.True(o.GroundOnlyPlains);
  Assert.EndsWith("s_beach_06.xml",set.Materials.Single(m=>m.Type=="0"&&m.Id==o.BareSoilMaterialId).FileName);
  Assert.EndsWith("b_mud_04.xml",set.Materials.Single(m=>m.Type=="0"&&m.Id==o.MudMaterialId).FileName);
  o.WorldWidth=o.WorldHeight=768;
  var map=new TerrainMaterialMap{Width=256,Height=256,MaterialIdBlockSize=2};TerrainMaterialMapCodec.EnsureExpectedArraySizes(map);
  var h=new CoarseHeightMap{Width=33,Height=33,SampleEncoding=TerrainHeightSampleEncoding.WorldUnits,Samples=Enumerable.Repeat(5f,1089).ToArray()};
  TerrainTopologyMaterialPainter.Apply(map,h,o,out _);
  int sand=0,mud=0;
  for(int y=0;y<256;y++)for(int x=0;x<256;x++)
  {
   var c=map.GetCell(x,y);int Weight(int id)=>c.MaterialIds.Select((v,i)=>v==id?c.AlphaWeights[i]:0).Max();
   Assert.Equal(31,Weight(o.OpaqueBaseMaterialId.Value));
   if(Weight(o.FlatMaterialId)<4){if(Weight(o.MudMaterialId.Value)>27)mud++;if(Weight(o.MudMaterialId.Value)<4)sand++;}
  }
  Assert.True(sand>100,$"Sand cells: {sand}");Assert.True(mud>100,$"Mud cells: {mud}");
  var original=map.PackedMaterialAlphas.ToArray();TerrainTopologyMaterialPainter.Apply(map,h,o,out _);Assert.Equal(original,map.PackedMaterialAlphas);
  o.SurfaceSeed++;TerrainTopologyMaterialPainter.Apply(map,h,o,out _);Assert.False(original.SequenceEqual(map.PackedMaterialAlphas));
 }
 [Theory][InlineData(1e-8f)][InlineData(-1e-8f)]
 public void TextureSeamsAtTinySignedCoordinatesStayInBounds(float epsilon)
 {
  var points=new[]{new Vector3(epsilon,epsilon,epsilon),new Vector3(1,epsilon,epsilon),new Vector3(epsilon,epsilon,1)};
  var mesh=new PreviewRdmMesh(points,Enumerable.Repeat(Vector3.UnitY,3).ToArray(),new Vector2[3],new[]{0,1,2},new[]{new PreviewRdmPart(0,3,0)});
  var pixels=Enumerable.Range(0,16).SelectMany(_=>new byte[]{100,80,60,255}).ToArray();
  var baked=PreviewTerrainPropBaker.Bake(mesh,0,new(4,4,pixels,4),4);
  for(int n=0;n<baked.Texture.Rgba.Length;n+=4){Assert.Equal(100,baked.Texture.Rgba[n]);Assert.Equal(80,baked.Texture.Rgba[n+1]);Assert.Equal(60,baked.Texture.Rgba[n+2]);}
 }
}
