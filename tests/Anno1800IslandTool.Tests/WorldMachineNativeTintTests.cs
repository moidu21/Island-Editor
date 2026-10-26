using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;

namespace Anno1800IslandTool.Tests;

public class WorldMachineNativeTintTests
{
    [Fact]
    public void StreamedAndGlobalTintUseSameNeutralBc1DespiteSourceAlbedo()
    {
        var p = TintAllocationTests.Create(48,32);
        p.WorldMachineImport = new() { Width=1, Height=1, BaseColorRgba=[20,70,5,255] };
        var heights = p.GameData.TerrainHeightMap.Samples.ToArray();
        var pages = TerrainTintMapExportSynchronizer.BuildAllTintMapReplacements(p,out _);
        Assert.NotEmpty(pages);
        // RGB565 endpoint from the in-game-validated neutral diagnostic.
        foreach (var bytes in pages.Values)
        for (int i=128;i<bytes.Length;i+=8)
            Assert.Equal((ushort)0x8410,BitConverter.ToUInt16(bytes,i));
        var doc=XDocument.Parse("<Content><Terrain><TintsMap><width>2</width><height>2</height><map>0</map></TintsMap><TintMapLevels><BaseTextureData><width>2</width><height>2</height><map>0</map></BaseTextureData></TintMapLevels></Terrain></Content>");
        Assert.True(TerrainTintMapExportSynchronizer.SynchronizeWorldMachineGlobalTint(doc,p));
        var maps=doc.Descendants("map").Select(e=>e.Value).ToArray();
        Assert.Equal(maps[0],maps[1]);
        var words=maps[0].Split(' ').Select(short.Parse).ToArray();
        Assert.Equal(16,words.Length);
        for(int i=0;i<words.Length;i+=4) Assert.Equal(unchecked((short)0x8410),words[i]);
        p.WorldMachineImport.BaseColorRgba=[240,5,200,255];
        var again=TerrainTintMapExportSynchronizer.BuildAllTintMapReplacements(p,out _);
        foreach(var pair in pages) Assert.Equal(pair.Value,again[pair.Key]);
        Assert.Equal(heights,p.GameData.TerrainHeightMap.Samples);
    }
}
