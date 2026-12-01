using System.Xml.Linq;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class RegionalPlacementTests
{
 static XElement Node(int x,int y,string size="Large",string? file=null,string? label=null)=>new("TemplateElement",new XElement("ElementType",file is null?1:0),new XElement("Element",new XElement("Position",$"{x} {y}"),new XElement("Size",size),file is null?null:new XElement("MapFilePath",file),label is null?null:new XElement("IslandLabel",label)));
 static XDocument Map(params XElement[] nodes)=>new(new XElement("Root",new XElement("MapTemplate",new XElement("Size","2048 2048"),new XElement("PlayableArea","0 0 2048 2048"),new XElement("ElementCount",nodes.Length),nodes)));
 static Dictionary<string,int> Slots()=>new(){{RegionalPlacement.LargeLimit,768},{"islandtool_extended",768}};
 [Fact] public void VanillaShipPointRemainsFixedWhileConflictingIslandMoves()
 {
  var ship=new XElement("TemplateElement",new XElement("ElementType",2),new XElement("Element",new XElement("Position","160 160")));
  var source=Map(ship,Node(160,160));var result=RegionalPlacement.Plan(source,_=>192,Slots());
  Assert.Contains(result.Descendants("TemplateElement"),n=>XNode.DeepEquals(n,ship));RegionalPlacement.Validate(result,_=>192,Slots());
 }
 [Fact] public void GlobalGeneratorLimitIsUsedForUnlabelledNativeSlots()
 {Assert.Equal(768,MapPlacement.Width(Node(0,0),_=>0,Slots()));}
 [Fact] public void TwoNativeSlotsAreCheckedAndSeparated()
 {
  var source=Map(Node(160,160),Node(600,160));var text=source.ToString();
  Assert.Throws<InvalidDataException>(()=>RegionalPlacement.Validate(source,_=>192,Slots()));
  var next=RegionalPlacement.Plan(source,_=>192,Slots());RegionalPlacement.Validate(next,_=>192,Slots());Assert.Equal(text,source.ToString());Assert.Equal(2,next.Descendants("TemplateElement").Count());
 }
 [Fact] public void ThirdPartyIslandIsPreservedAndRandomSlotMoved()
 {
  var fixedIsland=Node(600,400,file:"trader.a7m");var source=Map(fixedIsland,Node(160,160));
  var next=RegionalPlacement.Plan(source,_=>192,Slots());Assert.Contains(next.Descendants("TemplateElement"),n=>XNode.DeepEquals(n,fixedIsland));RegionalPlacement.Validate(next,_=>192,Slots());
 }
 [Fact] public void ExpansionTranslatesContinentalAndAssociatedFixedObjectsTogether()
 {
  var source=Map(Node(1280,1280,file:"moderate_c_01.a7m"),Node(1200,1000,file:"trader.a7m"),Node(0,0,label:"islandtool_extended"),Node(0,0),Node(0,0),Node(0,0),Node(0,0));
  int Size(string p)=>p=="moderate_c_01.a7m"?768:128;
  var next=RegionalPlacement.Plan(source,Size,Slots());int side=MapPlacement.Numbers(next.Descendants("Size").First().Value)[0];Assert.True(side>2048);
  var continent=next.Descendants("TemplateElement").Single(RegionalPlacement.Continental);Assert.Equal($"{side-768} {side-768}",continent.Element("Element")!.Element("Position")!.Value);
  var trader=next.Descendants("Element").Single(e=>e.Element("MapFilePath")?.Value=="trader.a7m");Assert.Equal($"{1200+side-2048} {1000+side-2048}",trader.Element("Position")!.Value);RegionalPlacement.Validate(next,Size,Slots());
 }
 [Fact] public void RebasePreservesSlotConfigurationAndRejectsForeignEdits()
 {
  var original=Map(Node(160,160));var existing=new XDocument(original);existing.Descendants("Position").Single().Value="320 320";existing.Descendants("MapTemplate").Single().Add(Node(900,900,label:"islandtool_extended"));
  var clean=RegionalPlacement.Rebase(original,existing);Assert.Equal("160 160",clean.Descendants("Position").First().Value);Assert.Equal(2,clean.Descendants("TemplateElement").Count());
  existing.Descendants("Element").First().SetElementValue("IslandLabel","foreign");Assert.Throws<InvalidDataException>(()=>RegionalPlacement.Rebase(original,existing));
 }
 [Fact] public void TranslationIncludesWalkingReservationsWithoutChangingObjectHeight()
 {
  string Hex(params float[] v)=>Convert.ToHexString(v.SelectMany(BitConverter.GetBytes).ToArray());
  var doc=new XDocument(new XElement("Root",new XElement("Position",Hex(10,7,20)),new XElement("Walking",new XElement("Reservation",new XElement("Position",Hex(30,40))))));
  RandomMapWorldResize.TranslatePositions(doc,640);
  Assert.Equal(Hex(650,7,660),doc.Root!.Element("Position")!.Value);
  Assert.Equal(Hex(670,680),doc.Descendants("Reservation").Single().Element("Position")!.Value);
 }
 [Fact] public void MultipleCustomIslandsGetMatchingSlotsWithoutAccumulatingOnReexport()
 {
  var slots=Slots();slots["islandtool_small"]=192;slots["islandtool_medium"]=384;slots["islandtool_large"]=512;
  var counts=new Dictionary<string,int>{{"islandtool_small",3},{"islandtool_medium",2},{"islandtool_large",2},{"islandtool_extended",5}};
  var native=Node(800,800,"Small",file:"trader.a7m");var original=Map(native);
  var next=RegionalPlacement.PlanPools(original,_=>128,slots,counts);
  foreach(var p in counts)Assert.Equal(p.Key==RandomMapLayout.ExtendedLabel?1:p.Value,next.Descendants("IslandLabel").Count(e=>e.Value==p.Key));
  Assert.Contains(next.Descendants("TemplateElement"),n=>XNode.DeepEquals(n,native));
  RegionalPlacement.Validate(next,_=>128,slots);MapPlacement.Validate(next,_=>128,slots);
  var again=RegionalPlacement.PlanPools(RegionalPlacement.Rebase(original,next),_=>128,slots,counts);
  Assert.True(XNode.DeepEquals(next,again));
 }
 [Fact] public void SlotCountsAreCappedAndUseFullTerrainEvenForSmallActiveIslands()
 {
  var slots=Slots();slots["islandtool_small"]=768;
  var next=RegionalPlacement.PlanPools(Map(),_=>0,slots,new Dictionary<string,int>{{"islandtool_small",12},{"islandtool_extended",3}});
  Assert.Equal(4,next.Descendants("IslandLabel").Count(e=>e.Value=="islandtool_small"));
  Assert.Single(next.Descendants("IslandLabel").Where(e=>e.Value==RandomMapLayout.ExtendedLabel));
  RegionalPlacement.Validate(next,_=>0,slots);
 }
 [Fact] public void DistributedPlacementUsesInteriorAndSeparatesNewSlots()
 {
  var source=Map();var map=source.Descendants("MapTemplate").Single();
  var first=MapPlacement.FindDistributed(map,192,[])!.Value;
  Assert.InRange(first.X,800,1000);Assert.InRange(first.Y,800,1000);
  var second=MapPlacement.FindDistributed(map,192,[first])!.Value;
  Assert.False(first.Conflicts(second,300));Assert.Equal(0,second.X%8);Assert.Equal(0,second.Y%8);
 }
}
