using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;

namespace Anno1800IslandTool.Tests;

public class WorldMachineRegionalSurfaceTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(45)]
    public void HighMountainTintDoesNotHighlightAFluteLikeARoundedSpur(int angle)
    {
        int CenterTint(float elevation, bool rounded)
        {
            var project = new IslandProject { WorldMachineImport = new() { Biome = "NW", RegionalReliefTint = true } };
            project.Root.MapSize = 64;
            double radians = Math.PI * angle / 180;
            float[] heights = Enumerable.Range(0,65*65).Select(index =>
            {
                int x = index % 65 - 32, z = index / 65 - 32;
                double across = x * Math.Cos(radians) + z * Math.Sin(radians);
                double curve = rounded ? .5 * (x*x + z*z) : across*across;
                return (float)(elevation + x - .09 * curve);
            }).ToArray();
            heights[0] = 80; // Give both shapes the same regional crown elevation.
            project.GameData.TerrainHeightMap = new() { Width=65, Height=65,
                SampleEncoding=TerrainHeightSampleEncoding.WorldUnits, Samples=heights };
            var xml = System.Xml.Linq.XDocument.Parse("<Content><Terrain><TintsMap><width>1</width><height>1</height><map/></TintsMap></Terrain></Content>");
            TerrainTintMapExportSynchronizer.SynchronizeWorldMachineGlobalTint(xml,project);
            int endpoint = short.Parse(xml.Descendants("map").Single().Value.Split(' ')[0]);
            return (endpoint >> 5) & 63;
        }
        Assert.True(CenterTint(38,true) > CenterTint(38,false));
        Assert.Equal(CenterTint(6,true),CenterTint(6,false));
    }

    [Fact]
    public void RegionalTintPreservesTemperatePlainsAndUsesDistinctCliffLuminance()
    {
        var project = new IslandProject { WorldMachineImport = new() { Biome = "OW", TemperateReliefTint = true } };
        project.Root.MapSize = 64;
        project.GameData.TerrainHeightMap = new() { Width = 65, Height = 65,
            SampleEncoding = TerrainHeightSampleEncoding.WorldUnits,
            Samples = Enumerable.Range(0,65*65).Select(i => 5f + Math.Max(0, i % 65 - 24)).ToArray() };
        var xml = System.Xml.Linq.XDocument.Parse("<Content><Terrain><TintsMap><width>64</width><height>1</height><map/></TintsMap></Terrain></Content>");
        short[] Map(string biome)
        {
            project.WorldMachineImport.Biome = biome;
            TerrainTintMapExportSynchronizer.SynchronizeWorldMachineGlobalTint(xml, project);
            return xml.Descendants("map").Single().Value.Split(' ').Select(short.Parse).ToArray();
        }
        short[] previous = Map("OW");
        project.WorldMachineImport.RegionalReliefTint = true;
        Assert.Equal(previous[..(20*4)], Map("OW")[..(20*4)]);
        int Crown(string biome) => (Map(biome)[60*4] >> 5) & 63;
        Assert.True(Crown("NW") > Crown("AR"));
        Assert.True(Crown("AR") > Crown("EN"));
    }

    [Fact]
    public void OldWorldReliefTintUsesTheSameBlocksForBothGlobalMapsAndSurvivesASecondWrite()
    {
        var project = new IslandProject { WorldMachineImport = new() { Biome = "OW", TemperateReliefTint = true } };
        project.Root.MapSize = 32;
        project.GameData.TerrainHeightMap = new() { Width=33, Height=33,
            SampleEncoding=TerrainHeightSampleEncoding.WorldUnits,
            Samples=Enumerable.Range(0,33*33).Select(i=>(float)(i%33)*1.4f-3).ToArray() };
        var xml=System.Xml.Linq.XDocument.Parse("<Content><Terrain><TintsMap><width>32</width><height>32</height><map/></TintsMap><TintMapLevels><BaseTextureData><width>32</width><height>32</height><map/></BaseTextureData></TintMapLevels></Terrain></Content>");
        Assert.True(TerrainTintMapExportSynchronizer.SynchronizeWorldMachineGlobalTint(xml,project));
        var maps=xml.Descendants("map").Select(e=>e.Value).ToArray();
        Assert.Equal(maps[0],maps[1]);
        var words=maps[0].Split(' ').Select(short.Parse).ToArray();
        Assert.Equal(32*32*4,words.Length);
        Assert.Equal(unchecked((short)0x8410),words[0]); // seabed
        Assert.True(((words[4*30]>>5)&63)>45); // illuminated rock above 30 m
        Assert.False(TerrainTintMapExportSynchronizer.SynchronizeWorldMachineGlobalTint(xml,project));
        project.WorldMachineImport.TemperateReliefTint=false;
        Assert.True(TerrainTintMapExportSynchronizer.SynchronizeWorldMachineGlobalTint(xml,project));
        Assert.Single(xml.Descendants("map").First().Value.Split(' ').Chunk(4).Select(parts=>string.Join(" ",parts)).Distinct());
    }

    private sealed class RawExport : IDisposable
    {
        private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("wm-regional-");
        public string Mesh => Path.Combine(folder.FullName, "island.glb");
        public RawExport(int biome, int? key)
        {
            File.WriteAllBytes(Mesh, WorldMachinePreparationTests.Raw(192));
            Write("weights", biome, key);
            File.WriteAllBytes(Path.Combine(folder.FullName, "island_relief.png"),
                WorldMachineReliefTests.Png([0, 7111, 2844, 8000], 2, 0));
        }

        public void Write(string map, int biome, int? key)
        {
            var image = WorldMachinePixelMetadataTests.Image(biome, 192);
            if (key.HasValue)
                foreach (int y in new[] { 0, image.Height - 1 })
                    for (int bit = 0; bit < 24; bit++)
                    {
                        int i = (y * image.Width + 1 + bit / 3) * 4 + bit % 3;
                        image.Rgba[i] = (byte)((image.Rgba[i] & 0xf0) | ((key.Value & (1 << bit)) == 0 ? 4 : 12));
                    }
            if (map == "surface")
                for (int x = 0; x < image.Width; x++)
                {
                    int p = (2 * image.Width + x) * 4;
                    image.Rgba[p] = 0;
                    image.Rgba[p + 2] = 255;
                }
            File.WriteAllBytes(Path.Combine(folder.FullName, "island_" + map + ".png"), image.WriteRgb());
        }
        public void Dispose() => folder.Delete(true);
    }

    [Theory]
    [InlineData(0, 10, 30, 1, 16, 26, 7)]
    [InlineData(1, 11, 17, 31, 19, 8, 20)]
    [InlineData(2, 4, 1, 5, 12, 3, 11)]
    [InlineData(3, 9, 6, 0, 10, 27, 26)]
    public void MatchingMapSurvivesPackagingAndPaintsNativeLayersInOrder(
        int biome, int baseId, int rock, int shore, int accent, int secondaryRock, int soil)
    {
        using var source = new RawExport(biome, 0xA12345);
        source.Write("surface", biome, 0xA12345);
        var package = WorldMachinePreparation.Open(source.Mesh);
        var mapping = WorldMachineImport.ResolveMaterials(package, new IslandProject());
        Assert.Equal(new[] { baseId, rock, shore, accent, secondaryRock, soil }, mapping.Ids);
        string standalone = Path.ChangeExtension(source.Mesh, ".prepared.glb");
        File.Copy(package.MeshPath, standalone);
        Assert.Equal(package.Files["textures/surface.png"],
            WorldMachinePackage.Read(standalone).Files["textures/surface.png"]);

        var order = mapping.Set.Materials.Select(m => m.Id).ToArray();
        var map = WorldMachineImport.Bake(package, mapping.Ids, order).Map;
        int VisibleId(TerrainMaterialCell cell)
        {
            // In this fixture exactly one layer fully covers the opaque base.
            return cell.MaterialIds.Zip(cell.AlphaWeights)
                .Where(layer => layer.Second == 31)
                .MaxBy(layer => Array.IndexOf(order, layer.First)).First;
        }
        Assert.Equal(accent, VisibleId(map.GetCell(128, 0)));
        Assert.Equal(soil, VisibleId(map.GetCell(128, map.Height - 1)));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void LegacyOrMissingSurfaceUsesThreeLayers(bool markedWeights, bool staleSurface)
    {
        using var source = new RawExport(1, markedWeights ? 0xA12345 : null);
        if (staleSurface) source.Write("surface", 1, 0xA01234);
        var package = WorldMachinePreparation.Open(source.Mesh);
        Assert.False(package.Files.ContainsKey("textures/surface.png"));
        Assert.Equal(3, WorldMachineImport.ResolveMaterials(package, new IslandProject()).Ids.Length);
    }

    [Theory]
    [InlineData(0, 0xA12345)]
    [InlineData(1, 0xA12346)]
    public void DifferentBiomeOrReliefFingerprintCannotSupplySecondarySurface(int biome, int key)
    {
        using var source = new RawExport(1, 0xA12345);
        source.Write("surface", biome, key);
        Assert.Throws<InvalidDataException>(() => WorldMachinePreparation.Open(source.Mesh));
    }
}
