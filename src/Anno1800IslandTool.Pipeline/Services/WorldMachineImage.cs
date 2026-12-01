using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
namespace Anno1800IslandTool.Pipeline.Services;
/// <summary>Non-interlaced 8-bit RGB/RGBA PNG, without colour transforms for data maps.</summary>
public sealed record WorldMachineImage(int Width,int Height,byte[] Rgba)
{
    private static readonly uint[] CrcTable=Enumerable.Range(0,256).Select(i=>{uint c=(uint)i;for(int b=0;b<8;b++)c=(c>>1)^((c&1)!=0?0xedb88320u:0);return c;}).ToArray();
    private static uint UpdateCrc(uint crc,ReadOnlySpan<byte> bytes){foreach(byte b in bytes)crc=(crc>>8)^CrcTable[(crc^b)&255];return crc;}
    /// <summary>Lossless RGB data PNG: no gamma, profile or colour conversion.</summary>
    public byte[] WriteRgb()
    {
        using var output=new MemoryStream();
        output.Write(new byte[]{137,80,78,71,13,10,26,10});
        void Chunk(string type,byte[] data)
        {
            var tag=System.Text.Encoding.ASCII.GetBytes(type);
            var length=new byte[4];BinaryPrimitives.WriteInt32BigEndian(length,data.Length);output.Write(length);output.Write(tag);output.Write(data);
            uint crc=UpdateCrc(UpdateCrc(0xffffffff,tag),data);
            BinaryPrimitives.WriteUInt32BigEndian(length,~crc);output.Write(length);
        }
        var header=new byte[13];BinaryPrimitives.WriteInt32BigEndian(header,Width);BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4),Height);header[8]=8;header[9]=2;Chunk("IHDR",header);
        using var compressed=new MemoryStream();
        using(var z=new ZLibStream(compressed,CompressionLevel.Optimal,true))
        {var row=new byte[Width*3+1];for(int y=0;y<Height;y++){for(int x=0;x<Width;x++)Rgba.AsSpan((y*Width+x)*4,3).CopyTo(row.AsSpan(1+x*3,3));z.Write(row);}}
        Chunk("IDAT",compressed.ToArray());Chunk("IEND",[]);return output.ToArray();
    }
    public static WorldMachineImage Read(byte[] png)
    {
        if(png.Length<33 || !png.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("PNG required"));
        int w=0,h=0,channels=0;bool ended=false;using var packed=new MemoryStream();
        for(int at=8;at+12<=png.Length;)
        {
            int length=BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at,4));
            if(length<0||length>png.Length-at-12)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("PNG chunk length"));
            if(~UpdateCrc(0xffffffff,png.AsSpan(at+4,length+4))!=BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at+8+length,4)))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("PNG CRC mismatch: incomplete or damaged export"));
            string type=System.Text.Encoding.ASCII.GetString(png,at+4,4);
            if(type=="IEND"){if(length!=0)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("PNG end chunk"));ended=true;break;}
            if(type=="IHDR")
            {
                w=BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at+8,4));h=BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at+12,4));
                channels=png[at+17] switch{2=>3,6=>4,_=>0};
                if(w<1||h<1||w>8192||h>8192||png[at+16]!=8||channels==0||png[at+18]!=0||png[at+19]!=0||png[at+20]!=0)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Expected non-interlaced RGB/RGBA 8-bit PNG"));
            }
            else if(type=="IDAT")packed.Write(png,at+8,length);
            at+=length+12;
        }
        if(channels==0||!ended)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("PNG incomplete: header or IEND missing"));
        packed.Position=0;using var z=new ZLibStream(packed,CompressionMode.Decompress);int stride=checked(w*channels);
        var rows=new byte[checked((stride+1)*h)];z.ReadExactly(rows);var decoded=new byte[checked(w*h*channels)];
        int Paeth(int a,int b,int c){int p=a+b-c,pa=Math.Abs(p-a),pb=Math.Abs(p-b),pc=Math.Abs(p-c);return pa<=pb&&pa<=pc?a:pb<=pc?b:c;}
        for(int y=0;y<h;y++)for(int x=0;x<stride;x++)
        {
            int a=x>=channels?decoded[y*stride+x-channels]:0,b=y>0?decoded[(y-1)*stride+x]:0,c=y>0&&x>=channels?decoded[(y-1)*stride+x-channels]:0;
            int predictor=rows[y*(stride+1)] switch{0=>0,1=>a,2=>b,3=>(a+b)/2,4=>Paeth(a,b,c),_=>throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("PNG filter"))};
            decoded[y*stride+x]=unchecked((byte)(rows[y*(stride+1)+1+x]+predictor));
        }
        var rgba=new byte[checked(w*h*4)];for(int i=0;i<w*h;i++){decoded.AsSpan(i*channels,3).CopyTo(rgba.AsSpan(i*4));rgba[i*4+3]=channels==4?decoded[i*4+3]:(byte)255;}
        return new(w,h,rgba);
    }
    public Vector4 Sample(Vector2 uv,bool srgb=false)
    {
        float x=Math.Clamp(uv.X*Width-.5f,0,Width-1),y=Math.Clamp(uv.Y*Height-.5f,0,Height-1);int ix=(int)x,iy=(int)y;
        Vector4 Pixel(int px,int py){int i=(py*Width+px)*4;var p=new Vector4(Rgba[i],Rgba[i+1],Rgba[i+2],Rgba[i+3])/255f;if(srgb){p.X=Linear(p.X);p.Y=Linear(p.Y);p.Z=Linear(p.Z);}return p;}
        return Vector4.Lerp(Vector4.Lerp(Pixel(ix,iy),Pixel(Math.Min(ix+1,Width-1),iy),x-ix),Vector4.Lerp(Pixel(ix,Math.Min(iy+1,Height-1)),Pixel(Math.Min(ix+1,Width-1),Math.Min(iy+1,Height-1)),x-ix),y-iy);
    }
    public static float Linear(float c)=>c<=.04045f?c/12.92f:MathF.Pow((c+.055f)/1.055f,2.4f);
    public static float Srgb(float c)=>c<=.0031308f?12.92f*c:1.055f*MathF.Pow(c,1/2.4f)-.055f;
}

/// <summary>Topmost source triangle, barycentric attributes; no image orientation assumptions.</summary>
public sealed class WorldMachineSampler
{
    private readonly WorldMachinePackage source;
    private readonly List<int>[] bins;
    private readonly WorldMachineImage? normalMap;
    private readonly float normalScale;
    private const int N=128;
    public WorldMachineSampler(WorldMachinePackage package,bool bakeNormalMap=false)
    {
        source=package;
        if(package.Relief is not null){bins=[];return;}
        if(bakeNormalMap){normalMap=WorldMachineImage.Read(package.Files["textures/normal.png"]);normalScale=package.Material.GetProperty("normalTexture").TryGetProperty("scale",out var scale)?scale.GetSingle():1;}
        bins=Enumerable.Range(0,N*N).Select(_=>new List<int>()).ToArray();
        int Bin(float value,float min)=>Math.Clamp((int)((value-min)/source.Size*N),0,N-1);
        for(int i=0;i<source.Triangles.Count;i++)
        {
            var(a,b,c)=source.Triangles[i];var p=source.Positions[a];var q=source.Positions[b];var r=source.Positions[c];
            int x0=Bin(Math.Min(p.X,Math.Min(q.X,r.X)),source.Minimum.X),x1=Bin(Math.Max(p.X,Math.Max(q.X,r.X)),source.Minimum.X);
            int y0=Bin(Math.Min(p.Z,Math.Min(q.Z,r.Z)),source.Minimum.Z),y1=Bin(Math.Max(p.Z,Math.Max(q.Z,r.Z)),source.Minimum.Z);
            for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)bins[y*N+x].Add(i);
        }
    }
    public bool Sample(float x,float z,out Vector2 uv,out Vector3 normal,out float height)
    {
        if(source.Relief is { } relief){double u=Math.Clamp(x/source.Size,0,1),v=Math.Clamp(z/source.Size,0,1);uv=new((float)u,1-(float)v);height=relief.Sample(u,v);normal=relief.Normal(u,v,source.Size);return true;}
        int bx=Math.Clamp((int)(x/source.Size*N),0,N-1),bz=Math.Clamp((int)(z/source.Size*N),0,N-1);
        x+=source.Minimum.X;z+=source.Minimum.Z;uv=default;normal=Vector3.UnitY;height=float.NegativeInfinity;bool found=false;
        foreach(int index in bins[bz*N+bx])
        {
            var(a,b,c)=source.Triangles[index];var p=source.Positions[a];var q=source.Positions[b];var r=source.Positions[c];
            float d=(q.Z-r.Z)*(p.X-r.X)+(r.X-q.X)*(p.Z-r.Z);if(Math.Abs(d)<1e-10f)continue;
            float u=((q.Z-r.Z)*(x-r.X)+(r.X-q.X)*(z-r.Z))/d,v=((r.Z-p.Z)*(x-r.X)+(p.X-r.X)*(z-r.Z))/d,w=1-u-v;
            if(u<-.0001f||v<-.0001f||w<-.0001f)continue;
            float h=u*p.Y+v*q.Y+w*r.Y-source.SeaLevel;if(h<height)continue;
            height=h;uv=u*source.Uvs[a]+v*source.Uvs[b]+w*source.Uvs[c];normal=Vector3.Normalize(u*source.Normals[a]+v*source.Normals[b]+w*source.Normals[c]);found=true;
            if(normalMap is not null)
            {
                var du=source.Uvs[b]-source.Uvs[a];var dv=source.Uvs[c]-source.Uvs[a];float determinant=du.X*dv.Y-du.Y*dv.X;
                if(Math.Abs(determinant)>1e-10f)
                {
                    var tangent=((q-p)*dv.Y-(r-p)*du.Y)/determinant;
                    var bitangent=((r-p)*du.X-(q-p)*dv.X)/determinant;
                    tangent-=normal*Vector3.Dot(normal,tangent);
                    if(tangent.LengthSquared()>1e-10f){tangent=Vector3.Normalize(tangent);var cross=Vector3.Cross(normal,tangent);bitangent=cross*(Vector3.Dot(cross,bitangent)<0?-1:1);
                    var texel=normalMap.Sample(uv);var local=new Vector3((texel.X*2-1)*normalScale,(texel.Y*2-1)*normalScale,texel.Z*2-1);
                    var combined=tangent*local.X+bitangent*local.Y+normal*local.Z;if(combined.LengthSquared()>1e-10f)normal=Vector3.Normalize(combined);}
                }
            }
        }
        return found;
    }
}
