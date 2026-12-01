using System.Xml.Linq;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class ArcticPassageLayoutTests
{
 [Fact] public void CompactLayoutPreservesNativeEntriesAndReservesOneRandomSlot()
 {
  var source=new XDocument(new XElement("Content",new XElement("MapTemplate",new XElement("Size","1920 1920"),new XElement("PlayableArea","0 0 1920 1920"),new XElement("ElementCount",55),Enumerable.Range(0,55).Select(i=>new XElement("TemplateElement",new XElement("Element",new XElement("Position",$"{i*8} 0"),new XElement("IslandLabel",$"native-{i}")))))));
  var result=ArcticPassageLayout.Create(source);var entries=result.Document.Descendants("TemplateElement").ToArray();Assert.Equal(67,entries.Length);
  Assert.Equal("0 0",source.Descendants("Position").First().Value);Assert.Equal("640 640",entries[0].Descendants("Position").Single().Value);
  var slot=Assert.Single(entries.Where(e=>e.Descendants("IslandLabel").Any(l=>l.Value=="islandtool_extended")));Assert.Equal("1",slot.Element("ElementType")!.Value);Assert.Empty(slot.Descendants("MapFilePath"));
  Assert.All(result.Document.Descendants("Position"),p=>Assert.All(p.Value.Split(' '),v=>Assert.Equal(0,int.Parse(v)%8)));
  Assert.Equal(1600,ArcticPassageLayout.Editor().Descendants("Chunk").Count());
  Assert.False(ArcticPassageLayout.Applies("data/sessions/maps/newarctic/newarctic.a7tinfo",768));
 }
 [Fact] public void GenericPlacementAlignsAnUnalignedPlayableBoundary()
 {
  var source=XDocument.Parse("<Content><MapTemplate><Size>1920 1920</Size><PlayableArea>330 400 1800 1800</PlayableArea><ElementCount>0</ElementCount></MapTemplate></Content>");
  var r=RandomMapLayout.Adapt(source,768,_=>throw new Exception());
  Assert.Equal(0,r.X%8);Assert.Equal(0,r.Y%8);Assert.True(r.X>=378);Assert.True(r.Y>=448);
 }
}
