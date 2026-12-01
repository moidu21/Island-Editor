using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
namespace Anno1800IslandTool.Pipeline.Services;

public sealed class SessionWorldMap
{
 public const string WorldFile="data/graphics/ui/3d_objects/world_map/world_map_01.fc";
 public const string WorldModel="data/graphics/ui/3d_objects/world_map/world_map_01.cfg";
 public WorldSeaNavigation? Navigation {get;set;}
 public HashSet<int> AssetIds {get;}=new();
 public Dictionary<int,XElement> Assets {get;}=new();
 public Dictionary<int,Vector3> Ports {get;}=new();
 public List<(string Name,Vector3[] Points)> Splines {get;}=new();
 public Dictionary<int,string> ModOrigins {get;}=new();
 public List<string> Diagnostics {get;}=new();
 public Dictionary<int,Quaternion> Orientations {get;}=new();
 public XElement Native {get;}
 public SessionWorldMap(string assets,string world)
 {
  using(var reader=XmlReader.Create(assets,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit}))
  while(!reader.EOF){if(reader.NodeType!=XmlNodeType.Element||reader.Name!="Asset"){reader.Read();continue;}var a=(XElement)XNode.ReadFrom(reader);if(int.TryParse(a.Element("Values")?.Element("Standard")?.Element("GUID")?.Value,out int assetId))AssetIds.Add(assetId);string t=a.Element("Template")?.Value??"";if((t.StartsWith("Session")||t is "MapTemplate" or "ExpeditionSlot"||a.Element("Values")?.Element("Standard")?.Element("GUID")?.Value=="180036")&&int.TryParse(a.Element("Values")?.Element("Standard")?.Element("GUID")?.Value,out int id))Assets[id]=a;}
  string text=Regex.Replace(File.ReadAllText(world),"<ApproximationMapping>.*?</ApproximationMapping>","<ApproximationMapping/>",RegexOptions.Singleline);
  Native=XElement.Parse("<Root>"+text+"</Root>");
  Rebuild();
  if(Ports.Count<5||Splines.Count==0)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Carte du monde incomplète."));
 }
 public void Rebuild()
 {
  Ports.Clear();Orientations.Clear();Splines.Clear();
  foreach(var g in Native.Element("DummyRoot")!.Element("Groups")!.Elements("i"))
   if(int.TryParse((g.Element("Name")?.Value??"").Split('_')[0],out int id)&&Assets.TryGetValue(id,out var asset)&&(asset.Element("Values")?.Element("Session") is not null || asset.Element("Template")?.Value=="ExpeditionSlot")&&g.Element("Dummies")?.Element("i") is XElement d&&d.Element("Position") is XElement p)
   {Ports[id]=Point(p);var o=d.Element("Orientation");float N(string k,float fallback=0)=>float.TryParse(o?.Element(k)?.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out var n)?n:fallback;var q=new Quaternion(N("x"),N("y"),N("z"),N("w",1));Orientations[id]=q.LengthSquared()>0?Quaternion.Normalize(q):Quaternion.Identity;}
  foreach(var v in Native.Element("SplineData")!.Elements("v"))
  {var points=v.Element("ApproximationPoints")?.Elements("i").Select(Point).ToArray()??[];if(points.Length>=2){string name=v.Element("Name")!.Value;Splines.RemoveAll(s=>s.Name==name);Splines.Add((name,points));}}
 }
 public string Model(int id)=>Assets[id].Element("Values")?.Element("Session")?.Element("WorldMapAsset")?.Value??"data/graphics/ui/3d_objects/world_map/clickable_moderate_01.cfg";
 public int Prototype(int id)=>new[]{180023,180025,110934,180045,112132}.FirstOrDefault(v=>Model(v)==Model(id),180023);
 public Vector3 Dock(int id)
 {
  var endpoint=Splines.FirstOrDefault(s=>s.Name.EndsWith("_"+id,StringComparison.Ordinal)).Points;
  if(endpoint is not null&&Vector3.Distance(endpoint[^1],Ports[id])>.1f)return endpoint[^1];
  var offset=Vector3.Transform(LocalDock(Prototype(id)),Orientations[id]);offset.Y=0;return new(Ports[id].X+offset.X,-.18f,Ports[id].Z+offset.Z);
 }
 Vector3 LocalDock(int id)
 {
  var points=Splines.FirstOrDefault(s=>s.Name.EndsWith("_"+id,StringComparison.Ordinal)).Points;
  var offset=points is null?new Vector3(0,0,1):points[^1]-Ports[id];offset.Y=0;
  if(offset.Length()<.1f)offset=new(0,0,1);
  return Vector3.Transform(offset,Quaternion.Inverse(Orientations[id]));
 }
 public void SetMaritimeFace(CustomSessionSettings s)
 {
  var local=LocalDock(CustomSessionExport.BaseSession(string.IsNullOrEmpty(s.Biome)?"Moderate":s.Biome));
  s.MaritimeFaceAngle=Math.Atan2(local.X,local.Z)*180/Math.PI;
 }
 public Vector3 Dock(CustomSessionSettings s)
 {var offset=Vector3.Transform(LocalDock(CustomSessionExport.BaseSession(string.IsNullOrEmpty(s.Biome)?"Moderate":s.Biome)),Quaternion.CreateFromAxisAngle(Vector3.UnitY,(float)(s.Rotation*Math.PI/180)));return new((float)s.X+offset.X,-.18f,(float)s.Z+offset.Z);}
 // Circumscribed arcs prevent connector chords from crossing the dock footprint.
 static Vector3[] AvoidPort(IEnumerable<Vector3> input,Vector3 center,float radius)
 {
  center.Y=-.18f;var source=input.Where(p=>Vector3.Distance(p,center)>=radius).ToArray();if(source.Length<2)return source;var output=new List<Vector3>{source[0]};
  for(int i=1;i<source.Length;i++)
  {
   var a=output[^1];var b=source[i];var delta=b-a;float len=delta.LengthSquared();float t=len>0?Math.Clamp(Vector3.Dot(center-a,delta)/len,0,1):0;
   if(Vector3.Distance(a+delta*t,center)<radius&&Vector3.Distance(a,center)>=radius&&Vector3.Distance(b,center)>=radius)
   {
    float aa=MathF.Atan2(a.Z-center.Z,a.X-center.X),bb=MathF.Atan2(b.Z-center.Z,b.X-center.X);float turn=MathF.IEEERemainder(bb-aa,MathF.Tau);int steps=Math.Max(1,(int)Math.Ceiling(Math.Abs(turn)/.15));float outer=radius/MathF.Cos(.15f)+.03f;
    for(int j=0;j<=steps;j++){float angle=aa+turn*j/steps;output.Add(center+new Vector3(MathF.Cos(angle)*outer,0,MathF.Sin(angle)*outer));}
   }
   output.Add(b);
  }
  return output.ToArray();
 }
 public static Vector3 Point(XElement p)=>new(float.Parse(p.Element("x")!.Value,CultureInfo.InvariantCulture),float.Parse(p.Element("y")!.Value,CultureInfo.InvariantCulture),float.Parse(p.Element("z")!.Value,CultureInfo.InvariantCulture));
 public static double Length(IReadOnlyList<Vector3> p)=>Enumerable.Range(1,p.Count-1).Sum(i=>(double)Vector3.Distance(p[i-1],p[i]));
 public string Name(int id)=>id switch {180023=>Anno1800IslandTool.Core.Localization.TextCatalog.T("Ancien Monde"),180025=>Anno1800IslandTool.Core.Localization.TextCatalog.T("Nouveau Monde"),110934=>Anno1800IslandTool.Core.Localization.TextCatalog.T("Cap Trelawney"),180045=>Anno1800IslandTool.Core.Localization.TextCatalog.T("Arctique"),112132=>"Enbesa",_=>Assets[id].Element("Values")?.Element("Text")?.Element("LocaText")?.Element("English")?.Element("Text")?.Value??Assets[id].Element("Values")?.Element("Standard")?.Element("Name")?.Value??id.ToString()};
 public IEnumerable<(string Path,string Name)> Maps(string region)=>Assets.Values.Where(a=>a.Element("Template")?.Value=="MapTemplate"&&a.Element("Values")?.Element("MapTemplate")?.Element("TemplateRegion")?.Value==region).Select(a=>(Path:a.Element("Values")!.Element("MapTemplate")!.Element("TemplateFilename")?.Value??"",Name:a.Element("Values")!.Element("Standard")!.Element("Name")!.Value)).Where(a=>a.Path.Contains("/sessions/maps/")&&!a.Path.Contains("scenario")).OrderBy(a=>a.Name);
 public sealed record Route(int Destination,Vector3[] Points,int Duration,string Direction,string ReturnDirection){public Vector3[] ReturnPoints {get;init;}=[];public Vector3[] CenterPoints {get;init;}=[];public Vector3[][] WaypointSegments {get;init;}=[];}
 // Short water-only routes; vanilla distances and durations calibrate travel speed.
 public Route[] Routes(CustomSessionSettings s,Action<int,string>? reportFailure=null)
 {
  var start=Dock(s);var origin=new Vector3((float)s.X,-.18f,(float)s.Z);var outward=Vector3.Normalize(start-origin);var gate=start+outward*.8f;var rates=new List<double>();
  foreach(var spline in Splines)
  {var ids=spline.Name.Split('_');if(ids.Length!=2||!int.TryParse(ids[0],out int from)||!int.TryParse(ids[1],out int to)||ModOrigins.ContainsKey(from)||ModOrigins.ContainsKey(to)||!Assets.TryGetValue(from,out var a))continue;var item=a.Descendants("TransferData").Elements("Item").FirstOrDefault(i=>i.Element("Session")?.Value==to.ToString());if(int.TryParse(item?.Element("Duration")?.Value,out int ms)&&ms>=60000&&Length(spline.Points)>1)rates.Add(ms/Length(spline.Points));}
  if(rates.Count==0)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Aucun temps de voyage vanilla disponible."));rates.Sort();double rate=rates[rates.Count/2];
  var result=new List<Route>();
  var navigation=Navigation??new WorldSeaNavigation([]);
  // Expedition/unlock markers overlap real ports but are not physical trading posts.
  var destinations=Ports.Where(p=>p.Key!=s.Guid && Assets.TryGetValue(p.Key,out var asset) && asset.Element("Values")?.Element("Session") is not null).ToArray();
  var footprints=destinations.Select(p=>
  {
   var center=p.Value;center.Y=-.18f;
   var dock=Dock(p.Key);dock.Y=-.18f;
   return (Id:p.Key,Center:center,Radius:Math.Max(.5f,Vector3.Distance(dock,center))+.25f);
  }).ToArray();
  foreach(var port in destinations.OrderBy(p=>p.Key))
  {
   try
   {
   Vector3[] best;
   var dock=Dock(port.Key);var center=port.Value;center.Y=-.18f;dock.Y=-.18f;
   float portRadius=Vector3.Distance(dock,center)*.95f;
   // Third-party ports remain obstacles for the entire route, including the
   // connectors and the separated return lane. Only the two endpoints are exempt
   // from this extra margin; their own footprints still protect their landward side.
   var obstacles=footprints.Where(p=>p.Id!=port.Key).Select(p=>(p.Center,p.Radius))
       .Concat(new[]{(origin,Vector3.Distance(start,origin)*.95f),(center,portRadius)}).ToArray();
   var departure=navigation.Quay(origin,start,.2f);dock=navigation.Quay(center,dock,.2f);
   var departureDirection=outward;
   if(s.RouteDepartures.TryGetValue(port.Key,out var departurePoint))
   {
    if(!double.IsFinite(departurePoint.X)||!double.IsFinite(departurePoint.Z)||Math.Abs(departurePoint.X)>=48||Math.Abs(departurePoint.Z)>=48)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Point de départ maritime invalide."));
    departure=new((float)departurePoint.X,-.18f,(float)departurePoint.Z);
    if(Vector3.Distance(departure,origin)<.01f||!navigation.ClearSegment(departure,departure,0,obstacles))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Point de départ maritime invalide."));
    departureDirection=Vector3.Normalize(departure-origin);
   }
   if(s.RouteArrivals.TryGetValue(port.Key,out var arrival))
   {
    if(!double.IsFinite(arrival.X)||!double.IsFinite(arrival.Z)||Math.Abs(arrival.X)>=48||Math.Abs(arrival.Z)>=48)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Point d’arrivée maritime invalide."));
    dock=new((float)arrival.X,-.18f,(float)arrival.Z);
    if(Vector3.Distance(dock,center)<.01f||!navigation.ClearSegment(dock,dock,0,obstacles))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Point d’arrivée maritime invalide."));
   }

   var leave=departure+departureDirection*.4f;var arrive=dock+Vector3.Normalize(dock-center)*.4f;
    if(!navigation.ClearSegment(departure,leave,0,obstacles)||!navigation.ClearSegment(arrive,dock,0,obstacles))
        throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("L’accès maritime est bloqué par un autre comptoir. Déplacez ou tournez le comptoir."));
    var controls=s.RouteWaypoints.GetValueOrDefault(port.Key)??new List<RegionRoutePoint>();
    if(controls.Count>4096||controls.Any(p=>!double.IsFinite(p.X)||!double.IsFinite(p.Z)||Math.Abs(p.X)>=48||Math.Abs(p.Z)>=48))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Points de passage maritimes invalides."));
    var anchors=new[]{leave}.Concat(controls.Select(p=>new Vector3((float)p.X,-.18f,(float)p.Z))).Append(arrive).ToArray();
    var middle=new List<Vector3>();var editableSegments=new List<Vector3[]>();
    for(int i=1;i<anchors.Length;i++){var segment=navigation.RouteWithClearance(anchors[i-1],anchors[i],.2f,obstacles);middle.AddRange(i==1?segment:segment.Skip(1));IEnumerable<Vector3> editable=segment;if(i==1)editable=editable.Prepend(departure);if(i==anchors.Length-1)editable=editable.Append(dock);editableSegments.Add(editable.ToArray());}

    best=new[]{departure}.Concat(middle).Append(dock).ToArray();
   bool Clear(Vector3 a,Vector3 b)=>navigation.ClearSegment(a,b,0,obstacles);
   var lanes=SeaTrafficLanes.Create(best,Clear);
   double length=(Length(lanes.Outbound)+Length(lanes.Inbound))/2;int duration=(int)(Math.Clamp(Math.Round(length*rate/5000)*5000,30000,1800000));
   result.Add(new(port.Key,lanes.Outbound,duration,TravelDirection(start,port.Value),TravelDirection(port.Value,start)){ReturnPoints=lanes.Inbound,CenterPoints=best,WaypointSegments=editableSegments.ToArray()});
   }
   catch(InvalidDataException ex){if(reportFailure is null)throw new InvalidDataException(Name(port.Key)+" : "+ex.Message,ex);reportFailure(port.Key,Name(port.Key)+" : "+ex.Message);}
  }
  return result.ToArray();
 }
 public static string TravelDirection(Vector3 a,Vector3 b)=>(b.Z<a.Z?"North":"South")+(b.X>a.X?"West":"East");
 public static XElement Vector(string name,Vector3 p)=>new(name,new XElement("x",p.X.ToString("F6",CultureInfo.InvariantCulture)),new XElement("y",p.Y.ToString("F6",CultureInfo.InvariantCulture)),new XElement("z",p.Z.ToString("F6",CultureInfo.InvariantCulture)));
 public XElement Patch(CustomSessionSettings s,Route[] routes)
 {
  var used=Native.Descendants("Id").Select(n=>int.TryParse(n.Value,out int value)?value:0).ToHashSet();
  int Allocate(string name){uint hash=2166136261;foreach(char c in s.Guid+":"+name)hash=unchecked((hash^c)*16777619);int id=(int)(hash&0x7fffffff);while(id==0||!used.Add(id))id=id==int.MaxValue?1:id+1;return id;}
  var position=new Vector3((float)s.X,-.18f,(float)s.Z);double radians=s.Rotation*Math.PI/180;var q=Quaternion.CreateFromAxisAngle(Vector3.UnitY,(float)radians);
  var dummy=new XElement("i",new XElement("hasValue",1),new XElement("Name",s.Guid+"_0"),Vector("Position",position),new XElement("Orientation",new XElement("w",q.W),new XElement("x",0),new XElement("y",q.Y),new XElement("z",0)),Vector("Extents",new(.1f)),new XElement("RotationY",-radians),new XElement("Id",Allocate("port")),new XElement("HeightAdaptationMode",1));
  var group=new XElement("i",new XElement("hasValue",1),new XElement("Name",s.Guid),new XElement("Groups"),new XElement("Dummies",dummy),new XElement("Id",Allocate("group")));
  var splines=new XElement("ModOp",new XAttribute("Type","add"),new XAttribute("Path","/SplineData"));
  foreach(var route in routes)foreach(bool reverse in new[]{false,true})
  {
   var name=reverse?$"{route.Destination}_{s.Guid}":$"{s.Guid}_{route.Destination}";var points=reverse?route.ReturnPoints:route.Points;
   splines.Add(new XElement("k",name),new XElement("v",new XElement("Name",name),new XElement("ApproximationMapping"),new XElement("hasValue",1),new XElement("Id",Allocate(name)),new XElement("Closed",0),new XElement("SegmentLength","0.250000"),new XElement("ApproximationPoints",points.Select(p=>Vector("i",p))),new XElement("ControlPoints",points.Select(p=>Vector("i",p)))));
  }
  return new XElement("ModOps",new XElement("ModOp",new XAttribute("Type","add"),new XAttribute("Path","/DummyRoot/Groups"),group),splines);
 }
}
