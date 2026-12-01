using System.Buffers.Binary;
using System.Xml.Linq;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class RandomMapWorldResizeTests
{
 private static string H(int n)=>Convert.ToHexString(BitConverter.GetBytes(n));
 [Fact] public void ExpansionPreservesScenarioObjectsGridCellsAndSpawnCoordinates()
 {
  const int old=64,next=128;var heights=new byte[(old*2+1)*(old*2+1)*2];for(int i=0;i<heights.Length;i+=2){heights[i]=1;heights[i+1]=246;}
  heights[(10*129+8)*2]=100;
  var fog=new byte[old*old/8];fog[7*8+2]=1;
  var area=new byte[old*old*2];for(int i=0;i<area.Length;i+=2)area[i]=1;area[(9*old+4)*2]=3;
  var doc=new XDocument(new XElement("Content",new XElement("GameSessionManager",
   new XElement("SessionSettings",new XElement("PlayableArea",H(0)+H(0)+H(old)+H(old)),new XElement("EditorSessionGUID",H(123))),
   new XElement("TerrainManager",new XElement("WorldSize",H(old)+H(old)),new XElement("HeightMap",new XElement("Width",H(129)),new XElement("Height",H(129)),new XElement("HeightMap",Convert.ToHexString(heights)))),
   new XElement("WorldManager",new XElement("FogOfWarGrid",new XElement("x",H(old)),new XElement("y",H(old)),new XElement("bits",Convert.ToHexString(fog)))),
   new XElement("AreaIDs",new XElement("x",H(old)),new XElement("y",H(old)),new XElement("val",Convert.ToHexString(area))),
   new XElement("GameObjectManager",new XElement("ScenarioObject","keep")),new XElement("AreaManagerData",new XElement("Data","unchanged")),
   new XElement("SpawnAreaPoints",new XElement("None","01"),new XElement("None",new XElement("m_XSize",H(old)),new XElement("m_YSize",H(old)),new XElement("m_AreaPointGrid",new XElement("None",H(1)),new XElement("None",H(3*old+5))),new XElement("m_AreaRect",new XElement("None",H(1)),new XElement("None",H(5)+H(3)+H(6)+H(4))))))));
  var objects=new XElement(doc.Descendants("GameObjectManager").Single());var nested=new XElement(doc.Descendants("AreaManagerData").Single());
  RandomMapWorldResize.Apply(doc,next,[0,0,next,next]);
  Assert.True(XNode.DeepEquals(objects,doc.Descendants("GameObjectManager").Single()));Assert.True(XNode.DeepEquals(nested,doc.Descendants("AreaManagerData").Single()));
  Assert.Equal(H(3*next+5),doc.Descendants("m_AreaPointGrid").Single().Elements().Last().Value);
  var resized=Convert.FromHexString(doc.Descendants("FogOfWarGrid").Single().Element("bits")!.Value);Assert.Equal(1,resized[7*16+2]);
  var ids=Convert.FromHexString(doc.Descendants("AreaIDs").Single().Element("val")!.Value);Assert.Equal(3,ids[(9*next+4)*2]);Assert.Equal(1,ids[(100*next+100)*2]);
  var hm=doc.Descendants("TerrainManager").Single().Element("HeightMap")!;var hs=Convert.FromHexString(hm.Element("HeightMap")!.Value);
  Assert.Equal(100,hs[(10*257+8)*2]);Assert.Equal(246,hs[^1]);
 }

 [Fact]
 public void MovingASectionTranslatesActorsInBothDirectionsAndPreservesTheirAltitude()
 {
  static XElement Position(float x,float y,float z) => new XElement("Position",
   Convert.ToHexString(BitConverter.GetBytes(x).Concat(BitConverter.GetBytes(y)).Concat(BitConverter.GetBytes(z)).ToArray()));
  var doc=new XDocument(new XElement("Actors",Position(5,13,7),Position(37,18,23),Position(16,3,7)));
  // Offset is applied before the exchange. Its upper bounds are exclusive.
  RandomMapWorldResize.TranslatePositions(doc,64,sections:[new(64,64,16,16,96,80)]);
  var expected=new XDocument(new XElement("Actors",Position(101,13,87),Position(69,18,71),Position(80,3,71)));
  Assert.True(XNode.DeepEquals(expected,doc));
 }

 [Fact] public void TranslationMovesFogAndSpawnRectanglesWithoutMovingAltitude()
 {
  const int old=64,next=128;var fog=new byte[old*old/8];fog[7*8+2]=1;
  var doc=new XDocument(new XElement("Content",new XElement("GameSessionManager",
   new XElement("SessionSettings",new XElement("HasFogOfWarGrid","01")),
   new XElement("TerrainManager",new XElement("WorldSize",H(old)+H(old)),new XElement("HeightMap",new XElement("Width",H(129)),new XElement("Height",H(129)),new XElement("HeightMap",new string('F',129*129*4)))),
   new XElement("WorldManager",new XElement("FogOfWarGrid",new XElement("x",H(old)),new XElement("y",H(old)),new XElement("bits",Convert.ToHexString(fog)))),
   new XElement("SpawnAreaPoints",new XElement("None",new XElement("m_XSize",H(old)),new XElement("m_YSize",H(old)),new XElement("m_AreaPointGrid",new XElement("None",H(1)),new XElement("None",H(3*old+5))),new XElement("m_AreaRect",new XElement("None",H(1)),new XElement("None",H(5)+H(3)+H(6)+H(4))))))));
  RandomMapWorldResize.Apply(doc,next,[0,0,next,next],64,true);
  var resized=Convert.FromHexString(doc.Descendants("bits").Single().Value);Assert.Equal(1,resized[71*16+10]);Assert.Equal(1,resized.Sum(b=>(int)b));
  Assert.Equal("01",doc.Descendants("HasFogOfWarGrid").Single().Value);
  Assert.Equal(H(67*128+69),doc.Descendants("m_AreaPointGrid").Single().Elements().Last().Value);
  Assert.Equal(H(69)+H(67)+H(70)+H(68),doc.Descendants("m_AreaRect").Single().Elements().Last().Value);
  Assert.All(Convert.FromHexString(doc.Descendants("HeightMap").Last().Value),b=>Assert.Equal(0,b));
 }
}
