using System.Numerics;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Export;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class CustomSessionTests
{
 static readonly int[] Ids=[180023,180025,110934,180045,112132];
 static (SessionWorldMap World,string Directory) Fixture()
 {
  string dir=Path.Combine(Path.GetTempPath(),"session-tests-"+Guid.NewGuid().ToString("N"));System.IO.Directory.CreateDirectory(dir);
  var assets=new XElement("Assets",Ids.Select((id,i)=>new XElement("Asset",new XElement("Template",i==3?"SessionArctic":"SessionSouthAmerica"),new XElement("Values",new XElement("Standard",new XElement("GUID",id),new XElement("Name","region"+id),new XElement("IconFilename","data/icon.png")),new XElement("Session",new XElement("TransferData",Ids.Where(other=>other!=id).Select(other=>new XElement("Item",new XElement("Session",other),new XElement("Duration",270000)))))))));
  assets.Add(new XElement("Asset",new XElement("Template","SessionScene"),new XElement("Values",new XElement("Standard",new XElement("GUID",501680)),new XElement("SessionScene",new XElement("SessionList",Ids.Select(id=>new XElement("Item",new XElement("Session",id),new XElement("Text",id),new XElement("Background",500875))))))));
  assets.Save(Path.Combine(dir,"assets.xml"));
  var points=Ids.Select((id,i)=>(id,p:new Vector3(i*4,-.18f,i%2*5))).ToDictionary(v=>v.id,v=>v.p);
  var dummy=new XElement("DummyRoot",new XElement("Groups",Ids.Select(id=>new XElement("i",new XElement("Name",id),new XElement("Dummies",new XElement("i",new XElement("Name",id+"_0"),SessionWorldMap.Vector("Position",points[id])))))));
  var routes=new XElement("SplineData",Ids.SelectMany(from=>Ids.Where(to=>to!=from).Select(to=>new XElement("v",new XElement("Name",from+"_"+to),new XElement("ApproximationPoints",SessionWorldMap.Vector("i",points[from]),SessionWorldMap.Vector("i",points[to]))))));
  File.WriteAllText(Path.Combine(dir,"world.fc"),dummy.ToString()+routes);
  return(new SessionWorldMap(Path.Combine(dir,"assets.xml"),Path.Combine(dir,"world.fc")),dir);
 }
 static CustomSessionSettings Settings()=>new(){Guid=1500000000,Name="Ma région & îles",X=2,Z=3,Rotation=90,SourceMap="data/sessions/maps/test.a7t"};
 [Fact] public void CustomDeparturePersistsAndOnlyMovesSelectedRouteEndpoints()
 {
  var f=Fixture();try{
   var s=Settings();var original=f.World.Routes(s);var dock=original.Single(r=>r.Destination==180023).Points[0];var origin=new Vector3((float)s.X,-.18f,(float)s.Z);var shifted=dock+Vector3.Normalize(dock-origin)*.6f;
   s.RouteDepartures[180023]=new(shifted.X,shifted.Z);var copy=s.Copy();copy.RouteDepartures.Clear();Assert.Single(s.RouteDepartures);
   var restored=System.Text.Json.JsonSerializer.Deserialize<CustomSessionSettings>(System.Text.Json.JsonSerializer.Serialize(s))!;
   var routes=f.World.Routes(restored);var route=routes.Single(r=>r.Destination==180023);Assert.Equal(shifted,route.Points[0]);Assert.Equal(shifted,route.ReturnPoints[^1]);Assert.Equal(dock,f.World.Dock(s));
   foreach(var other in routes.Where(r=>r.Destination!=180023))Assert.Equal(original.Single(r=>r.Destination==other.Destination).Points,other.Points);
   Assert.Contains(f.World.Patch(restored,new[]{route}).Descendants("ApproximationPoints").Elements(),e=>XNode.DeepEquals(e,SessionWorldMap.Vector("i",shifted)));
   restored.RouteDepartures[180023]=new(double.NaN,0);Assert.Throws<InvalidDataException>(()=>f.World.Routes(restored));
   restored.RouteDepartures[180023]=new(origin.X,origin.Z);Assert.Throws<InvalidDataException>(()=>f.World.Routes(restored));
  }finally{Directory.Delete(f.Directory,true);}
 }
 [Fact] public void CustomArrivalPersistsAndMovesBothRouteEndpointsWithoutMovingThePort()
 {
  var f=Fixture();try{
   var s=Settings();var original=f.World.Routes(s).Single(r=>r.Destination==180023);var port=f.World.Ports[180023];var dock=original.Points[^1];var shifted=dock+Vector3.Normalize(dock-port)*.6f;
   s.RouteArrivals[180023]=new(shifted.X,shifted.Z);
   var copy=s.Copy();copy.RouteArrivals.Clear();Assert.Single(s.RouteArrivals);
   var restored=System.Text.Json.JsonSerializer.Deserialize<CustomSessionSettings>(System.Text.Json.JsonSerializer.Serialize(s))!;
   var route=f.World.Routes(restored).Single(r=>r.Destination==180023);Assert.Equal(shifted,route.Points[^1]);Assert.Equal(shifted,route.ReturnPoints[0]);Assert.Equal(port,f.World.Ports[180023]);
   var patch=f.World.Patch(restored,new[]{route});Assert.Contains(patch.Descendants("ApproximationPoints").Elements(),e=>XNode.DeepEquals(e,SessionWorldMap.Vector("i",shifted)));
   restored.RouteArrivals[180023]=new(double.NaN,0);Assert.Throws<InvalidDataException>(()=>f.World.Routes(restored));
  }finally{Directory.Delete(f.Directory,true);}
 }
 [Fact] public void RoutesAndAssetsCoverAllVanillaDestinationsInBothDirections()
 {
  var f=Fixture();try{
   var s=Settings();var routes=f.World.Routes(s);Assert.Equal(5,routes.Length);
   Assert.All(routes,r=>{Assert.InRange(r.Duration,30000,1800000);Assert.Equal(0,r.Duration%5000);Assert.Equal(f.World.Dock(s),r.Points[0]);Assert.True(Vector3.Distance(new((float)s.X,-.18f,(float)s.Z),r.Points[0])>.5f);});
   var patch=f.World.Patch(s,routes);Assert.Equal(10,patch.Descendants("v").Count());
   foreach(var r in routes){var forward=patch.Descendants("v").Single(v=>v.Element("Name")!.Value==$"{s.Guid}_{r.Destination}");var back=patch.Descendants("v").Single(v=>v.Element("Name")!.Value==$"{r.Destination}_{s.Guid}");Assert.NotEqual(forward.Descendants("ApproximationPoints").Elements().Select(e=>e.ToString()).Reverse(),back.Descendants("ApproximationPoints").Elements().Select(e=>e.ToString()));Assert.Equal(r.ReturnPoints.Select(p=>SessionWorldMap.Vector("i",p).ToString()),back.Descendants("ApproximationPoints").Elements().Select(e=>e.ToString()));}
   var assets=CustomSessionExport.Assets(s,"Colony01",f.World,routes);Assert.Equal(5,assets.Descendants("TransferData").Elements("Item").Count());Assert.Equal(5,assets.Elements("ModOp").Count(o=>(string?)o.Attribute("Path")=="/Values/Session/TransferData"));
   Assert.Contains(s.MapPath,assets.ToString());Assert.Contains("Ma région &amp; îles",assets.ToString());
   Assert.Equal(-Math.PI/2,(double)patch.Descendants("RotationY").Single(),6);
  }finally{System.IO.Directory.Delete(f.Directory,true);}
 }
 [Fact] public void ReexportUpdatesOnlyOwnedSessionAssetsAndWorldRoutes()
 {
  var f=Fixture();try{
   var s=Settings();var first=CustomSessionExport.Assets(s,"Colony01",f.World,f.World.Routes(s)).ToString();s.Name="Nouveau nom";var second=CustomSessionExport.Assets(s,"Colony01",f.World,f.World.Routes(s)).ToString();var merged=XElement.Parse(ExistingModExport.MergeAssets(first,second));Assert.Equal(2,merged.Descendants("Asset").Count());Assert.Contains("Nouveau nom",merged.ToString());
   var old=f.World.Patch(s,f.World.Routes(s));old.Add(new XElement("ModOp",new XAttribute("Type","add"),new XAttribute("Path","/Foreign"),new XElement("Keep",1)));s.X=3;
   var patch=CustomSessionExport.MergeWorldPatch(old.ToString(),f.World.Patch(s,f.World.Routes(s)).ToString());var next=XElement.Parse(patch);Assert.Equal(10,next.Descendants("v").Count());Assert.Single(next.Descendants("Keep"));Assert.Equal(3,(double)next.Descendants("Position").Single().Element("x")!);
  }finally{System.IO.Directory.Delete(f.Directory,true);}
 }
 [Fact] public void OtherTerrainSizesKeepTheirPrivateSessionPools()
 {
  var p=new IslandProject{RandomIsland=new(){Enabled=true,Guid=1500000100,Region="Africa",CustomSession=Settings()}};p.Root.MapSize=512;p.Root.ActiveMapRect=new(0,0,400,400);
  var xml=XElement.Parse(RandomIslandIntegration.Create(p,"data/island.a7m","test"));Assert.Equal("islandtool_session_1500000000_extended",xml.Descendants("AllowedIslandTemplateLabel").Single().Value);
  var restored=System.Text.Json.JsonSerializer.Deserialize<RandomIslandSettings>(System.Text.Json.JsonSerializer.Serialize(p.RandomIsland))!;Assert.Equal(p.RandomIsland.CustomSession!.X,restored.CustomSession!.X);
 }
 [Fact] public void InvalidOrCollidingRegionIdentifiersAreRejected()
 {
  var s=Settings();Assert.NotNull(s.Validate(s.Guid));Assert.NotNull(s.Validate(s.Guid+1));s.X=double.NaN;Assert.NotNull(s.Validate(123));s.X=2;s.SourceMap="data/../outside.a7t";Assert.NotNull(s.Validate(123));
 }
 [Fact] public void DiscoversArbitrarySessionIdsAndRescansAddedMods()
 {
  var f=Fixture();try{
   int addedPorts=0;
   void Add(string name,int id){string root=Path.Combine(f.Directory,name);string asset=Path.Combine(root,"data/config/export/main/asset/assets.xml");Directory.CreateDirectory(Path.GetDirectoryName(asset)!);
    var clone=new XElement(f.World.Assets[180023]);clone.Element("Values")!.Element("Standard")!.SetElementValue("GUID",id);clone.Element("Values")!.Element("Session")!.SetElementValue("WorldMapAsset",f.World.Model(180023));
    new XElement("ModOps",new XElement("ModOp",new XAttribute("Type","add"),clone)).Save(asset);
    var settings=Settings();settings.Guid=id;settings.X=23;settings.Z=-20+addedPorts++*4;string patch=Path.Combine(root,CustomSessionExport.WorldPatch);Directory.CreateDirectory(Path.GetDirectoryName(patch)!);f.World.Patch(settings,[]).Save(patch);
   }
   Add("first",190000001);Add("-disabled",190000002);SessionModDiscovery.Apply(f.World,[f.Directory]);Assert.True(f.World.Ports.ContainsKey(190000001));Assert.False(f.World.Ports.ContainsKey(190000002));
   Add("second",190000099);for(int n=0;n<6;n++)Add("extra"+n,190000200+n);SessionModDiscovery.Apply(f.World,[f.Directory]);Assert.True(f.World.Ports.ContainsKey(190000099));Assert.Equal(8,f.World.ModOrigins.Count);var routes=f.World.Routes(Settings());Assert.Contains(routes,r=>r.Destination==190000099);Assert.Contains(routes,r=>r.Destination==190000001);
  }finally{Directory.Delete(f.Directory,true);}
 }
 [Fact] public void RotatingPortRotatesDockAndOutgoingLeg()
 {
  var f=Fixture();try{var s=Settings();s.Rotation=0;var origin=new Vector3((float)s.X,-.18f,(float)s.Z);var offset=f.World.Dock(s)-origin;s.Rotation=180;var rotated=f.World.Dock(s)-origin;Assert.True(Vector3.Distance(offset,-rotated)<.0001f);
   foreach(var route in f.World.Routes(s)){Assert.True(Vector3.Dot(route.Points[1]-route.Points[0],rotated)>0);for(int i=1;i<route.Points.Length;i++){var a=route.Points[i-1];var d=route.Points[i]-a;float t=d.LengthSquared()>0?Math.Clamp(Vector3.Dot(origin-a,d)/d.LengthSquared(),0,1):0;Assert.True(Vector3.Distance(a+t*d,origin)>=rotated.Length()*.94f);}}
  }finally{Directory.Delete(f.Directory,true);}
 }
 [Fact] public void RoutesInBothDirectionsAvoidAnIntermediateModPort()
 {
  var f=Fixture();try
  {
   var s=Settings();s.X=-10;s.Z=0;s.Rotation=90;
   f.World.Navigation=new WorldSeaNavigation([]);
   int extra=190000888;var center=new Vector3(-5,-.18f,.5f);
   f.World.Ports[extra]=center;f.World.Orientations[extra]=Quaternion.Identity;
   f.World.Assets[extra]=new XElement(f.World.Assets[180023]);f.World.ModOrigins[extra]="test-mod";
   var route=f.World.Routes(s).Single(r=>r.Destination==180023);
   float radius=Vector3.Distance(f.World.Dock(extra),center)+.25f;
   foreach(var lane in new[]{route.Points,route.ReturnPoints})
    for(int i=1;i<lane.Length;i++)Assert.True(f.World.Navigation.ClearSegment(lane[i-1],lane[i],0,(center,radius)));
   Assert.True(SessionWorldMap.Length(route.Points)>Vector3.Distance(route.Points[0],route.Points[^1])+.1f);
  }finally{Directory.Delete(f.Directory,true);}
 }
 [Fact] public void ExpeditionUnlockMarkersDoNotBlockRealSessionPorts()
 {
  var f=Fixture();try{
   int marker=190000777;f.World.Ports[marker]=f.World.Dock(110934);f.World.Orientations[marker]=Quaternion.Identity;
   f.World.Assets[marker]=new XElement("Asset",new XElement("Template","ExpeditionSlot"),new XElement("Values",new XElement("Standard",new XElement("Name","Unlock")),new XElement("ExpeditionSlot")));
   var routes=f.World.Routes(Settings());Assert.Equal(5,routes.Length);Assert.Contains(routes,r=>r.Destination==110934);Assert.DoesNotContain(routes,r=>r.Destination==marker);
  }finally{Directory.Delete(f.Directory,true);}
 }
 [Fact] public void PreviewKeepsValidRoutesButExportRequiresAllConnections()
 {
  var f=Fixture();try{
   int blocked=190000778;f.World.Ports[blocked]=new(60,-.18f,60);f.World.Orientations[blocked]=Quaternion.Identity;f.World.Assets[blocked]=new XElement(f.World.Assets[180023]);
   var failures=new List<int>();var preview=f.World.Routes(Settings(),(id,_)=>failures.Add(id));Assert.Equal(5,preview.Length);Assert.Equal(new[]{blocked},failures);Assert.Throws<InvalidDataException>(()=>f.World.Routes(Settings()));
  }finally{Directory.Delete(f.Directory,true);}
 }
 [Fact] public void AutomaticCenterPointsCanBecomeEditableWithoutChangingTheRoute()
 {
  var f=Fixture();try{
   var s=Settings();var original=f.World.Routes(s).Single(r=>r.Destination==180023);
   Assert.Equal(original.Points[0],original.CenterPoints[0]);Assert.Equal(original.Points[^1],original.CenterPoints[^1]);
   s.RouteWaypoints[180023]=original.CenterPoints.Skip(1).SkipLast(1).Select(p=>new RegionRoutePoint(p.X,p.Z)).ToList();Assert.NotEmpty(s.RouteWaypoints[180023]);
   var editable=f.World.Routes(s).Single(r=>r.Destination==180023);Assert.Equal(original.Duration,editable.Duration);Assert.Equal(SessionWorldMap.Length(original.Points),SessionWorldMap.Length(editable.Points),3);
   Assert.Equal(s.RouteWaypoints[180023].Count+1,editable.WaypointSegments.Length);
   for(int i=0;i<s.RouteWaypoints[180023].Count;i++){var point=s.RouteWaypoints[180023][i];Assert.Equal((float)point.X,editable.WaypointSegments[i][^1].X);Assert.Equal((float)point.Z,editable.WaypointSegments[i+1][0].Z);}
   s.RouteWaypoints[180023].RemoveAt(0);Assert.Equal(5,f.World.Routes(s).Length);
  }finally{Directory.Delete(f.Directory,true);}
 }
 [Fact] public void ManualRoutePointsPersistAndGuideBothSafeLanes()
 {
  var f=Fixture();try{
   var s=Settings();s.X=-10;s.Z=0;s.Rotation=90;s.RouteWaypoints[180023]=new(){new(-5,5)};
   var copy=s.Copy();copy.RouteWaypoints[180023].Add(new(-3,5));Assert.Single(s.RouteWaypoints[180023]);
   var saved=System.Text.Json.JsonSerializer.Deserialize<CustomSessionSettings>(System.Text.Json.JsonSerializer.Serialize(s))!;Assert.Equal(s.RouteWaypoints[180023],saved.RouteWaypoints[180023]);
   var route=f.World.Routes(saved).Single(r=>r.Destination==180023);var point=new Vector3(-5,-.18f,5);
   Assert.Contains(route.Points,p=>Vector3.Distance(p,point)<.3f);Assert.Contains(route.ReturnPoints,p=>Vector3.Distance(p,point)<.3f);
   Assert.True(SessionWorldMap.Length(route.Points)>Vector3.Distance(route.Points[0],route.Points[^1])+1);
   s.RouteWaypoints[180023]=new(){new(4,5)};var errors=new List<int>();f.World.Routes(s,(id,_)=>errors.Add(id));Assert.Contains(180023,errors);Assert.Throws<InvalidDataException>(()=>f.World.Routes(s));
   s.RouteWaypoints.Remove(180023);Assert.Equal(5,f.World.Routes(s).Length);
  }finally{Directory.Delete(f.Directory,true);}
 }
 [Fact] public void SeaRouteAvoidsContinentAndUsesDirectPathWhenClear()
 {
  Vector3[] vertices=[new(-2,1,-3),new(2,1,-3),new(2,1,3),new(-2,1,3)];var sea=new WorldSeaNavigation(new[]{(vertices,new[]{0,1,2,0,2,3})});
  var path=sea.Route(new(-5,-.18f,0),new(5,-.18f,0));Assert.True(path.Length>2);
  for(int i=1;i<path.Length;i++)for(int j=0;j<=100;j++)Assert.True(sea.IsSea(Vector3.Lerp(path[i-1],path[i],j/100f)));
  Assert.Equal(2,sea.Route(new(-5,-.18f,5),new(5,-.18f,5)).Length);
  Assert.Throws<InvalidDataException>(()=>sea.Route(new(0,-.18f,0),new(5,-.18f,0)));
 }
 [Theory]
 [InlineData("Moderate",180023)] [InlineData("Colony01",180025)] [InlineData("Africa",112132)] [InlineData("Arctic",180045)]
 public void FreshSessionDoesNotInheritVanillaStoryProperties(string biome,int original)
 {
  var f=Fixture();try{
   var v=f.World.Assets[original].Element("Values")!;v.Add(new XElement("QuestManager",new XElement("Quest",123456)),new XElement("UnknownFutureStoryProperty",987654));v.Element("Session")!.Add(new XElement("Undiscover",777),new XElement("SecondPartyReferenceUnlock",888),new XElement("PreloadMemorizationBanks",999));
   var s=Settings();s.Biome=biome;var xml=CustomSessionExport.Assets(s,biome,f.World,f.World.Routes(s));var asset=xml.Descendants("Asset").Single(a=>a.Element("Values")?.Element("Standard")?.Element("GUID")?.Value==s.Guid.ToString());
   Assert.Null(asset.Element("BaseAssetGUID"));Assert.Empty(asset.Descendants("QuestManager"));Assert.Empty(asset.Descendants("UnknownFutureStoryProperty"));Assert.Empty(asset.Descendants("Undiscover"));Assert.Empty(asset.Descendants("SecondPartyReferenceUnlock"));Assert.Empty(asset.Descendants("PreloadMemorizationBanks"));Assert.Equal((s.Guid+1).ToString(),asset.Descendants("MapTemplate").Single().Value);Assert.Equal("0",asset.Descendants("DefaultLockedState").Single().Value);
  }finally{Directory.Delete(f.Directory,true);}
 }
 [Fact] public void IndependentLayoutRemovesStoryIslandsAndThirdPartyConfiguration()
 {
  var source=XDocument.Parse("<Content><MapTemplate><Size>2048 2048</Size><PlayableArea>0 0 2048 2048</PlayableArea><RandomlyPlacedThirdParties><Item>123</Item></RandomlyPlacedThirdParties><ElementCount>3</ElementCount><TemplateElement><Element><MapFilePath>story.a7m</MapFilePath></Element></TemplateElement><TemplateElement><ElementType>1</ElementType><Element><Position>100 100</Position><IslandLabel>story</IslandLabel><Config><Type><id>ThirdParty</id></Type></Config></Element></TemplateElement><TemplateElement><ElementType>1</ElementType><Element><Position>400 400</Position><Size>Large</Size><IslandLabel>islandtool_extended</IslandLabel></Element></TemplateElement></MapTemplate></Content>");
  var clean=CustomSessionExport.CleanLayout(source);Assert.Empty(clean.Descendants("MapFilePath"));Assert.Empty(clean.Descendants("RandomlyPlacedThirdParties").Elements());Assert.Equal("2",clean.Descendants("ElementCount").Single().Value);Assert.Equal("islandtool_extended",clean.Descendants("IslandLabel").Single().Value);Assert.All(clean.Descendants("id"),id=>Assert.Equal("Normal",id.Value));Assert.True(XNode.DeepEquals(clean,CustomSessionExport.CleanLayout(clean)));Assert.Single(source.Descendants("MapFilePath"));
 }
}
