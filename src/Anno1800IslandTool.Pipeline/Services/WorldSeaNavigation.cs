using System.Numerics;
namespace Anno1800IslandTool.Pipeline.Services;

// A* on the native world terrain, followed by visibility shortcuts. No vanilla-lane bias.
public sealed class WorldSeaNavigation
{
 public const float Step=.2f,Min=-48;const int Size=481;
 readonly bool[] land=new bool[Size*Size];
 public WorldSeaNavigation(IEnumerable<(Vector3[] Vertices,int[] Indices)> meshes)
 {
  foreach(var (vertices,indices) in meshes)for(int t=0;t+2<indices.Length;t+=3)
  {
   var a=vertices[indices[t]];var b=vertices[indices[t+1]];var c=vertices[indices[t+2]];
   if(Math.Max(a.Y,Math.Max(b.Y,c.Y))<-.175f)continue;
   int x0=Grid(Math.Min(a.X,Math.Min(b.X,c.X))),x1=Grid(Math.Max(a.X,Math.Max(b.X,c.X))+Step);
   int z0=Grid(Math.Min(a.Z,Math.Min(b.Z,c.Z))),z1=Grid(Math.Max(a.Z,Math.Max(b.Z,c.Z))+Step);
   float det=(b.Z-c.Z)*(a.X-c.X)+(c.X-b.X)*(a.Z-c.Z);if(Math.Abs(det)<1e-8)continue;
   for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)
   {float px=Min+x*Step,pz=Min+z*Step,u=((b.Z-c.Z)*(px-c.X)+(c.X-b.X)*(pz-c.Z))/det,v=((c.Z-a.Z)*(px-c.X)+(a.X-c.X)*(pz-c.Z))/det;
    if(u>=0&&v>=0&&u+v<=1&&u*a.Y+v*b.Y+(1-u-v)*c.Y>=-.175f)land[z*Size+x]=true;}
  }
  // One cell coastal clearance also covers thin triangles between grid samples.
  var original=(bool[])land.Clone();for(int z=1;z<Size-1;z++)for(int x=1;x<Size-1;x++)if(original[z*Size+x])for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++)land[(z+dz)*Size+x+dx]=true;
 }
 static int Grid(float v)=>Math.Clamp((int)Math.Floor((v-Min)/Step),0,Size-1);
 static int Node(Vector3 p)=>Grid(p.Z)*Size+Grid(p.X);
 static Vector3 Point(int n)=>new(Min+(n%Size+.5f)*Step,-.18f,Min+(n/Size+.5f)*Step);
 public bool IsSea(Vector3 p)=>p.X>Min&&p.Z>Min&&p.X<48&&p.Z<48&&!land[Node(p)];
 public Vector3 Quay(Vector3 center,Vector3 dock,float clearance=0)
 {
  var dir=dock-center;dir.Y=0;dir=Vector3.Normalize(dir);dock.Y=-.18f;
  for(int i=0;i<20;i++){if(ClearSegment(dock,dock+dir*.4f,clearance))return dock;dock+=dir*Step;}
  throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Le côté maritime de ce comptoir est bloqué par les terres. Déplacez-le ou tournez-le."));
 }
 public bool ClearSegment(Vector3 a,Vector3 b,float clearance=0,params (Vector3 Center,float Radius)[] obstacles)
 {
   if(!IsSea(a)||!IsSea(b))return false;var delta=b-a;
   foreach(var o in obstacles){float t=delta.LengthSquared()>0?Math.Clamp(Vector3.Dot(o.Center-a,delta)/delta.LengthSquared(),0,1):0;var nearest=a+delta*t;if(Vector2.Distance(new(nearest.X,nearest.Z),new(o.Center.X,o.Center.Z))<o.Radius+clearance)return false;}
   // Exact intersection with every occupied cell: sampling can miss grazing corners.
   for(int z=Grid(Math.Min(a.Z,b.Z)-clearance);z<=Grid(Math.Max(a.Z,b.Z)+clearance);z++)for(int x=Grid(Math.Min(a.X,b.X)-clearance);x<=Grid(Math.Max(a.X,b.X)+clearance);x++)
   {
    if(!land[z*Size+x])continue;float lo=0,hi=1;
    bool Clip(float start,float d,float min,float max){if(Math.Abs(d)<1e-8)return start>=min&&start<=max;float u=(min-start)/d,v=(max-start)/d;if(u>v)(u,v)=(v,u);lo=Math.Max(lo,u);hi=Math.Min(hi,v);return lo<=hi;}
    if(Clip(a.X,delta.X,Min+x*Step-clearance,Min+(x+1)*Step+clearance)&&Clip(a.Z,delta.Z,Min+z*Step-clearance,Min+(z+1)*Step+clearance))return false;
   }
   return true;
 }
 public Vector3[] Route(Vector3 from,Vector3 to,params (Vector3 Center,float Radius)[] obstacles)=>RouteWithClearance(from,to,0,obstacles);
 public Vector3[] RouteWithClearance(Vector3 from,Vector3 to,float clearance,params (Vector3 Center,float Radius)[] obstacles)
 {
  bool Free(Vector3 p)=>ClearSegment(p,p,clearance,obstacles);
  bool Clear(Vector3 a,Vector3 b)=>ClearSegment(a,b,clearance,obstacles);

  if(!Free(from)||!Free(to))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Une arrivée maritime se trouve sur les terres ou trop près d’un comptoir."));
  if(Clear(from,to))return [from,to];
  int start=Node(from),end=Node(to);var distance=new float[land.Length];Array.Fill(distance,float.PositiveInfinity);var previous=new int[land.Length];Array.Fill(previous,-1);var done=new bool[land.Length];var queue=new PriorityQueue<int,float>();distance[start]=0;queue.Enqueue(start,0);
  while(queue.TryDequeue(out int current,out _))
  {
   if(done[current])continue;done[current]=true;if(current==end)break;int x=current%Size,z=current/Size;
   for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++)
   {if(dx==0&&dz==0)continue;int nx=x+dx,nz=z+dz;if(nx<0||nz<0||nx>=Size||nz>=Size)continue;int next=nz*Size+nx;
    if(done[next]||!Free(Point(next))||!Clear(Point(current),Point(next)))continue;
    float cost=distance[current]+(dx!=0&&dz!=0?1.41421356f:1)*Step;if(cost>=distance[next])continue;
    previous[next]=current;distance[next]=cost;queue.Enqueue(next,cost+Vector3.Distance(Point(next),Point(end)));}
  }
  if(!done[end])throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Aucun passage maritime trouvé entre ces comptoirs."));
  var path=new List<Vector3>{to};for(int n=end;n!=start;n=previous[n]){if(n<0)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Trajet maritime incomplet."));path.Add(Point(n));}path.Add(from);path.Reverse();
  var result=new List<Vector3>{from};for(int i=0;i<path.Count-1;){int j=path.Count-1;while(j>i+1&&!Clear(path[i],path[j]))j--;result.Add(path[j]);i=j;}return result.ToArray();
 }
 public static WorldSeaNavigation Load(string dataRoot,CancellationToken token)
 {
  var meshes=new List<(Vector3[],int[])>();var cache=new Dictionary<string,PreviewRdmMesh>();
  foreach(var part in PreviewSceneReader.Model(dataRoot,SessionWorldMap.WorldModel,token))
  {
   if(Path.GetFileName(part.Mesh).StartsWith("world_water",StringComparison.OrdinalIgnoreCase)||Path.GetFileName(part.Mesh).Contains("cloud",StringComparison.OrdinalIgnoreCase))continue;
   token.ThrowIfCancellationRequested();if(!cache.TryGetValue(part.Mesh,out var mesh))cache[part.Mesh]=mesh=part.GeneratedMesh??PreviewRdmReader.ReadAll(File.ReadAllBytes(part.Mesh));
   meshes.Add((mesh.Positions.Select(p=>Vector3.Transform(p,part.Transform)).ToArray(),mesh.Parts.Where(p=>p.Material==part.Material).SelectMany(p=>mesh.Indices.Skip(p.Start).Take(p.Count)).ToArray()));
  }
  return new(meshes);
 }
}
