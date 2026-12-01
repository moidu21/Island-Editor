using System.Numerics;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
using Anno1800IslandTool.Pipeline.Editing;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class ExistingRiverAndTiltTests
{
    private static IslandProject RiverProject()
    {
        var p = new IslandProject(); p.Root.MapSize = 64;
        p.RawContent.RootText = "<Content><MapSize>64 64</MapSize><ObjectMetaInfo><SlotObjects/></ObjectMetaInfo></Content>";
        p.RawContent.GameDataText = "<Content><EditorObject><objects><None><guid>1001608</guid><ID>123</ID><River/><BezierPath><BezierCurve><None><p>10 5 10</p><o>0 0 10</o><w>4</w></None><None><p>30 5 10</p><i>0 0 10</i><w>4</w></None></BezierCurve></BezierPath></None></objects></EditorObject><Keep>yes</Keep></Content>";
        p.RawContent.Rd3dText = "unchanged";
        return p;
    }
    [Fact] public void ExistingVanillaRiverUsesBezierHandles()
    {
        var river = Assert.Single(GeneratedRiverService.ReadExistingRivers(RiverProject()));
        Assert.Equal(123, river.Id); Assert.Equal(4, river.Width);
        Assert.Equal(new GeneratedRiverPoint(10,5,10),river.Points[0]);
        Assert.Equal(new GeneratedRiverPoint(30,5,10),river.Points[^1]);
        Assert.True(river.Points.Max(p=>p.Z)>17);
    }
    [Fact] public void AddingAnchorPreservesRiverAndTerrainAndRejectsDuplicates()
    {
        var p=RiverProject();var before=XDocument.Parse(p.RawContent.GameDataText!).Descendants("BezierPath").Single().ToString();
        var editor=new IslandProjectEditor(); var slot=new GeneratedRiverSlotDefinition(new(20,5,17),new(20,7,26));
        editor.AddExistingRiverSlot(p,123,slot);
        Assert.Equal(2,p.Root.SlotObjects.Count);
        Assert.Contains("117741",p.RawContent.RootText); Assert.Contains("117742",p.RawContent.GameDataText);
        Assert.Equal(before,XDocument.Parse(p.RawContent.GameDataText!).Descendants("None").Single(n => n.Element("guid")?.Value == "1001608").Element("BezierPath")!.ToString());
        Assert.Equal("unchanged",p.RawContent.Rd3dText);Assert.Contains("<Keep>yes</Keep>",p.RawContent.GameDataText);
        var text=p.RawContent.GameDataText;
        Assert.Throws<InvalidOperationException>(()=>editor.AddExistingRiverSlot(p,123,slot));
        Assert.Equal(text,p.RawContent.GameDataText);Assert.Equal(2,p.Root.SlotObjects.Count);
    }
    [Fact] public void TiltMatchesPreviewAndSurvivesGameDataRegeneration()
    {
        var p=new IslandProject();p.Root.MapSize=p.Metadata.MapSize=64;
        p.GameData.TerrainHeightMap=new Anno1800IslandTool.Core.Terrain.CoarseHeightMap { Width=129,Height=129,SampleEncoding=Anno1800IslandTool.Core.Terrain.TerrainHeightSampleEncoding.WorldUnits,Samples=Enumerable.Repeat(5f,129*129).ToArray() };
        p.RawContent.GameDataText="<Content><GameSessionManager><TerrainManager><HeightMap><Width>2</Width><Height>2</Height><HeightMap>5 5 5 5</HeightMap></HeightMap></TerrainManager><AreaObjectManager><GameObject><objects/></GameObject></AreaObjectManager></GameSessionManager></Content>";
        var placement=new SceneryPlacement(AnimatedSceneryPlacement.Catalog[0].File,new(10,8,10),70,2,true,35);
        AnimatedSceneryPlacement.Add(p,[placement]);
        new ProjectTextRegenerator().RegenerateGameDataText(p);
        var orientation=XDocument.Parse(p.RawContent.GameDataText!).Descendants("Orientation").Single().Value;
        var expected=XElement.Parse(SceneryPlacementService.Serialize(placement with {RotationDegrees=-70},0)).Element("Rotation")!.Value;
        Assert.Equal(expected,orientation);
        var values=orientation.Split(' ').Select(s=>float.Parse(s.Replace(',','.'),System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        Assert.True(Math.Abs(values[0])>.1); Assert.InRange(new Quaternion(values[0],values[1],values[2],values[3]).Length(),.9999f,1.0001f);
    }
}
