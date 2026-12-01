using System.Xml.Linq;
using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Pipeline.Editing;
using Anno1800IslandTool.Pipeline.Services;
using Anno1800IslandTool.Pipeline.Validation;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class Rd3dLevelRepairTests
{
    [Theory]
    [InlineData(5)]
    [InlineData(4)]
    public void RawHeightBoundsMatchEverySampleOnPartialAndMisalignedLevels(int firstWidth)
    {
        const int sw = 20, sh = 14;
        var project = new IslandProject();
        project.Root.MapSize = 0; // Use the declared rectangular levels without resizing.
        var raw = Enumerable.Range(0, sw * sh).Select(i => (float)((i * 1237 + 32767) % 65536)).ToArray();
        raw[8 * sw + 8] = 32767;
        raw[^1] = 65535;
        project.GameData.TerrainHeightMap = new CoarseHeightMap { Width = sw, Height = sh, Samples = raw,
            SampleEncoding = TerrainHeightSampleEncoding.GameDataRawUInt16 };
        var dims = new[] { (firstWidth, 4, 2), (3, 2, 4), (2, 1, 8) };
        var levels = dims.Select(d => XElement.Parse(Level(d.Item1, d.Item3, d.Item1)));
        var doc = new XDocument(new XElement("Content", new XElement("Levels", levels)));
        foreach (var (element, dim) in doc.Descendants("Levels").Single().Elements().Zip(dims))
            foreach (var height in element.Descendants("height")) height.Value = dim.Item2.ToString();
        project.RawContent.Rd3dText = doc.ToString(SaveOptions.DisableFormatting);
        new ProjectTextRegenerator().RegenerateRd3dText(project);
        var actual = XDocument.Parse(project.RawContent.Rd3dText).Descendants("Levels").First().Elements();
        foreach (var (element, (w, h, step)) in actual.Zip(dims))
        {
            var mins = element.Element("MinYArray")!.Element("map")!.Value.Split(' ').Select(int.Parse).ToArray();
            var maxs = element.Element("MaxYArray")!.Element("map")!.Value.Split(' ').Select(int.Parse).ToArray();
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var samples = from sy in Enumerable.Range(y * step * 2, Math.Min(step * 2 + 1, sh - y * step * 2))
                              from sx in Enumerable.Range(x * step * 2, Math.Min(step * 2 + 1, sw - x * step * 2))
                              select Math.Max(-8f, TerrainHeightEncoding.GameDataRawToWorldHeight((int)raw[sy * sw + sx]));
                Assert.Equal(Math.Max(-8, (int)Math.Floor(samples.Min()) - 2), mins[y * w + x]);
                Assert.Equal((int)Math.Ceiling(samples.Max()) + 2, maxs[y * w + x]);
            }
        }
    }

    static string Level(int width,int step,int declared) => $"<None><MinYArray><width>{width}</width><height>{width}</height><map>{string.Join(" ",new int[width*width])}</map></MinYArray><MaxYArray><width>{width}</width><height>{width}</height><map>{string.Join(" ",new int[width*width])}</map></MaxYArray><HasMeshArray><x>{width}</x><y>{width}</y><bits>{string.Join(" ",new int[((width+31)/32)*4*width])}</bits></HasMeshArray><LevelSizeX>{declared}</LevelSizeX><LevelSizeZ>{declared}</LevelSizeZ><NodeSizeWS>{step}</NodeSizeWS></None>";
    [Fact]
    public void Existing1920ProjectRepairsScalarsFarCoverageAndHeightBounds()
    {
        var p=new IslandProject();p.Root.MapSize=1920;p.Root.ActiveMapGrid=new Int2(240,240);
        var mask=new bool[240*240];mask[^1]=true;p.Root.ActiveMapGridBits=ActiveMapGridMaskCodec.Encode(p.Root.ActiveMapGrid,mask);
        p.Rd3d.GridWidth=p.Rd3d.GridHeight=61440;
        p.GameData.TerrainHeightMap=new CoarseHeightMap{Width=3841,Height=3841,SampleEncoding=TerrainHeightSampleEncoding.WorldUnits,Samples=new float[3841*3841]};
        p.GameData.TerrainHeightMap.Samples[^1]=86.875f;
        // Nine placeholder levels followed by real LOD9 metadata.
        p.RawContent.Rd3dText="<Content><Levels>"+string.Concat(Enumerable.Repeat("<None/>",9))+Level(4,512,1)+"</Levels></Content>";
        // Explicit open/close tags match native interpreted input.
        p.RawContent.Rd3dText=p.RawContent.Rd3dText.Replace("<None/>","<None></None>");
        Assert.True(new Rd3dContractValidator().Validate(p).HasErrors);
        new ProjectTextRegenerator().RegenerateRd3dText(p);
        Assert.False(new Rd3dContractValidator().Validate(p).HasErrors);
        var level=XDocument.Parse(p.RawContent.Rd3dText).Descendants("Levels").First().Elements().Last();
        Assert.Equal("4",level.Element("LevelSizeX")!.Value);
        Assert.Equal("4",level.Element("LevelSizeZ")!.Value);
        Assert.True(int.Parse(level.Element("MaxYArray")!.Element("map")!.Value.Split(' ').Last())>=87);
        var bits=level.Element("HasMeshArray")!.Element("bits")!.Value.Split(' ').Select(int.Parse).ToArray();
        Assert.Equal(16,bits.Length);Assert.NotEqual(0,bits[12]&8);
    }
    [Fact]
    public void RoundedLevelsSampleFixedNodeSpacingAndSharedBoundaries()
    {
        var p=new IslandProject();p.Root.MapSize=24;p.Rd3d.GridWidth=p.Rd3d.GridHeight=768;
        p.GameData.TerrainHeightMap=new CoarseHeightMap{Width=49,Height=49,SampleEncoding=TerrainHeightSampleEncoding.WorldUnits,Samples=new float[49*49]};
        p.GameData.TerrainHeightMap.Samples[28]=70; // x=14 belongs to first 16-unit node, not second.
        p.GameData.TerrainHeightMap.Samples[32]=50; // Shared edge x=16 must be inside both bounds.
        p.RawContent.Rd3dText="<Content><Levels>"+Level(2,16,1)+"</Levels></Content>";
        new ProjectTextRegenerator().RegenerateRd3dText(p);
        var max=XDocument.Parse(p.RawContent.Rd3dText).Descendants("MaxYArray").Single().Element("map")!.Value.Split(' ').Select(int.Parse).ToArray();
        Assert.Equal(72,max[0]);Assert.Equal(52,max[1]);
    }
    [Fact]
    public void ResizeSynchronizesLevelScalarsWithArrays()
    {
        var p=new IslandProject();p.Root.MapSize=p.Metadata.MapSize=16;
        p.RawContent.Rd3dText="<Content><Levels>"+Level(2,8,2)+"</Levels></Content>";
        IslandCanvasResizer.Resize(p,32);
        var xml=XDocument.Parse(p.RawContent.Rd3dText);
        Assert.Equal("4",xml.Descendants("LevelSizeX").Single().Value);
        Assert.Equal("4",xml.Descendants("LevelSizeZ").Single().Value);
    }

    [Theory]
    [InlineData(192,1,1)]
    [InlineData(384,2,1)]
    [InlineData(768,3,2)]
    [InlineData(2040,8,4)]
    public void Resize320UsesExplicitFarLodNodeSize(int size,int expected8,int expected9)
    {
        var p=new IslandProject();p.Root.MapSize=p.Metadata.MapSize=320;
        p.RawContent.Rd3dText="<Content><Levels>"+Level(2,256,2)+Level(1,512,1)+"</Levels></Content>";
        IslandCanvasResizer.Resize(p,size);
        var levels=XDocument.Parse(p.RawContent.Rd3dText).Descendants("Levels").Single().Elements().ToArray();
        CheckDimensions(levels[0],expected8);CheckDimensions(levels[1],expected9);
    }
    [Fact]
    public void ExportPreparationRepairsAlreadySavedWrongFarLevelsAndIsIdempotent()
    {
        var p=new IslandProject();p.Root.MapSize=p.Metadata.MapSize=384;
        p.Rd3d.GridWidth=p.Rd3d.GridHeight=384*32;
        p.RawContent.Rd3dText="<Content><Levels>"+string.Concat(Enumerable.Repeat("<None></None>",8))+Level(3,256,3)+Level(2,512,2)+"</Levels></Content>";
        Assert.True(new Rd3dContractValidator().Validate(p).HasErrors);
        var generator=new ProjectTextRegenerator();generator.RegenerateRd3dText(p);
        Assert.False(new Rd3dContractValidator().Validate(p).HasErrors);
        var levels=XDocument.Parse(p.RawContent.Rd3dText).Descendants("Levels").Single().Elements().ToArray();
        CheckDimensions(levels[8],2);CheckDimensions(levels[9],1);
        var first=p.RawContent.Rd3dText;generator.RegenerateRd3dText(p);Assert.Equal(first,p.RawContent.Rd3dText);
    }
    static void CheckDimensions(XElement level,int size)
    {
        Assert.Equal(size.ToString(),level.Element("LevelSizeX")!.Value);
        Assert.Equal(size.ToString(),level.Element("LevelSizeZ")!.Value);
        foreach(var name in new[]{"MinYArray","MaxYArray"}){
            var grid=level.Element(name)!;Assert.Equal(size.ToString(),grid.Element("width")!.Value);
            Assert.Equal(size.ToString(),grid.Element("height")!.Value);
            Assert.Equal(size*size,grid.Element("map")!.Value.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length);
        }
        var mask=level.Element("HasMeshArray")!;Assert.Equal(size.ToString(),mask.Element("x")!.Value);
        Assert.Equal(size.ToString(),mask.Element("y")!.Value);
        Assert.Equal(((size+31)/32)*4*size,mask.Element("bits")!.Value.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length);
    }
}
