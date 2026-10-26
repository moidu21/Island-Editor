using System.Xml.Linq;
using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Formats;
using Anno1800IslandTool.Formats.Readers;
using Anno1800IslandTool.Pipeline.Editing;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class SpawnAreaCodecTests
{
    private const string Body = "<None>10</None><None><m_XSize>32</m_XSize><m_YSize>32</m_YSize><m_AreaPointGrid><None>1</None><None>66 67 99</None></m_AreaPointGrid><m_AreaRect><None>1</None><None>2 2 4 4</None></m_AreaRect><Unknown>keep</Unknown></None><None>6</None><None><m_XSize>32</m_XSize><m_YSize>32</m_YSize><m_AreaPointGrid><None>1</None><None>165</None></m_AreaPointGrid><m_AreaRect><None>1</None><None>5 5 6 6</None></m_AreaRect></None>";
    [Fact] public void ReadsAllCategoriesAndPreservesSparseCells()
    {
        var areas = SpawnAreaCodec.Read(Body);
        Assert.Equal(2, areas.Count); Assert.Equal(10, areas[0].CategoryId); Assert.Equal(6, areas[1].CategoryId);
        Assert.Equal(new[] { 66, 67, 99 }, areas[0].Cells);
        var output = SpawnAreaCodec.Write(Body, areas);
        Assert.Contains("<Unknown>keep</Unknown>", output);
        var reread = SpawnAreaCodec.Read(string.Concat(XElement.Parse(output).Nodes()));
        Assert.Equal(areas[0].Cells, reread[0].Cells); Assert.Equal(areas[1].Bounds, reread[1].Bounds);
    }
    [Fact] public void MovingNativeAreaMovesCellsWithoutFillingHoles()
    {
        var a = SpawnAreaCodec.Read(Body)[0].AtPosition(new Float3(6, 0, 7), "moved");
        Assert.Equal(new RectI(5, 6, 7, 8), a.Bounds);
        Assert.Equal(new[] { 197, 198, 230 }, a.Cells);
        Assert.Throws<ArgumentOutOfRangeException>(() => a.AtPosition(new Float3(-2, 0, 7), null));
    }
    [Fact] public void DeletionAndNewAreaPersistWithoutLosingCategories()
    {
        var areas = SpawnAreaCodec.Read(Body); areas.RemoveAt(0);
        areas.Add(new() { CategoryId=10, AreaId=2, GridWidth=32, GridHeight=32, Bounds=new RectI(0,0,2,1), Cells=[0,1], Position=new Float3(1,0,.5f) });
        var reread = SpawnAreaCodec.Read(string.Concat(XElement.Parse(SpawnAreaCodec.Write(Body,areas)).Nodes()));
        Assert.Equal(2, reread.Count); Assert.Contains(reread, a => a.CategoryId==10 && a.AreaId==2 && a.Cells.SequenceEqual(new[]{0,1}));
        Assert.Contains(reread, a => a.CategoryId==6 && a.AreaId==1);
    }
    [Fact] public void RegenerationIsIdempotentAndDoesNotDuplicateSpawnBlock()
    {
        var p = new IslandProject(); p.Root.MapSize = p.Metadata.MapSize = 32; p.RawContent.GameDataText = "<Content><SpawnAreaPoints>"+Body+"</SpawnAreaPoints></Content>";
        p.GameData.SpawnAreaPoints = SpawnAreaCodec.Read(Body);
        var regenerator = new ProjectTextRegenerator(); regenerator.RegenerateGameDataText(p); regenerator.RegenerateGameDataText(p);
        Assert.Single(XDocument.Parse(p.RawContent.GameDataText).Descendants("SpawnAreaPoints"));
        var read = new GameDataReader().Read(p.RawContent.GameDataText);
        Assert.Equal(2, read.SpawnAreaPoints.Count);
    }
}
