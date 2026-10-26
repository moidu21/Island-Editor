using System.Xml.Linq;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;

namespace Anno1800IslandTool.Tests;

public class TerrainTexturePageLayoutTests
{
    [Theory]
    [InlineData(192)] [InlineData(320)] [InlineData(384)] [InlineData(768)] [InlineData(2040)]
    public void CorrectsRoundedPageCountsWithoutMovingPages(int size)
    {
        var terrain = new XElement("Terrain", new XElement("GridWidth", size * 32),
            new XElement("GridHeight", size * 32), new XElement("PageSize", 512));
        foreach (var name in new[] { "AllNormalMapLevels", "TintMapLevels" })
            terrain.Add(new XElement(name, new XElement("Levels", Enumerable.Range(0, 6).Select(lod =>
            {
                int width = (size + (16 << lod) - 1) / (16 << lod);
                // Reproduce old resize: oversized far grids with padded rows.
                int wrong = width + 3;
                return new XElement("None", new XElement("Flags", new XElement("width", wrong),
                    new XElement("height", wrong), new XElement("map", string.Join(" ",
                        Enumerable.Range(0, wrong * wrong).Select(i => i % wrong < width && i / wrong < width ? "1" : "0")))));
            }))));
        var doc = new XDocument(new XElement("Content", terrain));
        Assert.True(TerrainTexturePageLayout.Normalize(doc));
        foreach (var name in new[] { "AllNormalMapLevels", "TintMapLevels" })
        {
            int lod = 0;
            foreach (var flags in terrain.Element(name)!.Descendants("Flags"))
            {
                int span = 16 << lod++;
                int expected = (size + span - 1) / span;
                Assert.Equal(expected, (int)flags.Element("width")!);
                Assert.Equal(expected * expected, flags.Element("map")!.Value.Split(' ').Length);
                Assert.All(flags.Element("map")!.Value.Split(' '), v => Assert.Equal("1", v));
            }
        }
        Assert.False(TerrainTexturePageLayout.Normalize(doc));
    }
}
