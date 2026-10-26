using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Core.Terrain;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class SkirtTangentTests
{
    [Theory]
    [InlineData(.6f,.8f,0f)]
    [InlineData(.4f,.8f,.4f)]
    public void SkirtFlagDoesNotReflectLightingTangent(float x,float y,float z)
    {
        var surface=new int[8];TerrainVertexAttributeCodec.InitializeSurface(surface);
        TerrainVertexAttributeCodec.EncodeTexCoord(surface,.23f,.71f);
        var skirt=(int[])surface.Clone();skirt[4]=128; // Negative packed Y flag.
        var n=new Float3(x,y,z);var t=new Float3(-1,0,0);
        TerrainVertexAttributeCodec.EncodeNormalAndTangentPreserveUv(surface,n,t);
        TerrainVertexAttributeCodec.EncodeNormalAndTangentPreserveUv(skirt,n,t);
        var a=TerrainVertexAttributeCodec.Decode(surface);var b=TerrainVertexAttributeCodec.Decode(skirt);
        Assert.False(a.IsSkirtVertex);Assert.True(b.IsSkirtVertex);
        Assert.Equal(a.TexCoord,b.TexCoord);Assert.Equal(a.Tangent,b.Tangent);
        Assert.InRange(Math.Abs(b.Normal.X*b.Tangent.X+Math.Abs(b.Normal.Y)*b.Tangent.Y+b.Normal.Z*b.Tangent.Z),0,.015f);
    }
}
