using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;
namespace Anno1800IslandTool.Pipeline.Services;
public sealed class WorldMachineRelief
{
 static readonly System.Runtime.CompilerServices.ConditionalWeakTable<WorldMachineReliefState,WorldMachineRelief> Cache=new();
 public static WorldMachineRelief FromState(WorldMachineReliefState state)=>Cache.GetValue(state,s=>new(s));
 public WorldMachineReliefState State {get;}
 readonly System.Collections.Concurrent.ConcurrentDictionary<int,WorldMachineRelief> levels=new();
 public WorldMachineRelief(WorldMachineReliefState state){State=state;if(state.Width<2||state.Height<2||state.Samples.Length!=(long)state.Width*state.Height)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Relief : dimensions invalides."));}
 public static WorldMachineRelief Read(byte[] bytes,double seaLevel=20)
 {
  if(bytes.Length<33||!bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Relief : PNG invalide."));
  int width=0,height=0;bool end=false,header=false;using var compressed=new MemoryStream();
  for(int at=8;at<bytes.Length;){if(at>bytes.Length-12)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Relief : PNG tronqué."));int length=BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(at));if(length<0||length>bytes.Length-at-12)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Relief : bloc PNG tronqué."));var type=System.Text.Encoding.ASCII.GetString(bytes,at+4,4);var data=bytes.AsSpan(at+8,length);uint crc=0xffffffff;foreach(byte b in bytes.AsSpan(at+4,length+4)){crc^=b;for(int bit=0;bit<8;bit++)crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0);}if((crc^0xffffffff)!=BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at+8+length)))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Relief : CRC PNG invalide."));
   if(!header&&type!="IHDR")throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Relief : entête PNG absent."));
   switch(type){case "IHDR":if(header||length!=13||data[8]!=16||data[9]!=0||data[10]!=0||data[11]!=0||data[12]!=0)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Relief : PNG monochrome 16 bits non entrelacé requis (pas de PNG 8 bits/RGB)."));width=BinaryPrimitives.ReadInt32BigEndian(data);height=BinaryPrimitives.ReadInt32BigEndian(data[4..]);if(width<2||height<2||width!=height||width>8193)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Relief : image carrée de 2 à 8193 pixels requise."));header=true;break;
   case "gAMA":case "sRGB":case "iCCP":throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Relief : données linéaires requises, sans gamma ni profil couleur."));
   case "IDAT":compressed.Write(data);break;case "IEND":end=true;break;}
   at+=length+12;if(end)break;
  }
  if(!end||compressed.Length==0)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Relief : PNG incomplet."));compressed.Position=0;using var z=new ZLibStream(compressed,CompressionMode.Decompress);int stride=checked(width*2);var row=new byte[stride];var previous=new byte[stride];var samples=new ushort[checked(width*height)];
  static int Paeth(int a,int b,int c){int p=a+b-c,pa=Math.Abs(p-a),pb=Math.Abs(p-b),pc=Math.Abs(p-c);return pa<=pb&&pa<=pc?a:pb<=pc?b:c;}
  for(int y=0;y<height;y++){int filter=z.ReadByte();if(filter<0||filter>4)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Relief : filtre PNG invalide."));z.ReadExactly(row);for(int i=0;i<stride;i++){int a=i>=2?row[i-2]:0,b=previous[i],c=i>=2?previous[i-2]:0;row[i]=unchecked((byte)(row[i]+(filter switch{1=>a,2=>b,3=>(a+b)/2,4=>Paeth(a,b,c),_=>0})));}for(int x=0;x<width;x++)samples[y*width+x]=BinaryPrimitives.ReadUInt16BigEndian(row.AsSpan(x*2));(row,previous)=(previous,row);}if(z.ReadByte()!=-1)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Relief : données supplémentaires inattendues."));return new(new(){Width=width,Height=height,Samples=samples,SeaOffsetMetres=-seaLevel});
 }
 public float Sample(double u,double v){double x=Math.Clamp(u,0,1)*(State.Width-1),y=Math.Clamp(v,0,1)*(State.Height-1);int a=(int)x,b=(int)y,c=Math.Min(a+1,State.Width-1),d=Math.Min(b+1,State.Height-1);double tx=x-a,ty=y-b;double q=(State.Samples[b*State.Width+a]*(1-tx)+State.Samples[b*State.Width+c]*tx)*(1-ty)+(State.Samples[d*State.Width+a]*(1-tx)+State.Samples[d*State.Width+c]*tx)*ty;return (float)(q*State.ScaleMetres/65535+State.SeaOffsetMetres);}
 internal readonly record struct AxisTap(int First, int Next, double Fraction);

 internal static AxisTap Tap(double normalized, int length)
 {
     // Clamp each axis independently, including its last lattice node.
     double position = Math.Clamp(normalized, 0, 1) * (length - 1);
     int first = (int)position;
     return new(first, Math.Min(first + 1, length - 1), position - first);
 }

 internal float Sample(AxisTap x, AxisTap y)
 {
     var samples = State.Samples;
     int top = y.First * State.Width, bottom = y.Next * State.Width;
     double tx = x.Fraction, ty = y.Fraction;
     double q = (samples[top+x.First]*(1-tx) + samples[top+x.Next]*tx)*(1-ty)
              + (samples[bottom+x.First]*(1-tx) + samples[bottom+x.Next]*tx)*ty;
     return (float)(q * State.ScaleMetres / 65535 + State.SeaOffsetMetres);
 }
 public Vector3 Normal(double u,double v,int size){double du=1d/(State.Width-1),dv=1d/(State.Height-1);double left=Math.Max(0,u-du),right=Math.Min(1,u+du),top=Math.Max(0,v-dv),bottom=Math.Min(1,v+dv);return Vector3.Normalize(new((float)((Sample(left,v)-Sample(right,v))/((right-left)*size)),1,(float)((Sample(u,top)-Sample(u,bottom))/((bottom-top)*size))));}
 public WorldMachineRelief Level(int lod){int level=Math.Max(0,lod-2);if(level==0)return this;if(levels.TryGetValue(level,out var ready))return ready;lock(levels){if(levels.TryGetValue(level,out var found))return found;var prev=Level(lod-1);int w=(prev.State.Width-1+1)/2+1,h=(prev.State.Height-1+1)/2+1;var data=new ushort[w*h];for(int y=0;y<h;y++)for(int x=0;x<w;x++){double sum=0,total=0;double u=x/(double)(w-1),v=y/(double)(h-1);for(int j=-1;j<=1;j++)for(int i=-1;i<=1;i++){int weight=(i==0?2:1)*(j==0?2:1);sum+=(prev.Sample(u+i/(double)(prev.State.Width-1),v+j/(double)(prev.State.Height-1))-State.SeaOffsetMetres)*65535/State.ScaleMetres*weight;total+=weight;}data[y*w+x]=(ushort)Math.Clamp(Math.Round(sum/total),0,65535);}return levels[level]=new(new(){Width=w,Height=h,Samples=data,SeaOffsetMetres=State.SeaOffsetMetres,ScaleMetres=State.ScaleMetres});}}
 // A level is immutable after import. Use the same sampled, quantized vertices
 // as the mesh, including the original floating-point rounding at lattice nodes.
 private float[]? quantizedHeights;
 internal float[] QuantizedHeights()
 {
     if (Volatile.Read(ref quantizedHeights) is { } cached) return cached;
     lock (levels)
     {
         if (quantizedHeights is not null) return quantizedHeights;
         int width = State.Width, height = State.Height;
         var values = new float[checked(width * height)];
         for (int y = 0; y < height; y++)
         for (int x = 0; x < width; x++)
             values[y * width + x] = MathF.Round(Sample(x / (double)(width - 1), y / (double)(height - 1)) * 256) / 256;
         Volatile.Write(ref quantizedHeights, values);
         return values;
     }
 }
 public float BaselineMesh(double u, double v, int lod)
 {
     return Level(lod).SampleQuantizedMesh(u, v);
 }
 internal float SampleQuantizedMesh(double u, double v)
 {
     int width = State.Width, height = State.Height;
     var x = MeshTap(u, width);
     var y = MeshTap(v, height);
     return InterpolateMesh(QuantizedHeights(), width, y.Index * width + x.Index, x.Fraction, y.Fraction);
 }
 internal static (int Index, float Fraction) MeshTap(double normalized, int length)
 {
     double position = Math.Clamp(normalized, 0, 1) * (length - 1);
     int first = Math.Min((int)position, length - 2);
     return (first, (float)(position - first));
 }
 internal static float InterpolateMesh(float[] values, int width, int i, float tx, float ty)
 {
     float tl = values[i], tr = values[i + 1], bl = values[i + width], br = values[i + width + 1];
     return tx + ty <= 1 ? tl + (tr - tl) * tx + (bl - tl) * ty : br + (bl - br) * (1 - tx) + (tr - br) * (1 - ty);
 }
 public int GeometryLod(int size,int lod)=>lod+Math.Max(0,(int)Math.Ceiling(Math.Log2(Math.Max(1,(State.Width-1)/(double)(size*2)))));
 public (Vector3[] Positions,List<(int A,int B,int C)> Triangles) Mesh(int size,int lod){var r=Level(GeometryLod(size,lod));int w=r.State.Width,h=r.State.Height;var vertices=new Vector3[w*h];var triangles=new List<(int,int,int)>((w-1)*(h-1)*2);for(int y=0;y<h;y++)for(int x=0;x<w;x++){vertices[y*w+x]=new((float)(x/(double)(w-1)*size*32),r.Sample(x/(double)(w-1),y/(double)(h-1)),(float)(y/(double)(h-1)*size*32));if(x<w-1&&y<h-1){int a=y*w+x;triangles.Add((a,a+w,a+1));triangles.Add((a+1,a+w,a+w+1));}}return(vertices,triangles);}
 public void Validate(WorldMachinePackage source){if(source.Size is not(192 or 320 or 384 or 768)||!float.IsFinite(source.SeaLevel)||Math.Abs(State.SeaOffsetMetres+source.SeaLevel)>.001)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Relief : taille ou niveau de mer incompatible avec le contrat World Machine."));if(State.Samples.Max()*460.8/65535>140.01)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Relief : altitude supérieure au plafond WM de 140 m ; aucune normalisation appliquée."));if(State.Samples.Min()*State.ScaleMetres/65535+State.SeaOffsetMetres< -128 || State.Samples.Max()*State.ScaleMetres/65535+State.SeaOffsetMetres>127.99609375)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Relief : hauteurs hors limites natives Anno après soustraction du niveau de mer ; aucun redimensionnement appliqué."));double worst=0;for(int i=0;i<source.Positions.Count;i+=Math.Max(1,source.Positions.Count/4096)){var p=source.Positions[i];worst=Math.Max(worst,Math.Abs(Sample((p.X-source.Minimum.X)/source.Size,(p.Z-source.Minimum.Z)/source.Size)+source.SeaLevel-p.Y));}if(worst>.05)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.F($"Relief incohérent avec le GLB : écart aux sommets {worst:F4} m (orientation/échelle/export à vérifier)."));}
}

