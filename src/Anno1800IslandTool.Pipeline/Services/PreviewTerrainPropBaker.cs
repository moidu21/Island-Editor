using System.Numerics;
namespace Anno1800IslandTool.Pipeline.Services;

// Read-only approximation of prop_terrain's triplanar albedo. A separate tile
// per triangle avoids overlapping model UVs; native model/terrain data is untouched.
public static class PreviewTerrainPropBaker
{
 public static (PreviewRdmMesh Mesh,PreviewTexture Texture) Bake(PreviewRdmMesh mesh,int material,PreviewTexture terrain,float repetition)
 {
  var source=mesh.Parts.Where(p=>p.Material==material).SelectMany(p=>mesh.Indices.Skip(p.Start).Take(p.Count)).ToArray();
  int triangles=source.Length/3,columns=Math.Max(1,(int)Math.Ceiling(Math.Sqrt(triangles))),tile=12;
  int width=columns*tile,height=Math.Max(1,(triangles+columns-1)/columns)*tile;
  var pixels=new byte[checked(width*height*4)];var positions=new Vector3[source.Length];var normals=new Vector3[source.Length];var uvs=new Vector2[source.Length];
  Vector3 Sample(float u,float v){// A tiny negative coordinate can round its wrapped fraction to exactly 1.
   // Keep the lookup inside the last texel at that seam.
   int x=Math.Clamp((int)MathF.Floor((u-MathF.Floor(u))*terrain.Width),0,terrain.Width-1),y=Math.Clamp((int)MathF.Floor((v-MathF.Floor(v))*terrain.Height),0,terrain.Height-1);int i=(y*terrain.Width+x)*4;return new(terrain.Rgba[i],terrain.Rgba[i+1],terrain.Rgba[i+2]);}
  repetition=Math.Max(.01f,repetition);
  for(int t=0;t<triangles;t++)
  {
   int ox=t%columns*tile,oy=t/columns*tile;
   for(int j=0;j<3;j++){int i=t*3+j;positions[i]=mesh.Positions[source[i]];normals[i]=mesh.Normals[source[i]];}
   uvs[t*3]=new((ox+1.5f)/width,(oy+1.5f)/height);
   uvs[t*3+1]=new((ox+tile-1.5f)/width,(oy+1.5f)/height);
   uvs[t*3+2]=new((ox+1.5f)/width,(oy+tile-1.5f)/height);
   for(int y=0;y<tile;y++)for(int x=0;x<tile;x++)
   {
    float b=Math.Clamp((x-1f)/(tile-3),0,1),c=Math.Clamp((y-1f)/(tile-3),0,1);if(b+c>1){float sum=b+c;b/=sum;c/=sum;}float a=1-b-c;
    var p=(positions[t*3]*a+positions[t*3+1]*b+positions[t*3+2]*c)/repetition;
    var n=Vector3.Abs(normals[t*3]*a+normals[t*3+1]*b+normals[t*3+2]*c);n*=n;n/=Math.Max(.00001f,n.X+n.Y+n.Z);
    var rgb=Sample(p.Z,-p.Y)*n.X+Sample(p.X,-p.Z)*n.Y+Sample(p.X,-p.Y)*n.Z;
    int i=((oy+y)*width+ox+x)*4;pixels[i]=(byte)Math.Clamp(rgb.X,0,255);pixels[i+1]=(byte)Math.Clamp(rgb.Y,0,255);pixels[i+2]=(byte)Math.Clamp(rgb.Z,0,255);pixels[i+3]=255;
   }
  }
  return(new(positions,normals,uvs,Enumerable.Range(0,source.Length).ToArray(),new[]{new PreviewRdmPart(0,source.Length,material)}),new(width,height,pixels,1));
 }
}
