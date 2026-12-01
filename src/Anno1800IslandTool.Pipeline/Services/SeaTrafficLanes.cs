using System.Numerics;
namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>Opposing right-hand lanes, gently converging only at the quay endpoints.</summary>
public static class SeaTrafficLanes
{
 public const float Offset=.12f;
 public static (Vector3[] Outbound,Vector3[] Inbound) Create(IReadOnlyList<Vector3> center,Func<Vector3,Vector3,bool> clear)
 {
  var points=new List<Vector3>{center[0]};
  for(int i=1;i<center.Count;i++)
  {
   float distance=Vector3.Distance(center[i-1],center[i]);if(distance<.0001f)continue;
   int steps=Math.Max(1,(int)Math.Ceiling(distance/.4f));
   for(int j=1;j<=steps;j++)points.Add(Vector3.Lerp(center[i-1],center[i],(float)j/steps));
  }
  if(points.Count<2)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Trajet maritime trop court."));
  var lengths=new float[points.Count];for(int i=1;i<points.Count;i++)lengths[i]=lengths[i-1]+Vector3.Distance(points[i-1],points[i]);
  Vector3[] Lane(float offset)
  {
   var lane=points.ToArray();
   for(int i=1;i<lane.Length-1;i++)
   {
    var a=Vector3.Normalize(points[i]-points[i-1]);var b=Vector3.Normalize(points[i+1]-points[i]);
    var normal=new Vector3(-a.Z-b.Z,0,a.X+b.X);if(normal.LengthSquared()<1e-8)continue;normal=Vector3.Normalize(normal);
    float divisor=Math.Max(.5f,Vector3.Dot(normal,new(-a.Z,0,a.X)));
    float fade=Math.Clamp(Math.Min(lengths[i],lengths[^1]-lengths[i])/.6f,0,1);
    lane[i]+=normal*(offset*fade/divisor);
   }
   return lane;
  }
  // Reduce spacing in restricted water, never move a lane over land or through a port.
  foreach(float width in new[]{Offset,.09f,.06f,.03f,.015f})
  {
   var outbound=Lane(width);var inbound=Lane(-width);
   bool Safe(Vector3[] lane)=>Enumerable.Range(1,lane.Length-1).All(i=>clear(lane[i-1],lane[i]));
   if(!Safe(outbound)||!Safe(inbound)||Cross(outbound,inbound))continue;
   Array.Reverse(inbound);return(outbound,inbound);
  }
  throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Pas assez de place pour séparer les voies maritimes en sécurité. Déplacez ou tournez le comptoir."));
 }
 static bool Cross(Vector3[] a,Vector3[] b)
 {
  static float Side(Vector3 p,Vector3 q,Vector3 r)=>(q.X-p.X)*(r.Z-p.Z)-(q.Z-p.Z)*(r.X-p.X);
  for(int i=1;i<a.Length;i++)for(int j=1;j<b.Length;j++)
   if(Side(a[i-1],a[i],b[j-1])*Side(a[i-1],a[i],b[j])< -1e-10f&&Side(b[j-1],b[j],a[i-1])*Side(b[j-1],b[j],a[i])< -1e-10f)return true;
  return false;
 }
}
