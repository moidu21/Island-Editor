using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class WorldMachineReliefTests
{
 [Theory][InlineData(0)][InlineData(1)][InlineData(2)][InlineData(3)][InlineData(4)]
 public void FiltersPreserveUnsignedSixteenBitsAndOrientation(int filter){ushort[] q=[0,2844,5000,10000,13448,65535,123,456,789];var r=WorldMachineRelief.Read(Png(q,3,filter));Assert.Equal(q,r.State.Samples);Assert.Equal(-20,r.Sample(0,0));Assert.InRange(r.Sample(1,.5),440.799f,440.801f);Assert.InRange(r.Sample(.5,0),-.004f,.004f);Assert.Equal((float)(789*460.8/65535-20),r.Sample(1,1));Assert.Equal((float)((q[0]+q[1]+q[3]+q[4])/4d*460.8/65535-20),r.Sample(.25,.25));}
 [Fact] public void InvalidDepthProfileAndDamagedDataAreRejected(){Assert.Throws<InvalidDataException>(()=>WorldMachineRelief.Read(Png([0,1,2,3],2,0,8)));Assert.Throws<InvalidDataException>(()=>WorldMachineRelief.Read(Png([0,1,2,3],2,0,16,true)));var bytes=Png([0,1,2,3],2,0);bytes[^1]^=1;Assert.Throws<InvalidDataException>(()=>WorldMachineRelief.Read(bytes));Assert.Throws<InvalidDataException>(()=>WorldMachineRelief.Read(bytes[..^12]));}
 [Theory][InlineData(192)][InlineData(320)][InlineData(384)][InlineData(768)]
 public void PhysicalSizeIsIndependentOfPixelResolution(int size){var r=WorldMachineRelief.Read(Png([0,100,200,300,400,500,600,700,800],3,0));var m=r.Mesh(size,2);Assert.Equal(size*32,m.Positions.Max(p=>p.X));Assert.Equal(size*32,m.Positions.Max(p=>p.Z));Assert.Equal(9,m.Positions.Length);Assert.Equal(r.Sample(1,1),m.Positions[^1].Y);var saved=JsonSerializer.Deserialize<WorldMachineReliefState>(JsonSerializer.Serialize(r.State))!;Assert.Equal(r.State.Samples,saved.Samples);Assert.Equal(r.Sample(.3,.7),new WorldMachineRelief(saved).Sample(.3,.7));}
 [Fact] public void LodFiltersHighFrequencyInsteadOfPickingEveryOtherPeak(){var q=Enumerable.Range(0,81).Select(i=>(ushort)(((i%9+i/9)%2==0)?12000:0)).ToArray();var r=WorldMachineRelief.Read(Png(q,9,0));var low=r.Level(3);Assert.Equal(5,low.State.Width);Assert.InRange(low.State.Samples[12],5999,6001);Assert.Same(low,r.Level(3));}
 [Fact] public void EditedCoastalMeshHeightSurvivesCollisionRegenerationAndStateReload(){var r=WorldMachineRelief.Read(Png([2844,2844,2844,2844],2,0));var state=JsonSerializer.Deserialize<WorldMachineImportState>(JsonSerializer.Serialize(new WorldMachineImportState{Size=192,Relief=r.State}))!;var project=new IslandProject{WorldMachineImport=state};project.Rd3d.GridWidth=project.Rd3d.GridHeight=192*32;var key=new TerrainPageKey(2,0,0);var c=new MeshCluster();foreach(var (x,z) in new[]{(0,0),(512,0),(0,512),(512,512)})c.Vertices.Add(new MeshVertex{Raw0=x,Raw2=z,Raw1=TerrainHeightEncoding.WorldHeightToMeshRaw(5)});c.Indices.AddRange([0,2,1,1,2,3]);project.MeshPages[key]=new MeshPage{Key=key,HasEditablePayload=true,Clusters={c}};var map=new CoarseHeightMap{Width=385,Height=385,Samples=new float[385*385],SampleEncoding=TerrainHeightSampleEncoding.GameDataRawUInt16};var result=new LocalTerrainDerivativeRegenerator().BuildMeshBackedCoarseHeightMap(project,map,2);Assert.InRange(TerrainHeightEncoding.GameDataRawToWorldHeight((int)result.Samples[8*385+8]),4.99f,5.01f);}
 [Fact] public void OptionalReliefIsValidatedAndSavedWithItsRawSource(){var folder=Path.Combine(Path.GetTempPath(),"relief-package-"+Guid.NewGuid());Directory.CreateDirectory(folder);try{var glb=Path.Combine(folder,"island.glb");File.WriteAllBytes(glb,WorldMachinePreparationTests.Raw(192));File.WriteAllBytes(Path.Combine(folder,"island_weights.png"),new WorldMachineImage(2,2,[17,42,30,255,20,110,125,255,17,42,30,255,40,130,85,255]).WriteRgb());var prepared=WorldMachinePreparation.PrepareIfNeeded(glb);Assert.Null(WorldMachinePackage.Read(prepared).Relief);var raw=Png([0,7111,2844,8000],2,0);File.WriteAllBytes(Path.Combine(folder,"island_relief.png"),raw);var package=WorldMachinePackage.Read(WorldMachinePreparation.PrepareIfNeeded(glb));Assert.NotNull(package.Relief);var project=new IslandProject();WorldMachineImport.SaveSource(project,package,new WorldMachineImportState{Size=192,Relief=package.Relief!.State});Assert.Equal(raw,project.GeneratedBinaryFileReplacements[WorldMachineImport.Root+"island_relief.png"]);var state=JsonSerializer.Deserialize<WorldMachineImportState>(project.GeneratedBinaryFileReplacements[WorldMachineImport.StatePath])!;Assert.Equal(package.Relief.State.Samples,state.Relief!.Samples);File.WriteAllBytes(Path.Combine(folder,"island_relief.png"),Png([2844,8000,0,7111],2,0));Assert.Throws<InvalidDataException>(()=>WorldMachinePreparation.PrepareIfNeeded(glb));}finally{Directory.Delete(folder,true);}}
 [Theory][InlineData(17)][InlineData(20)][InlineData(25)][InlineData(120)]
 public void ReliefGeometryAndLodsSubtractGlobalSeaLevelExactlyOnce(int sea)
 {
  ushort q=(ushort)Math.Round(50*65535/460.8);var r=WorldMachineRelief.Read(Png(Enumerable.Repeat(q,81).ToArray(),9,0),sea);
  Assert.InRange(r.Sample(.3,.7),50-sea-.004f,50-sea+.004f);
  for(int lod=2;lod<=8;lod++){
   Assert.Equal(-sea,r.Level(lod).State.SeaOffsetMetres);
   foreach(var v in r.Mesh(192,lod).Positions)Assert.InRange(v.Y,50-sea-.004f,50-sea+.004f);
  }
  var saved=JsonSerializer.Deserialize<WorldMachineReliefState>(JsonSerializer.Serialize(r.State))!;
  Assert.Equal(r.Sample(.3,.7),new WorldMachineRelief(saved).Sample(.3,.7));
 }
 [Fact] public void PackageValidatesReliefAgainstAbsoluteGlbAtSea25()
 {
  var root=Path.Combine(Path.GetTempPath(),"wm-relief-sea-"+Guid.NewGuid());Directory.CreateDirectory(root);
  try{
   var glb=Path.Combine(root,"island.glb");File.WriteAllBytes(glb,WorldMachinePreparationTests.Raw(192));
   File.WriteAllBytes(Path.Combine(root,"island_weights.png"),WorldMachinePixelMetadataTests.Image(0,192,25).WriteRgb());
   File.WriteAllBytes(Path.Combine(root,"island_relief.png"),Png([0,7111,2844,8000],2,0));
   var package=WorldMachinePackage.Read(WorldMachinePreparation.PrepareIfNeeded(glb));
   Assert.Equal(-25,package.Relief!.State.SeaOffsetMetres);
   Assert.True(new WorldMachineSampler(package).Sample(192,0,out _,out _,out float height));Assert.InRange(height,24.99f,25.01f);
  }finally{Directory.Delete(root,true);}
 }
 [Fact] public void ReimportSamePathAndTimestampsReadsNewReliefAndWeights()
 {
  var folder=Path.Combine(Path.GetTempPath(),"relief-fresh-"+Guid.NewGuid());Directory.CreateDirectory(folder);
  try{
   var glb=Path.Combine(folder,"island.glb");File.WriteAllBytes(glb,WorldMachinePreparationTests.Raw(192));
   var weights=Path.Combine(folder,"island_weights.png");File.WriteAllBytes(weights,WorldMachinePixelMetadataTests.Image(0,192,20).WriteRgb());
   ushort[] q=[0,3556,7111,1422,4489,7556,2844,5422,8000];var path=Path.Combine(folder,"island_relief.png");File.WriteAllBytes(path,Png(q,3,0));var stamp=File.GetLastWriteTimeUtc(path);
   var first=WorldMachinePackage.Read(WorldMachinePreparation.PrepareIfNeeded(glb));var cached=WorldMachineRelief.FromState(first.Relief!.State);_=cached.Level(3);
   q[4]+=1000;var fresh=Png(q,3,0);File.WriteAllBytes(path,fresh);File.SetLastWriteTimeUtc(path,stamp);
   File.WriteAllBytes(weights,WorldMachinePixelMetadataTests.Image(0,192,25).WriteRgb());
   var second=WorldMachinePackage.Read(WorldMachinePreparation.PrepareIfNeeded(glb));Assert.Equal(fresh,second.Files["island_relief.png"]);Assert.Equal(25,second.SeaLevel);Assert.Equal(q,second.Relief!.State.Samples);
   Assert.NotSame(cached,WorldMachineRelief.FromState(second.Relief.State));Assert.Equal(4489,first.Relief.State.Samples[4]);
   Assert.InRange(second.Relief.Sample(.5,.5)-first.Relief.Sample(.5,.5),(float)(1000*460.8/65535-5)-.001f,(float)(1000*460.8/65535-5)+.001f);
  }finally{Directory.Delete(folder,true);}
 }
 [Theory][InlineData(-6)][InlineData(5)]
 public void EditedReliefDeltaSurvivesRegenerationWithDetailedSourceAndReload(float edit)
 {
  var relief=WorldMachineRelief.Read(Png([5000,5500,5000,5500,8000,5500,5000,5500,5000],3,0));var state=JsonSerializer.Deserialize<WorldMachineImportState>(JsonSerializer.Serialize(new WorldMachineImportState{Size=192,Relief=relief.State}))!;
  var project=new IslandProject{WorldMachineImport=state};project.Rd3d.GridWidth=project.Rd3d.GridHeight=192*32;var mesh=relief.Mesh(192,2);var cluster=new MeshCluster();
  foreach(var vertex in mesh.Positions)cluster.Vertices.Add(new MeshVertex{Raw0=(int)vertex.X,Raw2=(int)vertex.Z,Raw1=TerrainHeightEncoding.WorldHeightToMeshRaw(vertex.Y+edit)});
  foreach(var t in mesh.Triangles)cluster.Indices.AddRange([t.A,t.B,t.C]);var key=new TerrainPageKey(2,0,0);project.MeshPages[key]=new MeshPage{Key=key,HasEditablePayload=true,Clusters={cluster}};
  var map=new CoarseHeightMap{Width=385,Height=385,Samples=new float[385*385],SampleEncoding=TerrainHeightSampleEncoding.GameDataRawUInt16};var result=new LocalTerrainDerivativeRegenerator().BuildMeshBackedCoarseHeightMap(project,map,2);
  foreach(var (x,y) in new[]{(96,96),(192,192),(288,192)})Assert.InRange(TerrainHeightEncoding.GameDataRawToWorldHeight((int)result.Samples[y*385+x])-relief.Sample(x/384d,y/384d),edit-.01f,edit+.01f);
  Assert.Equal(relief.State.Samples,project.WorldMachineImport.Relief!.Samples);
 }
 internal static byte[] Png(ushort[] q,int n,int filter,int depth=16,bool gamma=false){using var output=new MemoryStream();output.Write(new byte[]{137,80,78,71,13,10,26,10});void Chunk(string tag,byte[] data){var t=System.Text.Encoding.ASCII.GetBytes(tag);var length=new byte[4];BinaryPrimitives.WriteInt32BigEndian(length,data.Length);output.Write(length);output.Write(t);output.Write(data);uint crc=0xffffffff;foreach(var b in t.Concat(data)){crc^=b;for(int k=0;k<8;k++)crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0);}BinaryPrimitives.WriteUInt32BigEndian(length,crc^0xffffffff);output.Write(length);}var hdr=new byte[13];BinaryPrimitives.WriteInt32BigEndian(hdr,n);BinaryPrimitives.WriteInt32BigEndian(hdr.AsSpan(4),n);hdr[8]=(byte)depth;Chunk("IHDR",hdr);if(gamma)Chunk("gAMA",new byte[4]);using var compressed=new MemoryStream();using(var z=new ZLibStream(compressed,CompressionLevel.Optimal,true)){var prev=new byte[n*2];for(int y=0;y<n;y++){var row=new byte[n*2];for(int x=0;x<n;x++)BinaryPrimitives.WriteUInt16BigEndian(row.AsSpan(x*2),q[y*n+x]);z.WriteByte((byte)filter);for(int i=0;i<row.Length;i++){int a=i>=2?row[i-2]:0,b=prev[i],c=i>=2?prev[i-2]:0;int p=a+b-c,pa=Math.Abs(p-a),pb=Math.Abs(p-b),pc=Math.Abs(p-c);int predictor=filter switch{1=>a,2=>b,3=>(a+b)/2,4=>pa<=pb&&pa<=pc?a:pb<=pc?b:c,_=>0};z.WriteByte(unchecked((byte)(row[i]-predictor)));}prev=row;}}Chunk("IDAT",compressed.ToArray());Chunk("IEND",[]);return output.ToArray();}
}


