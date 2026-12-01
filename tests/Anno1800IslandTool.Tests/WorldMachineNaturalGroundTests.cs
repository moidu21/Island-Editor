using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Formats.Readers;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class WorldMachineNaturalGroundTests
{
    [Theory]
    [InlineData("colony02_01.xml","colony02_beach_12.xml")]
    [InlineData("colony02_01_storyisland_03.xml","colony02_beach_12.xml")]
    [InlineData("colony_02_dlc10_scenario02.xml","colony02_beach_12.xml")]
    [InlineData("terra_01.xml","m_beach_02.xml")]
    [InlineData("terra_01_campaign_uncle.xml","m_beach_02.xml")]
    [InlineData("terra_01_st.xml","m_beach_02.xml")]
    [InlineData("south_america_01.xml","s_beach_02.xml")]
    [InlineData("arctic_01.xml","a_beach_03.xml")]
    public void ImportGenerationVariesExposedBeachesAndKeepsWaterFootprintAndGeometry(string biome,string beachTexture)
    {
        Assert.True(new EmbeddedMaterialSetLibrary().TryRead(biome,out var text));
        var p=new IslandProject();p.MaterialSet=new MaterialSetReader().Read(biome,text);
        p.Root.MapSize=128;p.Root.ActiveMapGrid=new Int2(16,16);
        var h=p.GameData.TerrainHeightMap=new CoarseHeightMap{Width=129,Height=129,SampleEncoding=TerrainHeightSampleEncoding.WorldUnits,
            Samples=Enumerable.Range(0,129*129).Select(i=>i%129<16?-2f:i%129<32?.75f:5f).ToArray()};
        var originalHeights=h.Samples.ToArray();
        var map=new TerrainMaterialMap{Width=128,Height=128,MaterialIdBlockSize=2};TerrainMaterialMapCodec.EnsureExpectedArraySizes(map);
        var baseId=TerrainSurfaceUnderlay.FindBaseId(p.MaterialSet)??0;
        for(int y=0;y<128;y++)for(int x=0;x<128;x++)map.SetDominantMaterialSafe(x,y,baseId);
        var before=map.Clone();var footprint=Enumerable.Repeat(true,256).ToArray();footprint[15*16+15]=false;
        var result=WorldMachineNaturalGround.Generate(p,map,125,footprint);
        Assert.True(result.HasChanges);Assert.Equal(originalHeights,h.Samples);
        // The block touching underwater samples is kept intact on both sides.
        for(int y=0;y<128;y++)for(int x=0;x<16;x++)
        {
            Assert.Equal(before.PackedMaterialAlphas[y*128+x],map.PackedMaterialAlphas[y*128+x]);
            int block=map.GetMaterialIdBlockIndex(x,y);Assert.Equal(before.PackedMaterialIds[block],map.PackedMaterialIds[block]);
        }
        Assert.Equal(before.GetCell(124,124).AlphaWeights,map.GetCell(124,124).AlphaWeights);
        var repeat=before.Clone();WorldMachineNaturalGround.Generate(p,repeat,125,footprint);
        Assert.Equal(map.PackedMaterialIds,repeat.PackedMaterialIds);Assert.Equal(map.PackedMaterialAlphas,repeat.PackedMaterialAlphas);
        var other=before.Clone();WorldMachineNaturalGround.Generate(p,other,126,footprint);
        int accent=p.MaterialSet.Materials.First(m=>m.Type=="0" && m.FileName.EndsWith("/"+beachTexture)).Id;
        int changed=0, covered=0;
        for(int y=0;y<128;y++)for(int x=16;x<22;x++)
        {
            int Weight(TerrainMaterialMap m)
            {
                var c=m.GetCell(x,y);
                return Enumerable.Range(0,6).Where(i=>c.MaterialIds[i]==accent).Select(i=>c.AlphaWeights[i]).DefaultIfEmpty().Max();
            }
            if(Weight(map)>0)covered++;
            if(Math.Abs(Weight(map)-Weight(other))>=2)changed++;
        }
        Assert.True(covered>100 && changed>50,$"{biome}: {covered} active, {changed} redistributed beach accents");
        Assert.Equal(0,Enumerable.Range(0,128).Count(y=>other.GetCell(60,y).MaterialIds.Contains(accent)));
        foreach(var id in result.AffectedMaterialIds)Assert.Contains(p.MaterialSet.Materials,m=>m.Id==id);

    }
}
