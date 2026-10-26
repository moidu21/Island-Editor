using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class WaterfallPreviewTests
{
    [Fact] public void ParticleOnlyWaterfallUsesStaticMeshWithoutChangingNativeEffect()
    {
        var root=Path.Combine(Path.GetTempPath(),"waterfall-preview-"+Guid.NewGuid());
        try
        {
            var native=Path.Combine(root,"graphics/effects/water/waterfall_01.cfg");
            var visual=Path.Combine(root,"graphics/effects/animated/waterfall_01.cfg");
            Directory.CreateDirectory(Path.GetDirectoryName(native)!);
            Directory.CreateDirectory(Path.GetDirectoryName(visual)!);
            const string source="<Config><Particles /></Config>";
            File.WriteAllText(native,source);
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(visual)!,"mesh.rdm"),"fixture");
            File.WriteAllText(visual,"<Config><Models><Config><ConfigType>MODEL</ConfigType><FileName>data/graphics/effects/animated/mesh.rdm</FileName><Materials><Config><cAlphaRef>1</cAlphaRef></Config></Materials></Config></Models></Config>");
            var parts=PreviewSceneReader.Model(root,AnimatedSceneryPlacement.Catalog[0].File,default);
            Assert.Single(parts); Assert.EndsWith("mesh.rdm",parts[0].Mesh);
            Assert.Equal(source,File.ReadAllText(native));
        }
        finally { Directory.Delete(root,true); }
    }
    [Fact] public void ParticleSprayHasVisibleFallbackGeometry()
    {
        var parts=PreviewSceneReader.Model(Path.GetTempPath(),AnimatedSceneryPlacement.Catalog[2].File,default);
        Assert.Single(parts); Assert.NotNull(parts[0].GeneratedMesh);
        Assert.Equal(6,parts[0].GeneratedMesh!.Indices.Length);
        Assert.Empty(PreviewSceneReader.Model(Path.GetTempPath(),"data/absent.cfg",default));
    }
}
