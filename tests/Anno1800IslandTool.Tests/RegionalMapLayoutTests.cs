using System.Xml.Linq;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class RegionalMapLayoutTests
{
 static XDocument Map(int side)=>XDocument.Parse($"<Content><MapTemplate><Size>{side} {side}</Size><PlayableArea>0 0 {side} {side}</PlayableArea><ElementCount>0</ElementCount></MapTemplate></Content>");
 [Fact] public void FreeSpaceDoesNotExpandAndSecondIslandReusesSlot()
 {
  var first=RegionalMapLayout.Adapt(Map(2048),768,_=>0);var again=RegionalMapLayout.Adapt(first.Document,768,_=>0);
  Assert.True(XNode.DeepEquals(first.Document,again.Document));Assert.Equal("2048 2048",first.Document.Descendants("Size").First().Value);
  var small=RegionalMapLayout.Adapt(first.Document,128,_=>0);Assert.Equal(2,small.Document.Descendants("IslandLabel").Count());Assert.Contains(small.Document.Descendants("IslandLabel"),e=>e.Value==RandomMapLayout.ExtendedLabel);
 }
 [Fact] public void ExpansionPreservesExistingIslandsAndFillsOnlyNewArea()
 {
  var source=Map(1024);var native=XElement.Parse("<TemplateElement><ElementType>0</ElementType><Element><Position>0 0</Position><MapFilePath>native</MapFilePath></Element></TemplateElement>");source.Descendants("MapTemplate").Single().Add(native);
  var result=RegionalMapLayout.Adapt(source,768,_=>1024);
  var added=RegionalMapLayout.FillExpansion(result.Document,1024,p=>1024,[new("small",128),new("medium",256)]);
  Assert.True(added>0);Assert.Contains(result.Document.Descendants("TemplateElement"),n=>XNode.DeepEquals(n,native));
  foreach(var element in result.Document.Descendants("Element").Where(e=>e.Element("IslandLabel")?.Value.StartsWith("islandtool_filler_")==true))
  {var xy=element.Element("Position")!.Value.Split(' ').Select(int.Parse).ToArray();Assert.True(xy[0]>=1024||xy[1]>=1024);Assert.All(xy,x=>Assert.Equal(0,x%8));}
 }
 [Fact] public void EditorResizeRetainsOtherSettings()
 {
  var source=XDocument.Parse("<AnnoEditorLevel><FileVersion>3</FileVersion><Dimensions><X>1024</X><Z>1024</Z></Dimensions><ChunkSize><X>64</X><Z>64</Z></ChunkSize><Chunks/><Keep>yes</Keep></AnnoEditorLevel>");
  var result=RegionalMapLayout.ResizeEditor(source,2048);Assert.Equal(1024,result.Descendants("Chunk").Count());Assert.Equal("yes",result.Root!.Element("Keep")!.Value);Assert.Equal("1024",source.Root!.Element("Dimensions")!.Element("X")!.Value);
 }
}
