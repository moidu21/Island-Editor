using Anno1800IslandTool.Core.Localization;
namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>Map previews require alpha and a complete mip chain, unlike terrain tint pages.</summary>
public static class MapPreviewDdsEncoder
{
    public static byte[] Encode(int width, int height, byte[] bgra)
    {
        if(width<=0||height<=0||bgra.Length!=(long)width*height*4)throw new ArgumentException(TextCatalog.T("Invalid preview pixels"));
        int originalWidth=width, originalHeight=height, mipCount=1;
        for(int d=Math.Max(width,height);d>1;d/=2)mipCount++;
        using var stream=new MemoryStream();using var writer=new BinaryWriter(stream);
        writer.Write("DDS "u8);writer.Write(124);writer.Write(0xA1007);
        writer.Write(height);writer.Write(width);writer.Write(((width+3)/4)*((height+3)/4)*16);
        writer.Write(0);writer.Write(mipCount);
        for(int i=0;i<11;i++)writer.Write(0);
        writer.Write(32);writer.Write(4);writer.Write("DXT5"u8);
        for(int i=0;i<5;i++)writer.Write(0);
        writer.Write(mipCount>1?0x401008:0x1000);
        for(int i=0;i<4;i++)writer.Write(0);
        var block=new byte[16];
        while(true)
        {
            for(int by=0;by<height;by+=4)for(int bx=0;bx<width;bx+=4)
            {
                block[0]=255;block[1]=0;ulong indices=0;
                for(int y=0;y<4;y++)for(int x=0;x<4;x++)
                {
                    byte alpha=bgra[(Math.Min(by+y,height-1)*width+Math.Min(bx+x,width-1))*4+3];
                    int best=0,error=int.MaxValue;
                    for(int j=0;j<8;j++)
                    {
                        int value=j==0?255:j==1?0:(8-j)*255/7;
                        if(Math.Abs(alpha-value)<error){best=j;error=Math.Abs(alpha-value);}
                    }
                    indices|=(ulong)best<<(3*(y*4+x));
                }
                for(int i=0;i<6;i++)block[2+i]=(byte)(indices>>(i*8));
                DdsDxt1TextureConverter.EncodeDxt1Block(bgra,width,height,bx,by,block.AsSpan(8));
                writer.Write(block);
            }
            if(width==1&&height==1)break;
            int nextWidth=Math.Max(1,width/2),nextHeight=Math.Max(1,height/2);
            var next=new byte[nextWidth*nextHeight*4];
            for(int y=0;y<nextHeight;y++)for(int x=0;x<nextWidth;x++)
            {
                int a=0,b=0,g=0,r=0,count=0;
                // Include the last row/column for odd dimensions.
                for(int sy=y*height/nextHeight;sy<(y+1)*height/nextHeight;sy++)
                for(int sx=x*width/nextWidth;sx<(x+1)*width/nextWidth;sx++)
                {int p=(sy*width+sx)*4,alpha=bgra[p+3];a+=alpha;b+=bgra[p]*alpha;g+=bgra[p+1]*alpha;r+=bgra[p+2]*alpha;count++;}
                int q=(y*nextWidth+x)*4;
                if(a>0){next[q]=(byte)(b/a);next[q+1]=(byte)(g/a);next[q+2]=(byte)(r/a);}
                next[q+3]=(byte)(a/count);
            }
            bgra=next;width=nextWidth;height=nextHeight;
        }
        return stream.ToArray();
    }
}
