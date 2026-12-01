using System.Text.Json;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;

namespace Anno1800IslandTool.Tests;
public class WorldMachineCleanImportTests
{
    [Fact]
    public void RestoreReusesValidTerrainDocumentAndRewritesStaleMaterialLink()
    {
        const string reference = "data/material_sets/a&b.xml";
        const string xml = "<Content><Terrain><!--keep--><MaterialSetFileName>data/material_sets/a&amp;b.xml</MaterialSetFileName><Extra>original</Extra></Terrain></Content>";
        var project = new IslandProject
        {
            WorldMachineImport = new() { SetName = "biome.xml", SetReference = reference, SetText = "<MaterialSet />" }
        };
        project.RawContent.Rd3dText = xml;
        WorldMachineAssetExport.Restore(project);
        Assert.Same(xml, project.RawContent.Rd3dText);

        project.RawContent.Rd3dText = xml.Replace("a&amp;b.xml", "old.xml");
        WorldMachineAssetExport.Restore(project);
        var document = System.Xml.Linq.XDocument.Parse(project.RawContent.Rd3dText!);
        Assert.Equal(reference, document.Descendants("MaterialSetFileName").Single().Value);
        Assert.Equal("original", document.Descendants("Extra").Single().Value);

        project.RawContent.Rd3dText = xml + "<unexpected>";
        Assert.Throws<System.Xml.XmlException>(() => WorldMachineAssetExport.Restore(project));
    }

    [Fact]
    public void ResetKeepsResizedHeightGridAndUsesNativePagePaths()
    {
        var p=new IslandProject();
        p.Metadata.OriginalIslandInternalName=p.Metadata.IslandInternalName="template";
        p.Root.MapSize=p.Metadata.MapSize=16;
        p.RawContent.Rd3dText="<Content><Terrain><GritMap2><width>1</width><height>1</height><map>1 -28087 18724 9362 1 -28087 18724 9362</map></GritMap2><SlushMap><width>1</width><height>1</height><map>1 -28087 18724 9362</map></SlushMap></Terrain></Content>";
        p.RawContent.GameDataText="<Content><GameSessionManager><TerrainManager><HeightMap><Width>33</Width><Height>33</Height><HeightMap>"+string.Join(" ",Enumerable.Repeat("32768",33*33))+"</HeightMap></HeightMap></TerrainManager></GameSessionManager></Content>";
        p.GameData=new Anno1800IslandTool.Formats.Readers.GameDataReader().Read(p.RawContent.GameDataText);
        WorldMachineCleanImport.Reset(p,32,"new_island");
        Assert.Equal(65,p.GameData.TerrainHeightMap.Width);
        Assert.Equal(65,p.GameData.TerrainHeightMap.Height);
        var reread=new Anno1800IslandTool.Formats.Readers.GameDataReader().Read(p.RawContent.GameDataText);
        Assert.Equal(65,reread.TerrainHeightMap.Width);
        var rd=System.Xml.Linq.XDocument.Parse(p.RawContent.Rd3dText!);
        foreach (var (tag,stride) in new[] {("GritMap2",8),("SlushMap",4)})
        {
            var grid=rd.Descendants(tag).Single();
            int count=(int)grid.Element("width")!*(int)grid.Element("height")!*stride;
            Assert.Equal(count,grid.Element("map")!.Value.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length);
        }
        Assert.All(p.MeshPages.Values,v=>Assert.StartsWith("_gamedata/template/meshes/",v.OriginalRelativePath));
        Assert.All(p.NormalMapPages.Values,v=>Assert.StartsWith("_gamedata/template/normalmaps/",v.OriginalRelativePath));
        Assert.All(p.TintMapPages.Values,v=>Assert.StartsWith("_gamedata/template/tintmaps/",v.OriginalRelativePath));
        Array.Fill(p.Rd3d.MaterialMap.PackedMaterialIds, 10u);
        Array.Fill(p.Rd3d.MaterialMap.PackedMaterialAlphas, 31u);
        WorldMachineCleanImport.RefreshMaterialMetadata(p);
        var near=p.MeshPages[new Anno1800IslandTool.Core.Terrain.TerrainPageKey(0,0,0)];
        Assert.True((near.Clusters[0].UsedMaterialBits & (1<<10)) != 0);
        var saved=System.Text.Encoding.UTF8.GetString(p.GeneratedBinaryFileReplacements[near.OriginalRelativePath]);
        var readPage=new Anno1800IslandTool.Formats.Readers.MeshPageReader().Read(near.OriginalRelativePath,near.Key,saved,false);
        Assert.True((readPage.Clusters[0].UsedMaterialBits & (1<<10)) != 0);
        Assert.Empty(readPage.Clusters[0].Vertices);
    }
    [Theory]
    [InlineData(4, true)]
    [InlineData(8, false)]
    public void GritRequiresTwoCompressedChannels(int words, bool invalid)
    {
        var p=new IslandProject();
        p.RawContent.Rd3dText="<Content><Terrain><GritMap2><width>1</width><height>1</height><map>"+string.Join(" ",Enumerable.Repeat("0",words))+"</map></GritMap2></Terrain></Content>";
        var report=new Anno1800IslandTool.Pipeline.Validation.Rd3dContractValidator().Validate(p);
        Assert.Equal(invalid,report.HasErrors);
    }
    [Theory]
    [InlineData("../other")]
    [InlineData("CON")]
    [InlineData("island.xml")]
    [InlineData("")]
    [InlineData("a/b")]
    public void UnsafeNameIsRejectedBeforeProjectMutation(string name)
    {
        var p=new IslandProject();p.Root.MapSize=384;
        var raw=p.RawContent;
        Assert.Throws<ArgumentException>(()=>WorldMachineCleanImport.Reset(p,768,name));
        Assert.Equal(384,p.Root.MapSize);Assert.Same(raw,p.RawContent);
    }

    [Fact]
    public void NamedMaterialSetProducesMatchingLinkAndResource()
    {
        var folder=Path.Combine(Path.GetTempPath(),"wm-clean-test-"+Guid.NewGuid().ToString("N"));
        try
        {
            string input=Path.Combine(folder,"input"),output=Path.Combine(folder,"output");
            string reference="data/config/engine/material_sets/my_enbesa.xml";
            string set=Path.Combine(input,reference),state=Path.Combine(input,WorldMachineImport.StatePath);
            Directory.CreateDirectory(Path.GetDirectoryName(set)!);Directory.CreateDirectory(Path.GetDirectoryName(state)!);
            File.WriteAllText(set,"<MaterialSet />");
            File.WriteAllText(state,JsonSerializer.Serialize(new WorldMachineImportState {CleanImport=true,SetReference=reference}));
            SurfaceDetailExport.CopyAssets(input,output,forGame:true);
            Assert.Equal("data/config/engine/material_sets/my_enbesa.materialset",File.ReadAllText(Path.Combine(output,reference+".lnk")));
            Assert.Equal("<MaterialSet />",File.ReadAllText(Path.Combine(output,Path.ChangeExtension(reference,".materialset"))));
            Assert.False(File.Exists(Path.Combine(output,reference)));
        }
        finally {if(Directory.Exists(folder))Directory.Delete(folder,true);}
    }
}
