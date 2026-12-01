using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Formats.Readers;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class ProceduralGroundTests
{
    static TerrainTopologyMaterialOptions Options(int seed)
    {
        Assert.True(new EmbeddedMaterialSetLibrary().TryRead("colony02_01.xml",out var text));
        var o=TerrainTopologyProfile.Create(new MaterialSetReader().Read("colony02_01.xml",text)).Options;
        o.NaturalGroundEnabled=true;o.SurfaceSeed=seed;o.WorldWidth=o.WorldHeight=256;o.OnlyEmergedLand=true;
        return o;
    }
    static TerrainMaterialMap Map()
    {
        var m=new TerrainMaterialMap{Width=256,Height=256,MaterialIdBlockSize=2};
        TerrainMaterialMapCodec.EnsureExpectedArraySizes(m);return m;
    }
    static CoarseHeightMap Heights(float height=5)=>new(){Width=33,Height=33,SampleEncoding=TerrainHeightSampleEncoding.WorldUnits,Samples=Enumerable.Repeat(height,1089).ToArray()};
    static int Weight(TerrainMaterialCell c,int id)=>c.MaterialIds.Select((v,i)=>v==id?c.AlphaWeights[i]:0).Max();
    [Theory]
    [InlineData(2.5f)] [InlineData(5f)]
    public void SeedIsReproducibleAndBareEarthHasOpaqueCoverage(float elevation)
    {
        var a=Map();var b=Map();var h=Heights(elevation);var original=h.Samples.ToArray();var o=Options(125);
        TerrainTopologyMaterialPainter.Apply(a,h,o,out _);TerrainTopologyMaterialPainter.Apply(b,h,o,out _);
        Assert.Equal(a.PackedMaterialAlphas,b.PackedMaterialAlphas);Assert.Equal(a.PackedMaterialIds,b.PackedMaterialIds);
        int bare=0,grass=0,transition=0;
        for(int y=0;y<a.Height;y++)for(int x=0;x<a.Width;x++)
        {
            var c=a.GetCell(x,y);int g=Weight(c,9);Assert.Equal(31,Weight(c,0));
            if(g<31)Assert.Equal(31,Weight(c,8));
            if(g==0)bare++;else if(g==31)grass++;else transition++;
        }
        Assert.True(bare>50);Assert.True(grass>40000);Assert.True(transition>100);
        o.SurfaceSeed++;TerrainTopologyMaterialPainter.Apply(b,h,o,out _);
        Assert.False(a.PackedMaterialAlphas.SequenceEqual(b.PackedMaterialAlphas));Assert.Equal(original,h.Samples);
    }
    [Fact] public void ConsecutiveSeedsRedistributeClearingsAndProduceDifferentPatchSizes()
    {
        var a=Map();var b=Map();var h=Heights(2.5f);var o=Options(125);
        TerrainTopologyMaterialPainter.Apply(a,h,o,out _);o.SurfaceSeed++;
        TerrainTopologyMaterialPainter.Apply(b,h,o,out _);
        var mask=new bool[256*256];int changed=0;
        for(int y=0;y<256;y++)for(int x=0;x<256;x++)
        {
            bool first=Weight(a.GetCell(x,y),9)<16,second=Weight(b.GetCell(x,y),9)<16;
            mask[y*256+x]=first;if(first!=second)changed++;
        }
        Assert.True(changed>mask.Length*.08,$"Only {changed} cells changed clearing category.");
        var areas=new List<int>();var queue=new Queue<int>();
        for(int i=0;i<mask.Length;i++)if(mask[i])
        {
            mask[i]=false;queue.Enqueue(i);int area=0;
            while(queue.TryDequeue(out int cell))
            {
                area++;int x=cell%256,y=cell/256;
                foreach(var (nx,ny) in new[]{(x-1,y),(x+1,y),(x,y-1),(x,y+1)})
                    if(nx>=0&&nx<256&&ny>=0&&ny<256&&mask[ny*256+nx]){mask[ny*256+nx]=false;queue.Enqueue(ny*256+nx);}
            }
            areas.Add(area);
        }
        Assert.Contains(areas,n=>n>=4&&n<40);
        Assert.Contains(areas,n=>n>=40&&n<300);
        Assert.Contains(areas,n=>n>=300);
    }
    [Fact] public void HighFlatMountainShelvesReceiveNoBareSoil()
    {
        var a=Map();TerrainTopologyMaterialPainter.Apply(a,Heights(20),Options(125),out _);
        for(int y=0;y<a.Height;y++)for(int x=0;x<a.Width;x++)Assert.Equal(0,Weight(a.GetCell(x,y),8));
    }
    [Fact] public void LowShelfBesideMountainReceivesNoBareSoil()
    {
        var a=Map();var h=Heights(2.5f);
        for(int y=0;y<33;y++)for(int x=17;x<33;x++)h.Samples[y*33+x]=20;
        TerrainTopologyMaterialPainter.Apply(a,h,Options(125),out _);
        // x=120 is locally flat but the 16-unit neighbourhood reaches the mountain.
        for(int y=16;y<240;y++)Assert.Equal(0,Weight(a.GetCell(120,y),8));
    }
    [Fact] public void ExplicitShoreProtectionPreservesShallowBandIncludingSharedPalettes()
    {
        var a=Map();var h=Heights(2.5f);
        for(int y=0;y<33;y++)for(int x=0;x<9;x++)h.Samples[y*33+x]=x<6?-3:1;
        Array.Fill(a.PackedMaterialIds,TerrainMaterialPackEncoding.EncodeMaterialIds(new[]{0,2,3,6,8,9}));
        for(int i=0;i<a.PackedMaterialAlphas.Length;i++)a.PackedMaterialAlphas[i]=(uint)(i*7919)&0x3fffffffu;
        var before=a.Clone();var options=Options(125);options.PreserveExistingWaterAndBeach=true;
        TerrainTopologyMaterialPainter.Apply(a,h,options,out _);
        for(int y=0;y<256;y++)for(int x=0;x<72;x++)
        {
            Assert.Equal(before.PackedMaterialIds[a.GetMaterialIdBlockIndex(x,y)],a.PackedMaterialIds[a.GetMaterialIdBlockIndex(x,y)]);
            Assert.Equal(before.PackedMaterialAlphas[y*256+x],a.PackedMaterialAlphas[y*256+x]);
        }
        Assert.False(before.PackedMaterialAlphas.SequenceEqual(a.PackedMaterialAlphas));
    }
    [Fact] public void WaterAndExcludedSharedBlocksAreUntouched()
    {
        var a=Map();var before=a.Clone();TerrainTopologyMaterialPainter.Apply(a,Heights(-2),Options(4),out _);
        Assert.Equal(before.PackedMaterialIds,a.PackedMaterialIds);Assert.Equal(before.PackedMaterialAlphas,a.PackedMaterialAlphas);
        TerrainTopologyMaterialPainter.Apply(a,Heights(),Options(4),out _,activeMaterialCellPredicate:(x,y)=>x!=0||y!=0);
        Assert.Equal(before.PackedMaterialIds[0],a.PackedMaterialIds[0]);
        foreach(int i in new[]{0,1,256,257})Assert.Equal(before.PackedMaterialAlphas[i],a.PackedMaterialAlphas[i]);
    }
    [Theory]
    [InlineData(false,0)] [InlineData(true,5)]
    public void ExportPreservesNativeBlendingOnlyAfterProceduralGeneration(bool native,int sharpness)
    {
        Assert.True(new EmbeddedMaterialSetLibrary().TryRead("colony02_01.xml",out var text));
        var p=new Anno1800IslandTool.Core.Models.IslandProject();
        p.WorldMachineImport=new(){NativeMaterialBlending=native,SetText=text,MaterialIds=new[]{9}};
        p.EffectiveMaterialSetName="colony02_01.xml";p.Rd3d.MaterialSetFileName="set.xml";p.Rd3dFilePath="rd3d.xml";
        p.RawContent.MaterialSetText=text;
        var files=new Dictionary<string,byte[]>{{"rd3d.xml",System.Text.Encoding.UTF8.GetBytes("<Root><Terrain><MaterialSetFileName>set.xml</MaterialSetFileName></Terrain></Root>")}};
        WorldMachineAssetExport.Overlay(p,files);
        string path="data/config/engine/material_sets/island_surface_"+p.WorldMachineImport.Key+".xml";
        var set=new MaterialSetReader().Read(path,System.Text.Encoding.UTF8.GetString(files[path]));
        Assert.Equal(sharpness,set.Materials.Single(m=>m.Id==9).AlphaSharpness);
        Assert.Equal(6,set.Materials.Single(m=>m.Id==8).AlphaSharpness);
    }
}
