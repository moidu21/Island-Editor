using System.Numerics;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;

public class GamePreviewSurfaceTests
{
    private static TerrainMaterialMap Map()
    {
        var map=new TerrainMaterialMap{Width=2,Height=2,MaterialIdBlockSize=2};
        for(int y=0;y<2;y++)for(int x=0;x<2;x++)map.SetCell(x,y,[1,2,0,0,0,0],[31,16,0,0,0,0]);
        return map;
    }
    private static PreviewTexture Texture(byte r,byte g,byte b,byte a=255)=>new(1,1,[r,g,b,a],1);
    [Fact] public void MissingDetailMapsAreNeutralAndDoNotChangeDiffuseOrProject()
    {
        var map=Map();var ids=map.PackedMaterialIds.ToArray();var weights=map.PackedMaterialAlphas.ToArray();
        var diffuse=new Dictionary<int,PreviewTexture>{[1]=Texture(210,140,40),[2]=Texture(40,100,90)};
        PreviewLayer[] layers=[new(1,5),new(2,5)];
        var result=GamePreviewTextureBaker.BakeSurface(map,diffuse,new Dictionary<int,PreviewTexture>(),new Dictionary<int,PreviewTexture>(),64,1,1,default,layers);
        Assert.Equal(GamePreviewTextureBaker.Bake(map,diffuse,64,1,1,default,layers),result.DiffuseBgra);
        Assert.Equal(new byte[]{128,128,255,255},result.NormalRgba.Take(4));
        Assert.Equal(new byte[]{4,4,4,255},result.SpecularRgba.Take(4));
        Assert.Equal(ids,map.PackedMaterialIds);Assert.Equal(weights,map.PackedMaterialAlphas);
    }
    [Theory][InlineData(0,false)][InlineData(255,true)]
    public void DiffuseMaskAlsoControlsNormalsAndReflectance(byte alpha,bool overlay)
    {
        var result=GamePreviewTextureBaker.BakeSurface(Map(),new Dictionary<int,PreviewTexture>{[1]=Texture(255,255,255),[2]=Texture(255,255,255,alpha)},
            new Dictionary<int,PreviewTexture>{[1]=Texture(128,128,255),[2]=Texture(204,204,195)},
            new Dictionary<int,PreviewTexture>{[1]=Texture(0,0,0),[2]=Texture(255,255,255)},64,1,1,default,[new(1,5),new(2,5)]);
        Assert.Equal(overlay, result.NormalRgba[0]>170);
        Assert.Equal(overlay, result.NormalRgba[1]<85); // mirrored ground V
        Assert.Equal(overlay ? (byte)20 : (byte)0,result.SpecularRgba[0]);
        var n=new Vector3(result.NormalRgba[0],result.NormalRgba[1],result.NormalRgba[2])/127.5f-Vector3.One;
        Assert.InRange(n.Length(),.99f,1.01f);
    }
    [Fact] public void DetailBakeHonorsCancellation()
    {
        using var cts=new CancellationTokenSource();cts.Cancel();
        Assert.Throws<OperationCanceledException>(()=>GamePreviewTextureBaker.BakeSurface(Map(),new Dictionary<int,PreviewTexture>(),new Dictionary<int,PreviewTexture>(),new Dictionary<int,PreviewTexture>(),64,1,1,cts.Token,[new(1,5)]));
    }
}
