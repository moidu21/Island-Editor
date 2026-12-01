using System.Numerics;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;

namespace Anno1800IslandTool.Tests;

public class SeededSceneryAndBridgeTests
{
    [Fact]
    public void AquaticSceneryRequiresTheMeshBelowTheLocalWaterSurface()
    {
        const string weed="data/graphics/props/terrain_props/vegetation/water/underwater_plant_02.prp";
        Assert.True(SeededIslandScenery.Aquatic(weed));
        Assert.False(SeededIslandScenery.Aquatic(AnimatedSceneryPlacement.Catalog[0].File));
        PreviewRiverVertex[] river=[new(new(1,4,1),default),new(new(6,4,1),default),new(new(1,6,6),default)];
        Assert.True(SeededIslandScenery.BelowRiver(new(2,4.1f,2),river));
        Assert.False(SeededIslandScenery.BelowRiver(new(2,4.6f,2),river));
        Assert.False(SeededIslandScenery.BelowRiver(new(6,1,6),river));
    }

    [Fact]
    public void RepeatedSeedUsesOnlyModelsObservedInTheBiomeAndRejectsDryMeshHits()
    {
        const string plant="data/graphics/props/terrain_props/vegetation/water/underwater_plant_02.prp";
        var p=new IslandProject{EffectiveMaterialSetName="south_america_01.xml"};
        p.Root.MapSize=128;
        p.GameData.TerrainHeightMap=new CoarseHeightMap{Width=2,Height=2,Samples=[-3,-3,-3,-3],SampleEncoding=TerrainHeightSampleEncoding.WorldUnits};
        var a=SeededIslandScenery.Generate(p,12,[plant],[]);
        Assert.NotEmpty(a);
        Assert.Equal(a,SeededIslandScenery.Generate(p,12,[plant],[]));
        Assert.False(a.SequenceEqual(SeededIslandScenery.Generate(p,13,[plant],[])));
        Assert.Empty(SeededIslandScenery.Generate(p,12,[plant],[],v=>v with {Y=1}));
        Assert.All(a,i=>{Assert.True(i.Seeded && i.Destructible);Assert.Equal(-3,i.Position.Y);});
    }

    [Fact]
    public void FailedMixedCommitRestoresThePreviousBatchBeforeRetry()
    {
        var root=Directory.CreateTempSubdirectory();
        try
        {
            const string file="data/graphics/stone.prp";
            Directory.CreateDirectory(Path.Combine(root.FullName,"graphics"));
            File.WriteAllText(Path.Combine(root.FullName,"graphics","stone.prp"),"<Prop><Indestructible>0</></>");
            var p=new IslandProject {RootFilePath="island.xml"};
            p.RawContent.RootText="<Root><SourceMap>data/islands/test/test.a7me</SourceMap></Root>";
            p.RawContent.Rd3dText="<Root><PropGrid><FileNames/><Instances/></PropGrid></Root>";
            p.RawContent.GameDataText="<Content/>";
            var initial=new SceneryPlacement(file,new(2,1,2),0,1,true,Seeded:true);
            SceneryPlacementService.Commit(p,[initial],root.FullName);
            var rd=p.RawContent.Rd3dText;
            var changed=initial with{RotationDegrees=90};
            // The PRP can be staged but this imported island lacks a native GameObject container.
            var waterfall=changed with{File=AnimatedSceneryPlacement.Catalog[0].File,Seeded=false};
            Assert.Throws<InvalidOperationException>(()=>SceneryPlacementService.Commit(p,[changed,waterfall],root.FullName));
            Assert.Equal(rd,p.RawContent.Rd3dText);
            Assert.Single(p.Rd3d.PropGrid.Instances);
            SceneryPlacementService.Commit(p,[changed],root.FullName);
            Assert.Single(p.Rd3d.PropGrid.Instances);
            Assert.NotEqual(rd,p.RawContent.Rd3dText);
        }
        finally {root.Delete(true);}
    }

    [Fact]
    public void CrossingsRestoreTheNativeWaterAndAreaBitsOnlyBetweenCompatibleBanks()
    {
        const int n=32; const long id=long.MinValue+4_000_000;
        var water=new bool[n*n];var area=new byte[n*n*2];
        for(int z=0;z<n;z++)for(int x=0;x<n;x++)
        {
            int i=z*n+x;bool bed=x>=14 && x<=17;
            area[i*2]=(byte)(z>16 && x>=18 ? 2 : 1);
            if (!bed){water[i]=true;area[i*2+1]=32;}
        }
        var doc=XDocument.Parse($"<Content><GameSessionManager><WorldManager><Water><x>{n}</x><y>{n}</y><bits>{string.Join(" ",WaterMaskEncoding.Pack(water,n,n))}</bits></Water></WorldManager><EditorObject><objects><None><guid>1001608</guid><ID>{id}</ID><River/><BezierCurve><None><p>16 3 0</p><w>4</w></None><None><p>16 3 32</p><w>4</w></None></BezierCurve></None></objects></EditorObject></GameSessionManager></Content>");
        doc.Descendants("GameSessionManager").Single().Add(GameplayGridCodec.Write("AreaIDs",new GameplayGrid(n,n,2,area,false)));
        string once=GeneratedRiverService.SynchronizeRiverCoverage(doc.ToString(),n,false);
        var result=XDocument.Parse(once);
        var owners=GameplayGridCodec.Read(result.Descendants("AreaIDs").Single(),2).Data;
        var land=WaterMaskEncoding.Unpack(result.Descendants("Water").Single().Element("bits")!.Value.Split(' ').Select(byte.Parse).ToArray(),n,n);
        for(int x=14;x<=17;x++)
        {
            Assert.True(land[8*n+x]);Assert.Equal(32,owners[(8*n+x)*2+1]);
            Assert.False(land[24*n+x]);Assert.Equal(0,owners[(24*n+x)*2+1]);
        }
        Assert.Equal(once,GeneratedRiverService.SynchronizeRiverCoverage(once,n,false));
    }

    [Fact]
    public void RiverEditingPreservesOpaqueNativeBytesOnImportedIslands()
    {
        var p = new IslandProject();
        p.Root.MapSize = 16;
        p.RawContent.Rd3dText = "<Content/>";
        p.RawContent.GameDataText = "<Content><Label>A&#x1;B</Label><GameSessionManager><WorldManager/><EditorObject><objects/></EditorObject></GameSessionManager></Content>";
        var river = GeneratedRiverService.Add(p, new([new(2,1,2),new(13,1,13)], 3));
        p.RawContent.GameDataText = GeneratedRiverService.SynchronizeRiverCoverage(river.GameDataText,16,false);
        Assert.Single(GeneratedRiverService.ReadExistingRivers(p));
        Assert.Single(GeneratedRiverService.ReadGeneratedBeds(p));
        var document = NativeGameDataXml.Parse(p.RawContent.GameDataText);
        Assert.Equal("A\u0001B", document.Descendants("Label").Single().Value);
        Assert.Contains(document.Descendants("RiverGrid").Elements("bits").Single().Value.Split(' '), b => b!="0");
    }

    [Fact]
    public void UnequalSegmentsKeepASmoothBend()
    {
        GeneratedRiverPoint[] clicked=[new(0,2,0),new(100,2,0),new(100,2,4)];
        var path=GeneratedRiverService.SmoothPath(clicked);
        var tangents=path.Zip(path.Skip(1),(a,b)=>Vector2.Normalize(new(b.X-a.X,b.Z-a.Z))).ToArray();
        Assert.Equal(clicked[0],path[0]);Assert.Equal(clicked[^1],path[^1]);
        Assert.All(tangents.Zip(tangents.Skip(1),Vector2.Dot),dot=>Assert.True(dot>.98f));
    }
}
