using System.Xml.Linq;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;

namespace Anno1800IslandTool.Tests;

public class ArcticPassageTests
{
    static int Width(string path) => path == "mainland" ? 768 : path.Contains("a01_0") ? 320 : 128;

    [Theory]
    [InlineData(1920)]
    [InlineData(2560)]
    public void RebuildsSquarePassageFromVanillaAndPreviousEasternExpansion(int side)
    {
        var map = XElement.Parse("""
            <MapTemplate><Size>1920 1920</Size><PlayableArea>330 400 1830 1900</PlayableArea><ElementCount>3</ElementCount>
            <TemplateElement><Element><Position>1152 1152</Position><MapFilePath>mainland</MapFilePath><Rotation90>2</Rotation90><IslandLabel>arctic_continental_island</IslandLabel></Element></TemplateElement>
            <TemplateElement><ElementType>1</ElementType><Element><Position>520 1488</Position><IslandLabel>small#1</IslandLabel></Element></TemplateElement>
            <TemplateElement><ElementType>2</ElementType><Element><Position>1016 616</Position></Element></TemplateElement>
            </MapTemplate>
            """);
        if (side == 2560)
        {
            map.SetElementValue("Size","2560 2560");
            map.SetElementValue("PlayableArea","330 400 2528 1900");
            map.Add(XElement.Parse("<TemplateElement><ElementType>1</ElementType><Element><Position>1968 888</Position><Size>Large</Size><Config><Type><id>Normal</id></Type></Config><IslandLabel>islandtool_arctic_large</IslandLabel></Element></TemplateElement>"));
        }
        var doc = new XDocument(new XElement("Content",map));
        var plan = ArcticPassageExport.Arrange(doc,Width);
        Assert.Equal(640,plan.Offset);
        Assert.Equal("144 144 2536 2536",map.Element("PlayableArea")!.Value);
        Assert.Equal("1792 1792",map.Descendants("Position").First().Value);
        Assert.Equal("2",map.Descendants("Rotation90").First().Value);
        Assert.Equal("1160 2128",map.Descendants("Position").Skip(1).First().Value);
        Assert.Single(map.Descendants("IslandLabel").Where(n=>n.Value==ArcticPassageExport.Label));
        Assert.DoesNotContain(map.Descendants("IslandLabel"),n=>n.Value==IslandTemplatePools.SharedLabel);
        Assert.Equal(map.Elements("TemplateElement").Count().ToString(),map.Element("ElementCount")!.Value);
        var once = new XDocument(doc);
        var second = ArcticPassageExport.Arrange(doc,Width);
        Assert.Equal(0,second.Offset);
        Assert.False(second.Changed);
        Assert.True(XNode.DeepEquals(once,doc));
    }
}
