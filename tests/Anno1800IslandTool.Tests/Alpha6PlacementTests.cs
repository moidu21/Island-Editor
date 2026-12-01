using System.Xml.Linq;
using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Formats;
using Anno1800IslandTool.Pipeline.Editing;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;

namespace Anno1800IslandTool.Tests;
public class Alpha6PlacementTests
{
    private static IslandProject Project()
    {
        var p=new IslandProject();
        p.Root.MapSize=p.Metadata.MapSize=64;
        p.GameData.TerrainHeightMap=new CoarseHeightMap { Width=129,Height=129,SampleEncoding=TerrainHeightSampleEncoding.WorldUnits,Samples=Enumerable.Repeat(5f,129*129).ToArray() };
        p.RawContent.GameDataText="<Content><GameSessionManager><TerrainManager><HeightMap><Width>2</Width><Height>2</Height><HeightMap>5 5 5 5</HeightMap></HeightMap></TerrainManager><AreaObjectManager><GameObject><objects><None><guid>999</guid><ID>42</ID><Unknown>keep</Unknown></None></objects></GameObject></AreaObjectManager></GameSessionManager></Content>";
        p.RawContent.RootText="<Content><MapSize>64 64</MapSize><ObjectMetaInfo><SlotObjects/></ObjectMetaInfo></Content>";
        return p;
    }
    [Fact] public void WaterfallsPreserveVariantTransformAndTerrainAfterRegeneration()
    {
        var p=Project(); var heights=p.GameData.TerrainHeightMap;
        AnimatedSceneryPlacement.Add(p,AnimatedSceneryPlacement.Catalog.Select(a=>new SceneryPlacement(a.File,new Float3(12,18,25),90,2,true)).ToArray());
        Assert.Same(heights,p.GameData.TerrainHeightMap);
        var regen=new ProjectTextRegenerator(); regen.RegenerateGameDataText(p); regen.RegenerateGameDataText(p);
        var doc=XDocument.Parse(p.RawContent.GameDataText!);
        var effects=doc.Descendants("objects").Elements().Where(n=>n.Element("guid")?.Value=="100961").ToArray();
        Assert.Equal(4,effects.Length);
        Assert.Equal(new[]{"0","1","2","3"},effects.Select(e=>e.Element("Variation")!.Value));
        Assert.Equal(4,effects.Select(e=>e.Element("ID")!.Value).Distinct().Count());
        Assert.All(effects,e=> { Assert.Equal("12 18 25",e.Element("Position")!.Value); Assert.Equal("2",e.Element("Mesh")!.Element("Scale")!.Value); });
        Assert.Equal("keep",doc.Descendants("Unknown").Single().Value);
        Assert.Empty(p.Rd3d.PropGrid.Instances);
    }
    [Fact] public void InvalidEffectBatchDoesNotWritePartialObjects()
    {
        var p=Project(); var before=p.RawContent.GameDataText;
        Assert.Throws<ArgumentException>(()=>AnimatedSceneryPlacement.Add(p,new[]{
            new SceneryPlacement(AnimatedSceneryPlacement.Catalog[0].File,new(10,5,10),0,1),
            new SceneryPlacement("data/unknown.cfg",new(10,5,10),0,1)}));
        Assert.Equal(before,p.RawContent.GameDataText); Assert.False(p.IsModified);
    }
    [Fact] public void ImmediateDepositUsesVisibleTerrainAndKeepsCoarseHeightMap()
    {
        var p=Project(); var heights=p.GameData.TerrainHeightMap;
        DepositSlotService.Add(p,new[]{new DepositPlacement(DepositKind.Clay,new(10,9,11))},(x,z)=>new((float)x,9,(float)z));
        Assert.Equal(9,Assert.Single(p.Root.SlotObjects).Position.Y);
        Assert.Same(heights,p.GameData.TerrainHeightMap);
        Assert.Contains("<Position>10 9 11</Position>",p.RawContent.GameDataText);
    }
    [Fact] public void CellOnlySpawnZoneIsRecoveredAndRoundTrips()
    {
        const string body="<None>6</None><None><m_XSize>32</m_XSize><m_YSize>32</m_YSize><m_AreaPointGrid><None>3</None><None>66 67 99</None></m_AreaPointGrid><m_AreaRect/></None>";
        var area=Assert.Single(SpawnAreaCodec.Read(body));
        Assert.Equal(new RectI(2,2,4,4),area.Bounds);
        var written=SpawnAreaCodec.Write(body,new[]{area});
        var read=Assert.Single(SpawnAreaCodec.Read(string.Concat(XElement.Parse(written).Nodes())));
        Assert.Equal(area.Cells,read.Cells); Assert.Equal(area.Bounds,read.Bounds);
    }
}
