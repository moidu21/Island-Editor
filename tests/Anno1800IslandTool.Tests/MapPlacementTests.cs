using System.Xml.Linq;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class MapPlacementTests
{
 static XElement Node(string label,int x,int y,string size="Medium",string? file=null)=>new("TemplateElement",new XElement("ElementType",file is null?1:0),new XElement("Element",new XElement("Position",$"{x} {y}"),new XElement("Size",size),new XElement("IslandLabel",label),file is null?null:new XElement("MapFilePath",file)));
 static XDocument Map(params XElement[] nodes)=>new(new XElement("Content",new XElement("MapTemplate",new XElement("Size","2048 2048"),new XElement("PlayableArea","0 0 2048 2048"),nodes)));
 [Fact] public void FullImportedFootprintRepairsLegacyMediumSlotAndIsIdempotent()
 {
  var native=Node("native",512,512,"Small");var source=Map(native,Node("islandtool_medium",224,512));var before=source.ToString();
  var slots=new Dictionary<string,int>{{"islandtool_medium",384}};
  Assert.Throws<InvalidDataException>(()=>MapPlacement.Validate(source,_=>0,slots));
  var result=RegionalMapLayout.Adapt(source,232,_=>0,slots);MapPlacement.Validate(result.Document,_=>0,slots);
  Assert.Equal(384,result.Footprint);Assert.Equal(before,source.ToString());Assert.Contains(result.Document.Descendants("TemplateElement"),n=>XNode.DeepEquals(n,native));
  Assert.True(XNode.DeepEquals(result.Document,RegionalMapLayout.Adapt(result.Document,232,_=>0,slots).Document));
 }
 [Fact] public void NativeMediumUses320InsteadOf272()
 {Assert.Equal(320,MapPlacement.Width(Node("",0,0),_=>0));}
 [Theory][InlineData("Moderate")][InlineData("Colony01")][InlineData("Africa")][InlineData("Arctic")]
 public void ReservedIslandsKeepTheirTemplatePosition(string region)
 {
  var p=new Anno1800IslandTool.Core.Models.IslandProject{RandomIsland=new(){Enabled=true,Guid=1500000000,Region=region}};
  p.Root.MapSize=384;p.Root.ActiveMapRect=new(64,72,296,296);
  var xml=XDocument.Parse(Anno1800IslandTool.Pipeline.Export.RandomIslandIntegration.Create(p,"data/island.a7m","island"));
  Assert.Equal("1",xml.Descendants("AvoidIslandMoving").Single().Value);
 }
 [Fact] public void FullTerrainSizeOverridesActiveLandCategory()
 {Assert.Equal(768,MapPlacement.Footprint("islandtool_small",new Dictionary<string,int>{{"islandtool_small",768}}));}
 [Fact] public void RepairsFillersWithoutMovingFixedScenarioOrSpawn()
 {
  var story=Node("story",600,600,file:"story");var spawn=XElement.Parse("<TemplateElement><ElementType>2</ElementType><Element><Position>1200 1200</Position></Element></TemplateElement>");
  var map=Map(story,spawn,Node("islandtool_filler_0",600,600,file:"filler"),Node("islandtool_small",1200,1200,"Small"));
  var result=MapPlacement.Repair(map,p=>p=="story"?512:192);MapPlacement.Validate(result,p=>p=="story"?512:192);
  Assert.Contains(result.Descendants("TemplateElement"),n=>XNode.DeepEquals(n,story));Assert.Contains(result.Descendants("TemplateElement"),n=>XNode.DeepEquals(n,spawn));
  Assert.Equal(4,result.Descendants("TemplateElement").Count());
 }
 [Fact] public void ExistingNativeBoundingBoxIntersectionsArePreserved()
 {
  var source=Map(Node("a",300,300,file:"a"),Node("b",400,400,file:"b"));
  Assert.True(XNode.DeepEquals(source,MapPlacement.Repair(source,_=>512)));
 }
 [Fact] public void UnsafeSlotExpandsOnlyWhenNecessaryAndKeepsOtherData()
 {
  var source=Map(Node("native",0,0,file:"native"),Node("islandtool_extended",128,128,"Large"));
  var fixedNode=new XElement(source.Descendants("TemplateElement").First());
  var result=MapPlacement.Repair(source,_=>2048);Assert.NotEqual("2048 2048",result.Descendants("MapTemplate").Single().Element("Size")!.Value);
  Assert.Contains(result.Descendants("TemplateElement"),n=>XNode.DeepEquals(n,fixedNode));MapPlacement.Validate(result,_=>2048);
 }
}
