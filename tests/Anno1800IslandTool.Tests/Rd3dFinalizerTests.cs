using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class Rd3dFinalizerTests
{
    [Fact]
    public void LargeNumericFieldsPreserveDocumentSerialization()
    {
        var project = new IslandProject();
        project.GameData.TerrainHeightMap = new CoarseHeightMap {
            Width = 2, Height = 2, SampleEncoding = TerrainHeightSampleEncoding.GameDataRawUInt16,
            Samples = Enumerable.Repeat((float)TerrainHeightEncoding.WorldHeightToGameDataRaw(-2), 4).ToArray()
        };
        string values = string.Join(" ", Enumerable.Repeat("-31728 31727 0 0", 3000));
        string xml = "<?xml version=\"1.0\"?>\n<?anno keep?><Content xmlns:n=\"urn:extra\"><!--before-->" +
            "<n:Numbers id=\"a\">" + values + "</n:Numbers><WaterInfos><width>1</width><height>1</height><map>0 0</map></WaterInfos>" +
            "<Other><![CDATA[" + values + "]]></Other><Mixed>" + values + "<!--keep--> 1</Mixed>" +
            "<Escaped>" + values + "&amp;&lt;\r\n</Escaped><Last>" + values + "</Last><Empty /></Content>\n";
        string expected = TerrainWaterMapSynchronizer.Synchronize(xml, project.GameData.TerrainHeightMap);
        Assert.NotEqual(xml, expected);
        Assert.Equal(expected, TerrainRd3dFinalizer.Apply(xml, project));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void SharedDocumentMatchesSequentialPipeline(bool river)
    {
        var project=new IslandProject();
        project.GameData.TerrainHeightMap=new CoarseHeightMap{Width=3,Height=3,Samples=Enumerable.Repeat((float)TerrainHeightEncoding.WorldHeightToGameDataRaw(-2),9).ToArray(),SampleEncoding=TerrainHeightSampleEncoding.GameDataRawUInt16};
        project.RawContent.GameDataText=river?"<Content><RiverGrid><x>2</x></RiverGrid><None><guid>1001608</guid><River><BezierCurve><None><p>0 0 0</p><w>1</w></None><None><p>2 0 2</p><w>1</w></None></BezierCurve></River></None></Content>":"<Content/>";
        var page=new MeshPage{Key=new(2,0,0),DeclaredWidth=1,DeclaredHeight=1};
        page.Clusters.Add(new MeshCluster{Vertices=new(){new(){Raw1=TerrainHeightEncoding.WorldHeightToMeshSignedTextRaw(45)}},Indices=new(){0,0,0}});
        project.MeshPages[page.Key]=page;
        string xml="<Content>\n<GridWidth>64</GridWidth><WaterInfos><width>1</width><height>1</height><map>0 0</map></WaterInfos><WaterFlow><width>1</width><height>1</height><map>0 0</map></WaterFlow><Terrain><Levels><None/><None/><None><MinYArray><width>1</width><height>1</height><map>-8</map></MinYArray><MaxYArray><width>1</width><height>1</height><map>5</map></MaxYArray></None></Levels></Terrain><Other>keep</Other></Content>";
        var sequential=TerrainWaterMapSynchronizer.Synchronize(xml,project.GameData.TerrainHeightMap);
        sequential=GeneratedRiverService.ReapplyWaterFlow(sequential,project.RawContent.GameDataText);
        sequential=TerrainVisibilityBounds.Apply(sequential,project);
        var shared=TerrainRd3dFinalizer.Apply(xml,project);
        Assert.Equal(sequential,shared);
        Assert.Contains("<map>46</map>",shared);
        Assert.Equal(shared,TerrainRd3dFinalizer.Apply(shared,project));
    }
}
