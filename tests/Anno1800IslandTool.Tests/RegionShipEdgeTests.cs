using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class RegionShipEdgeTests
{
 [Theory][InlineData(0)][InlineData(90)][InlineData(180)][InlineData(270)]
 public void AutomaticSpawnFollowsMaritimeFaceAndAvoidsIslands(int angle){
  var s=new CustomSessionSettings{RegionSize=2304,Rotation=angle};
  var p=RegionNavigation.Spawn(s,Array.Empty<CustomRegionLayout.Slot>());
  Assert.True(RegionNavigation.NearEdge(p,s.RegionSize));
  if(angle==0)Assert.True(p.Y>2200);if(angle==90)Assert.True(p.X>2200);if(angle==180)Assert.True(p.Y<100);if(angle==270)Assert.True(p.X<100);
  var obstacle=new CustomRegionLayout.Slot("test","Large",p.X-32,p.Y-32,96){Id="test"};
  var shifted=RegionNavigation.Spawn(s,new[]{obstacle});Assert.NotEqual(p,shifted);Assert.True(RegionNavigation.Safe(shifted,new[]{obstacle},2304));Assert.True(RegionNavigation.NearEdge(shifted,2304));
 }
 [Fact]public void NativeDockOffsetCombinesWithRotation(){var a=new CustomSessionSettings{Rotation=90};var b=new CustomSessionSettings{MaritimeFaceAngle=90};Assert.Equal(RegionNavigation.Spawn(a,[]),RegionNavigation.Spawn(b,[]));}
 [Fact]public void UnsafeNativeStartIsRepairedWithoutMovingItsIsland(){
 var doc=System.Xml.Linq.XDocument.Parse("<Root><MapTemplate><Size>2048 2048</Size><PlayableArea>0 0 2048 2048</PlayableArea><TemplateElement><ElementType>0</ElementType><Element><Position>768 768</Position><MapFilePath>test.a7m</MapFilePath></Element></TemplateElement><TemplateElement><ElementType>2</ElementType><Element><Position>800 800</Position></Element></TemplateElement></MapTemplate></Root>");
 RegionalPlacement.RepairShipPoints(doc,_=>768,new Dictionary<string,int>());
 var p=doc.Descendants("Position").Select(n=>n.Value).ToArray();Assert.Equal("768 768",p[0]);Assert.NotEqual("800 800",p[1]);var xy=MapPlacement.Numbers(p[1]);Assert.True(RegionNavigation.NearEdge(new(xy[0],xy[1]),2048));
 }
 [Fact]public void ManualInteriorPointIsRejected(){var s=new CustomSessionSettings{ShipSpawn=new(1024,1024)};Assert.Throws<InvalidDataException>(()=>RegionNavigation.Spawn(s,[]));}
}
