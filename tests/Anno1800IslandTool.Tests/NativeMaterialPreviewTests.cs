using Anno1800IslandTool.Formats.Readers;
using Anno1800IslandTool.Formats.Writers;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;

namespace Anno1800IslandTool.Tests;

public class NativeMaterialPreviewTests
{
    [Theory]
    [InlineData("arctic_01.xml", "mon_ile.xml", 1, true)]
    [InlineData("arctic_01_test.xml", "arctic_essai.xml", 0, false)]
    [InlineData("south_america_01.xml", "arctic_renomme.xml", 0, false)]
    [InlineData("colony02_01.xml", "arctic_renomme.xml", 2, false)]
    public void NativeHeaderSurvivesRenamingAndWriting(string original, string renamed, int shader, bool arctic)
    {
        Assert.True(new EmbeddedMaterialSetLibrary().TryReadBundled(original, out var text));
        var reader = new MaterialSetReader();
        var set = reader.Read(renamed, text);
        Assert.Equal(shader, set.ShaderType);
        Assert.Equal(arctic, set.UsesArcticShading(renamed));
        var writer = new MaterialSetWriter();
        foreach (var output in new[] { writer.WritePreserving(set, text), writer.Write(set) })
        {
            var reread = reader.Read(renamed, output);
            Assert.Equal(set.ShaderType, reread.ShaderType);
            Assert.Equal(set.Materials.Select(m => m.Id), reread.Materials.Select(m => m.Id));
        }
    }

    [Fact]
    public void NewWorldObjectIdsInsideFiveBitsAreNotPaintable()
    {
        Assert.True(new EmbeddedMaterialSetLibrary().TryReadBundled("south_america_01.xml", out var text));
        var materials = new MaterialSetReader().Read("island.xml", text).Materials;
        Assert.Equal(37, materials.Count);
        Assert.Equal(29, materials.Count(m => m.IsPaintableSurface()));
        foreach (int id in new[] { 15, 22, 27 })
            Assert.False(Assert.Single(materials, m => m.Id == id).IsPaintableSurface());
        Assert.True(Assert.Single(materials, m => m.Id == 0).IsPaintableSurface());
        Assert.True(Assert.Single(materials, m => m.Id == 31).IsPaintableSurface());
    }

    [Fact]
    public void LegacyDescriptorCanUseFileNameWithoutATypeOrShaderHeader()
    {
        var set = new MaterialSetReader().Read("arctic_custom.xml",
            "<MaterialSet><Material><ID>3</><FileName>ground.xml</></></>");
        Assert.Null(set.ShaderType);
        Assert.True(set.UsesArcticShading(set.FileName));
        Assert.True(Assert.Single(set.Materials).IsPaintableSurface());
    }

    [Theory]
    [InlineData("SimplePBR", "NORMAL_ENABLED", 0, 0, 0, .3f, 186)]
    [InlineData("SimplePBR", "NORMAL_ENABLED", 1, 1, 1, 0f, 0)]
    [InlineData("Plant", "NORMAL_MAP_ENABLED", 0, 0, 0, .51f, 148)]
    [InlineData("Plant", "NORMAL_MAP_ENABLED", 1, 1, 0, .51f, 0)]
    [InlineData("Terrain", "NORMAL_ENABLED", 0, 0, 0, .51f, 0)]
    public void PropUsesTheSwitchesOfItsShaderFamily(string family, string normalSwitch, int diffuseOn,
        int normalOn, int forceBlend, float cutoff, int constant)
    {
        var dir = Directory.CreateTempSubdirectory("native-material");
        try
        {
            File.WriteAllBytes(Path.Combine(dir.FullName, "mesh.rdm"), []);
            File.WriteAllBytes(Path.Combine(dir.FullName, "tex_0.dds"), []);
            var prop = $"<Prop><Type>{family}</><MeshFileName>mesh.rdm</><Materials><Material>" +
                $"<DIFFUSE_ENABLED>{diffuseOn}</><cPropDiffuseTex>tex.psd</>" +
                $"<{normalSwitch}>{normalOn}</><cPropNormalTex>tex.psd</>" +
                $"<FORCE_ALPHA_BLEND>{forceBlend}</><cAlphaRef>0.51</></></></>";
            File.WriteAllText(Path.Combine(dir.FullName, "object.prp"), prop);
            var part = Assert.Single(PreviewSceneReader.Model(dir.FullName, "object.prp", default));
            Assert.Equal(cutoff, part.AlphaRef);
            Assert.Equal(family == "Terrain", part.OpaqueDiffuse);
            Assert.Equal(normalOn != 0 || family == "Terrain", part.Normal is not null);
            Assert.Equal(constant == 0, part.Diffuse is not null);
            if (constant > 0)
                Assert.Equal(new byte[] { (byte)constant, (byte)constant, (byte)constant, 255 }, part.ConstantDiffuse!.Rgba);
            else Assert.Null(part.ConstantDiffuse);
        }
        finally { dir.Delete(true); }
    }
}
