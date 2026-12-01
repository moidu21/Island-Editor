using System.Xml.Linq;
using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Formats.Readers;
using Anno1800IslandTool.Pipeline.Export;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;

namespace Anno1800IslandTool.Tests;

public class SharedIslandPoolTests
{
    private const string Shared = IslandTemplatePools.SharedLabel;
    private static XDocument Map() => XDocument.Parse("<Content><MapTemplate><Size>2304 2304</Size><PlayableArea>0 0 2304 2304</PlayableArea><ElementCount>0</ElementCount></MapTemplate></Content>");
    private static readonly Dictionary<string,int> Widths = new() { [Shared] = 768 };
    private static readonly Dictionary<string,int> Counts = new() { [Shared] = 2 };

    private static IslandProject Island(int guid, string biome, int size, CustomSessionSettings? session = null)
    {
        var p = new IslandProject { AuthorName = "Auteur", RandomIsland = new() { Enabled = true, Guid = guid, Region = biome, CustomSession = session } };
        p.Metadata.IslandInternalName = "monile";
        p.Root.MapSize = size;
        p.Root.ActiveMapRect = new(96,96,192,256);
        return p;
    }

    [Fact]
    public void SeparateModsShareOneNativeSelectorAndKeepDistinctIdentities()
    {
        var first = new CustomSessionSettings { Guid = 150001, Biome = "Colony01" };
        var second = new CustomSessionSettings { Guid = 150101, Biome = "Colony01" };
        var islands = new[] { Island(191011,"Colony01",768,first), Island(191111,"Colony01",768,second),
            Island(191211,"Colony01",768), Island(191311,"Arctic",768), Island(191411,"Colony01",384,first) };
        var assets = islands.Select(i => XElement.Parse(IslandIntegrationTemplates.Create(i)[RandomIslandIntegration.AssetsPath]).Descendants("RandomIsland").Single()).ToArray();
        foreach (var session in new CustomSessionSettings?[]{ first, second, null })
        {
            var layout = session == null ? RegionalPlacement.PlanPools(Map(),_=>0,Widths,Counts) : CustomRegionLayout.Build(Map(),session,Widths,Counts);
            var node = Assert.Single(layout.Descendants("Element").Where(e=>e.Element("IslandLabel")?.Value==Shared));
            Assert.Equal("Large",node.Element("Size")!.Value);
            Assert.Null(node.Element("MapFilePath"));
            Assert.Equal("1",node.Parent!.Element("ElementType")!.Value);
            var candidates = assets.Where(a=>a.Element("IslandRegion")!.Value=="Colony01" && a.Element("AllowedIslandTemplateLabel")?.Value==IslandTemplatePools.NativeLabel(Shared,session)).ToArray();
            Assert.Equal(assets.Take(3),candidates);
            Assert.Equal(3,candidates.Select(a=>a.Element("FilePath")!.Value).Distinct().Count());
            Assert.Equal(3,candidates.Select(a=>a.Element("IslandBaseName")!.Value).Distinct().Count());
        }
        Assert.Equal(first.Prefix+"small",assets[^1].Element("AllowedIslandTemplateLabel")!.Value);
        Assert.Null(IslandTemplatePools.LayoutLabelForAsset(first.Prefix+"small", second));
        Assert.NotEqual(CompiledModInfo.ModId("Auteur",true,first.Guid),CompiledModInfo.ModId("Auteur",true,second.Guid));
    }

    [Fact]
    public void FixedChoiceOverridesTheSharedSlotAndSurvivesReopening()
    {
        var s = new CustomSessionSettings { Guid=101, Biome="Colony01", PreserveLayout=true, IslandPositions=[new(Shared+":0",96,96)] };
        var current = new RegionFixedIsland(200,"Courante","data/first.a7m",768);
        var chosen = current with { Guid=201, Name="Autre", Path="data/second.a7m" };
        CustomRegionLayout.PrepareExportedIsland(s,current,Shared);
        Assert.Empty(s.FixedIslands);
        Assert.Equal("96 96",CustomRegionLayout.Build(Map(),s,Widths,Counts).Descendants("Position").Single().Value);
        CustomRegionLayout.EnsureExportedIslandFixed(s,chosen,Shared);
        var copy=System.Text.Json.JsonSerializer.Deserialize<CustomSessionSettings>(System.Text.Json.JsonSerializer.Serialize(s))!;
        CustomRegionLayout.PrepareExportedIsland(copy,current,Shared);
        var doc=CustomRegionLayout.Build(Map(),copy,Widths,Counts);
        var fixedSlot=Assert.Single(doc.Descendants("Element"));
        Assert.Equal(chosen.Path,fixedSlot.Element("MapFilePath")!.Value);
        Assert.Equal("96 96",fixedSlot.Element("Position")!.Value);
        Assert.Null(fixedSlot.Element("IslandLabel"));
        Assert.Equal("1",fixedSlot.Element("RandomizeFertilities")!.Value);
    }

    [Fact]
    public void ReviewOfAdaptedMapCanPinAndUnpinAtSameCoordinates()
    {
        var island=new RegionFixedIsland(222,"Île","data/custom.a7m",768);
        var doc=RandomMapLayout.Adapt(Map(),768,_=>0).Document;
        var original=XElement.Parse(doc.Descendants("TemplateElement").Single().ToString());
        var review=new RegionalMapEdit("world.a7tinfo",doc,new Dictionary<string,int>{{island.Path,768}},Widths,[island]);
        review.Add(island);
        review.Validate();
        var fixedSlot=Assert.Single(review.Elements);
        Assert.Equal(island.Path,fixedSlot.Descendants("MapFilePath").Single().Value);
        Assert.Equal(original.Descendants("Position").Single().Value,fixedSlot.Descendants("Position").Single().Value);
        review.UseSharedPool(fixedSlot);
        review.Validate();
        Assert.True(XNode.DeepEquals(original,Assert.Single(review.Elements)));
    }

    [Theory]
    [InlineData(11,0,283,17)] [InlineData(0,0,8,8)] [InlineData(740,496,768,768)]
    [InlineData(0,11,17,283)] [InlineData(200,256,472,528)]
    public void SmallActiveAreaIsEligibleForALargeSlotWithoutEditingLand(int x0,int y0,int x1,int y1)
    {
        var info = XElement.Parse($"<Content><MapSize>768 768</MapSize><ActiveMapGrid><x>96</x><y>96</y><bits>-1 0 7</bits></ActiveMapGrid><ActiveMapRect>{x0} {y0} {x1} {y1}</ActiveMapRect></Content>");
        var grid = new XElement(info.Element("ActiveMapGrid")!);
        var reader=new IslandRootReader();
        var original=reader.Read(info.ToString());
        Assert.True(IslandTemplatePools.PrepareNativeBounds(info,original));
        var native=reader.Read(info.ToString());
        RectI r=native.ActiveMapRect;
        Assert.InRange(r.Left,0,x0);Assert.InRange(r.Top,0,y0);Assert.InRange(r.Right,x1,768);Assert.InRange(r.Bottom,y1,768);
        Assert.Equal("Large",RandomMapLayout.SizeClass(Math.Max(r.Right-r.Left,r.Bottom-r.Top)));
        Assert.True(XNode.DeepEquals(grid,info.Element("ActiveMapGrid")));
        Assert.Equal(new RectI(x0,y0,x1,y1),original.ActiveMapRect);
        Assert.False(IslandTemplatePools.PrepareNativeBounds(info,native));
    }

    [Fact]
    public void PlacementUsesTheGuidEnteredInTheExportDialog()
    {
        var project = Island(191001, "Colony01", 768);
        var pending = new RandomIslandSettings { Enabled = true, Guid = 191002, Region = "Colony01" };
        string path = IslandIntegrationTemplates.ResolveMapPath(project, pending);
        Assert.Equal("data/sessions/islands/Auteur/monile__191002/monile.a7m", path);
        Assert.Equal(191001, project.RandomIsland.Guid);
        project.RandomIsland = pending;
        Assert.Equal(path, XElement.Parse(IslandIntegrationTemplates.Create(project)[RandomIslandIntegration.AssetsPath])
            .Descendants("FilePath").Single().Value);
    }

    [Fact]
    public void RegistryOnlyIslandDoesNotMarkItsBiomeAsAdapted()
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            string assets = Path.Combine(root, RandomIslandIntegration.AssetsPath);
            Directory.CreateDirectory(Path.GetDirectoryName(assets)!);
            File.WriteAllText(Path.Combine(root, "modinfo.json"), CompiledModInfo.Create("Auteur"));
            var registrations = new[] { "Moderate", "Colony01" }.Select(region =>
                new XElement("RandomIsland", new XElement("IslandRegion", region), new XElement("AllowedIslandTemplateLabel", Shared)));
            new XElement("ModOps", registrations).Save(assets);
            string maps = Path.Combine(root, "data/sessions/maps/campaign/colony01");
            Directory.CreateDirectory(maps);
            File.WriteAllBytes(Path.Combine(maps, "campaign.a7tinfo"), []);
            Assert.True(GameModPayload.WasAdapted(root, "Colony01"));
            Assert.False(GameModPayload.WasAdapted(root, "Moderate"));
        }
        finally { Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OtherLargeCanvasesAreExcludedEvenWithALargeActiveArea(bool custom)
    {
        var session = custom ? new CustomSessionSettings { Guid = 110001, Biome = "Colony01" } : null;
        var island = Island(191001, "Colony01", 512, session);
        island.Root.ActiveMapRect = new(0,0,512,512);
        if (!custom)
        {
            Assert.Throws<InvalidDataException>(()=>RandomIslandIntegration.Create(island, "data/large.a7m", "Île"));
            return;
        }
        var asset = XElement.Parse(RandomIslandIntegration.Create(island, "data/large.a7m", "Île"));
        var label = asset.Descendants("RandomIsland").Single().Element("AllowedIslandTemplateLabel")?.Value;
        Assert.Equal(session!.Prefix + "extended", label);
    }

    [Fact]
    public void OldEditorRegistrationIsPromotedWithoutOverwritingAuthoredRestrictions()
    {
        var p=Island(501,"Colony01",768);
        var old = XElement.Parse(RandomIslandIntegration.Create(p,"data/unique.a7m","Legacy")).Descendants("Asset").Single();
        var registration=old.Descendants("RandomIsland").Single();
        registration.SetElementValue("AllowedIslandTemplateLabel","islandtool_session_123_small");
        registration.SetElementValue("AllowedGameType","Sandbox");
        p.RandomIsland.SourceIslandAsset=old.ToString();
        var updated=XElement.Parse(RandomIslandIntegration.Create(p,"data/unique.a7m","Legacy"));
        Assert.Equal(Shared,updated.Descendants("AllowedIslandTemplateLabel").Single().Value);
        Assert.Equal("Sandbox",updated.Descendants("AllowedGameType").Single().Value);
        registration.SetElementValue("IslandBaseName","StoryIsland");
        registration.SetElementValue("AllowedIslandTemplateLabel","story");
        p.RandomIsland.SourceIslandAsset=old.ToString();
        Assert.False(IslandTemplatePools.UsesSharedPool(768,p.RandomIsland));
        Assert.Equal("story",XElement.Parse(RandomIslandIntegration.Create(p,"data/unique.a7m","Legacy")).Descendants("AllowedIslandTemplateLabel").Single().Value);
    }
}
