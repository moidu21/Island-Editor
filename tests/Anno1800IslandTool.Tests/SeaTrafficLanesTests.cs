using System.Numerics;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class SeaTrafficLanesTests
{
 [Fact]public void OppositeLanesAreSeparatedAndMeetOnlyAtQuays()
 {
  var a=new Vector3(-5,-.18f,0);var b=new Vector3(5,-.18f,0);
  var lanes=SeaTrafficLanes.Create([a,b],(_,_)=>true);
  Assert.Equal(a,lanes.Outbound[0]);Assert.Equal(b,lanes.Inbound[0]);
  Assert.Equal(b,lanes.Outbound[^1]);Assert.Equal(a,lanes.Inbound[^1]);
  var back=Enumerable.Reverse(lanes.Inbound).ToArray();
  for(int i=1;i<back.Length-1;i++){Assert.True(lanes.Outbound[i].Z>0);Assert.True(back[i].Z<0);}
  int mid=back.Length/2;Assert.InRange(Vector3.Distance(lanes.Outbound[mid],back[mid]),.239f,.241f);
 }
 [Fact]public void BothLanesRemainInWaterAroundLand()
 {
  var vertices=new[]{new Vector3(-1,0,-2),new Vector3(1,0,-2),new Vector3(1,0,2),new Vector3(-1,0,2)};
  var nav=new WorldSeaNavigation(new[]{(vertices,new[]{0,1,2,0,2,3})});
  var center=nav.RouteWithClearance(new(-5,-.18f,0),new(5,-.18f,0),.2f);
  var lanes=SeaTrafficLanes.Create(center,(a,b)=>nav.ClearSegment(a,b));
  foreach(var lane in new[]{lanes.Outbound,lanes.Inbound})for(int i=1;i<lane.Length;i++)Assert.True(nav.ClearSegment(lane[i-1],lane[i]));
  Assert.NotEqual(lanes.Outbound,Enumerable.Reverse(lanes.Inbound));
 }
 [Fact]public void NarrowWaterReducesSpacingInsteadOfCrossingLand()
 {
  var lanes=SeaTrafficLanes.Create([new(-3,-.18f,0),new(3,-.18f,0)],(a,b)=>Math.Abs(a.Z)<=.07&&Math.Abs(b.Z)<=.07);
  Assert.InRange(lanes.Outbound.Max(p=>p.Z),.059f,.061f);
 }
 [Fact]public void ImpossibleSeparationIsReported()
 {
  Assert.Throws<InvalidDataException>(()=>SeaTrafficLanes.Create([new(-3,0,0),new(3,0,0)],(a,b)=>a.Z==0&&b.Z==0));
 }
}
