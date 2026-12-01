using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
using Anno1800IslandTool.Pipeline.Export;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class RandomMapLayoutTests
{
 private static XElement Fixed(string name,int x,int y)=>new("TemplateElement",new XElement("ElementType",0),new XElement("Element",new XElement("Position",$"{x} {y}"),new XElement("MapFilePath",name),new XElement("IslandLabel",name)));
 private static XElement Random(string type,int x,int y,string label="")=>new("TemplateElement",new XElement("ElementType",1),new XElement("Element",new XElement("Position",$"{x} {y}"),new XElement("Size","Large"),new XElement("Config",new XElement("Type",new XElement("id",type))),new XElement("IslandLabel",label)));
 private static XDocument Map(int size,params XElement[] nodes)=>new(new XElement("Content",new XElement("MapTemplate",new XElement("Size",$"{size} {size}"),new XElement("PlayableArea",$"0 0 {size} {size}"),new XElement("ElementCount",nodes.Length),nodes)));
 [Fact] public void PreservesCapeCornersCrownFallsAndSpecialSlots()
 {
  var protectedNodes=new[]{Fixed("CrownFalls",0,0),Fixed("corner768a",3328,0),Fixed("corner768b",3328,3328),Random("Starter",1500,0),Random("ThirdParty",0,1800),Random("Pirate",0,2400),Random("Normal",2400,0,"quest_island")};
  var source=Map(4096,protectedNodes);var original=source.ToString();
  var result=RandomMapLayout.Adapt(source,768,p=>p=="CrownFalls"?1024:768);
  Assert.Equal(original,source.ToString());
  foreach(var node in protectedNodes)Assert.Contains(result.Document.Descendants("TemplateElement"),e=>XNode.DeepEquals(e,node));
  Assert.Single(result.Document.Descendants("IslandLabel").Where(x=>x.Value==RandomMapLayout.ExtendedLabel));
  var added=result.Document.Descendants("TemplateElement").Last().Element("Element")!;
  Assert.Equal("1",added.Element("RandomizeFertilities")!.Value);Assert.Empty(added.Element("MineSlotMapping")!.Elements());
 }
 [Fact] public void RemovesOnlyOrdinarySlotsAndUpdatesCount()
 {
  var doc=Map(1024,Random("Normal",128,128));var result=RandomMapLayout.Adapt(doc,768,_=>throw new Exception());
  Assert.Equal(1,result.Removed);Assert.Equal("1",result.Document.Descendants("ElementCount").Single().Value);
 }
 [Fact] public void RejectsNoSpaceWithoutChangingSource()
 {
  var doc=Map(1024,Fixed("protected",0,0));var before=doc.ToString();
  Assert.Throws<InvalidDataException>(()=>RandomMapLayout.Adapt(doc,768,_=>1024));Assert.Equal(before,doc.ToString());
 }
 [Fact] public void ExpansionKeepsProtectedCoordinatesAndAddsOnlyOneSlot()
 {
  var protectedIsland=Fixed("CrownFalls",0,0);var map=Map(1024,protectedIsland);
  var result=RandomMapLayout.AdaptWithExpansion(map,768,_=>1024);
  Assert.Contains(result.Document.Descendants("TemplateElement"),e=>XNode.DeepEquals(e,protectedIsland));
  Assert.Single(result.Document.Descendants("IslandLabel").Where(e=>e.Value==RandomMapLayout.ExtendedLabel));
  Assert.NotEqual("1024 1024",result.Document.Descendants("MapTemplate").Single().Element("Size")!.Value);
 }
 [Fact] public void RejectsSecondExtendedSlot()
 {
  var first=RandomMapLayout.Adapt(Map(2048),768,_=>0);
  Assert.Throws<InvalidDataException>(()=>RandomMapLayout.Adapt(first.Document,768,_=>0));
 }
 [Fact] public void ActiveRectangleDeterminesClassification()
 {
  var p=new IslandProject();p.Root.MapSize=768;p.Root.ActiveMapRect=new(100,100,300,350);
  Assert.Equal(250,RandomIslandIntegration.ActiveSize(p));
 }
 [Theory][InlineData("Moderate")][InlineData("Colony01")][InlineData("Africa")][InlineData("Arctic")]
 public void GiantsAreRestrictedToTheSingleSharedSlot(string region)
 {
  var p=new IslandProject{RandomIsland=new(){Enabled=true,Guid=1500000000,Region=region}};p.Root.MapSize=768;p.Root.ActiveMapRect=new(0,0,768,768);
  var root=XElement.Parse(RandomIslandIntegration.Create(p,"data/island.a7m","Island"));
  Assert.Equal(RandomMapLayout.ExtendedLabel,root.Descendants("AllowedIslandTemplateLabel").Single().Value);
  Assert.Single(root.Elements("ModOp"));
  p.RandomIsland.CustomSession = new() { Guid=1600000000, Biome=region };
  var custom = XElement.Parse(RandomIslandIntegration.Create(p,"data/island.a7m","Island"));
  Assert.Equal("768",custom.Descendants("MaxWidth").Single().Value);
 }
 [Theory][InlineData(272,"Medium")][InlineData(384,"Large")]
 public void ArcticSupportsMissingNormalSizes(int size,string category)
 {
  var result=RandomMapLayout.Adapt(Map(2048),size,_=>0);
  Assert.Equal(category,result.Document.Descendants("Element").Single().Element("Size")!.Value);
  var p=new IslandProject{RandomIsland=new(){Enabled=true,Guid=1500000000,Region="Arctic"}};p.Root.ActiveMapRect=new(0,0,size,size);
  var root=XElement.Parse(RandomIslandIntegration.Create(p,"data/island.a7m","Island"));
  Assert.Equal(size > 272 ? 2 : 1,root.Elements("ModOp").Count());
 }
}
