using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class MapPreviewDdsTests
{
    [Theory]
    [InlineData(8,8,4,112)] [InlineData(7,3,3,64)] [InlineData(1,1,1,16)]
    public void WritesAlphaAndEveryMipIncludingOnePixel(int w,int h,int levels,int payload)
    {
        var pixels=new byte[w*h*4];
        for(int i=0;i<w*h;i++){pixels[i*4]=120;pixels[i*4+1]=60;pixels[i*4+2]=200;}
        var dds=MapPreviewDdsEncoder.Encode(w,h,pixels);
        Assert.Equal("DXT5",System.Text.Encoding.ASCII.GetString(dds,84,4));
        Assert.Equal(levels,BitConverter.ToInt32(dds,28));
        Assert.Equal(128+payload,dds.Length);
        // Transparent alpha index 1 for all sixteen pixels of the first block.
        ulong indices=0;for(int i=0;i<6;i++)indices|=(ulong)dds[130+i]<<(8*i);
        for(int i=0;i<16;i++)Assert.Equal(1UL,(indices>>(3*i))&7);
        Array.Fill(pixels,(byte)255);
        dds=MapPreviewDdsEncoder.Encode(w,h,pixels);
        Assert.All(dds.Skip(130).Take(6),b=>Assert.Equal(0,b));
    }
}
