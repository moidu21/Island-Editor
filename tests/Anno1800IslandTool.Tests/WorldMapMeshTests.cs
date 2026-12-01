using System.Numerics;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class WorldMapMeshTests
{
 [Fact] public void ReadsAllMeshEntriesAndOffsetsIndicesAndMaterials()
 {
  var bytes=new byte[900];void I(int at,int value)=>BitConverter.GetBytes(value).CopyTo(bytes,at);void F(int at,float value)=>BitConverter.GetBytes(value).CopyTo(bytes,at);
  void Block(int at,int count,int stride){I(at-8,count);I(at-4,stride);}
  bytes[0]=82;bytes[1]=68;bytes[2]=77;bytes[3]=1;I(32,88);Block(88,2,24);
  I(200,224);Block(224,2,16);I(224,0);I(228,7);I(236,3);I(240,4);I(244,7);I(252,2);
  for(int n=0;n<2;n++){
   int meta=88+n*24,vertex=300+n*250,index=380+n*250,part=420+n*250;
   I(meta+4,200);I(meta+12,vertex);I(meta+16,index);I(meta+20,part);Block(vertex,3,20);Block(index,3,2);Block(part,1,28);
   F(vertex,n*10);F(vertex+20,n*10+1);F(vertex+40,n*10);F(vertex+48,1);
   BitConverter.GetBytes((ushort)1).CopyTo(bytes,index+2);BitConverter.GetBytes((ushort)2).CopyTo(bytes,index+4);I(part,0);I(part+4,3);I(part+8,n);
  }
  var mesh=PreviewRdmReader.ReadAll(bytes);Assert.Equal(6,mesh.Positions.Length);Assert.Equal(new[]{0,1,2,3,4,5},mesh.Indices);Assert.Equal(new PreviewRdmPart(3,3,1),mesh.Parts[1]);Assert.Equal(10,mesh.Positions[3].X);
 }
}
