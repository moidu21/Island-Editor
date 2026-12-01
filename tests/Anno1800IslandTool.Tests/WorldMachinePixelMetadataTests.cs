using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class WorldMachinePixelMetadataTests
{
    internal static WorldMachineImage Image(int biome=0,int size=768,int seaLevel=20)
    {
        var image=new WorldMachineImage(12,4,new byte[12*4*4]);
        for(int i=0;i<image.Rgba.Length;i+=4){image.Rgba[i]=255;image.Rgba[i+3]=255;}
        foreach(int y in new[]{0,3}) {
            int p=y*12*4;image.Rgba[p]=17;image.Rgba[p+1]=42;image.Rgba[p+2]=(byte)(30+60*biome);
            Header(image,y,biome,size,seaLevel);
        }
        return image;
    }
    private static void Header(WorldMachineImage image,int row,int biome,int size,int seaLevel=20)
    {
        byte[] bytes=[65,78,78,79,1,(byte)biome,(byte)(size>>8),(byte)size,(byte)seaLevel,140,1,0];
        bytes[11]=(byte)(bytes.Take(11).Sum(b=>(int)b)%256);
        for(int i=0;i<24;i++)image.Rgba[(row*image.Width+1+i/3)*4+i%3]=(byte)((i%2==0?bytes[i/2]>>4:bytes[i/2]&15)*16+8);
    }
    [Theory][InlineData(17)][InlineData(20)][InlineData(25)][InlineData(120)]
    public void GlobalSeaLevelReachesPackageSamplerAndSavedState(int sea)
    {
        var root=Path.Combine(Path.GetTempPath(),"wm-sea-"+Guid.NewGuid());Directory.CreateDirectory(root);
        try{
            var glb=Path.Combine(root,"island.glb");File.WriteAllBytes(glb,WorldMachinePreparationTests.Raw(192));
            File.WriteAllBytes(Path.Combine(root,"island_weights.png"),Image(0,192,sea).WriteRgb());
            var package=WorldMachinePackage.Read(WorldMachinePreparation.PrepareIfNeeded(glb));
            Assert.Equal(sea,package.SeaLevel);Assert.Equal(192,package.Size);
            Assert.True(new WorldMachineSampler(package).Sample(192,0,out _,out _,out float height));Assert.Equal(50-sea,height,3);
            // The mesh fixture is triangular; the optional relief supplies the full square.
            File.WriteAllBytes(Path.Combine(root,"island_relief.png"),WorldMachineReliefTests.Png([0,7111,2844,8000],2,0));
            package=WorldMachinePackage.Read(WorldMachinePreparation.PrepareIfNeeded(glb));
            var baked=WorldMachineImport.Bake(package,[1,2,3],[0,1,2,3]);
            var project=new Anno1800IslandTool.Core.Models.IslandProject();WorldMachineImport.SaveSource(project,package,baked.State);
            var saved=System.Text.Json.JsonSerializer.Deserialize<Anno1800IslandTool.Core.Models.WorldMachineImportState>(project.GeneratedBinaryFileReplacements[WorldMachineImport.StatePath])!;Assert.Equal(sea,saved.SeaLevel);
            using var manifest=System.Text.Json.JsonDocument.Parse(package.Files["island.anno.json"]);Assert.Equal(sea,manifest.RootElement.GetProperty("seaLevel").GetSingle());
        }finally{Directory.Delete(root,true);}
    }
    [Theory][InlineData(16)][InlineData(121)]
    public void UnsupportedGlobalSeaLevelIsRejected(int sea)=>Assert.Throws<InvalidDataException>(()=>WorldMachinePixelMetadata.Read(Image(0,768,sea)));
    [Fact] public void ContradictorySeaLevelsAndRecognizedDamagedHeaderAreRejected()
    {
        var image=Image();Header(image,3,0,768,25);Assert.Throws<InvalidDataException>(()=>WorldMachinePixelMetadata.Read(image));
        image=Image();image.Rgba[(1+23/3)*4+23%3]^=16;Assert.Throws<InvalidDataException>(()=>WorldMachinePixelMetadata.Read(image));
    }
    [Theory]
    [InlineData(0,192)][InlineData(1,320)][InlineData(2,384)][InlineData(3,768)][InlineData(0,2040)]
    public void ReadsMetadataAndRemovesAllReservedPixelsWithoutChangingSource(int biome,int size)
    {
        var image=Image(biome,size);var png=image.WriteRgb();var before=png.ToArray();
        var decoded=WorldMachinePixelMetadata.Read(WorldMachineImage.Read(png));
        Assert.Equal(size,decoded!.Size);Assert.Equal(biome,decoded.BiomeIndex);
        var clean=WorldMachinePreparation.PrepareWeights(png,out var name);
        Assert.Equal(decoded.Biome,name);Assert.Equal(before,png);
        for(int i=0;i<clean.Rgba.Length;i+=4){Assert.Equal(255,clean.Rgba[i]);Assert.Equal(0,clean.Rgba[i+1]);Assert.Equal(0,clean.Rgba[i+2]);}
    }
    [Fact] public void SingleValidCopyAndVerticalFlipAreAccepted()
    {
        var image=Image();image.Rgba[4]=0;
        Assert.Equal(768,WorldMachinePixelMetadata.Read(image)!.Size);
        var flipped=new byte[image.Rgba.Length];
        for(int y=0;y<4;y++)image.Rgba.AsSpan(y*48,48).CopyTo(flipped.AsSpan((3-y)*48));
        Assert.Equal(768,WorldMachinePixelMetadata.Read(new(12,4,flipped))!.Size);
        WorldMachinePreparation.PrepareWeights(image.WriteRgb(),out _);
    }
    [Fact] public void ConflictingHeadersAndMarkersAreRejected()
    {
        var image=Image();Header(image,3,0,320);
        Assert.Throws<InvalidDataException>(()=>WorldMachinePixelMetadata.Read(image));
        image=Image();image.Rgba[2]=90;
        Assert.Throws<InvalidDataException>(()=>WorldMachinePixelMetadata.Read(image));
    }
    [Fact] public void InvalidChecksumOrVersionDoesNotInventMetadata()
    {
        var image=Image();image.Rgba[4]=0;image.Rgba[3*48+4]=0;
        Assert.Null(WorldMachinePixelMetadata.Read(image));
    }
    [Theory]
    [InlineData("Belle Île_du_Nord_weights.PNG","belle île_du_nord")]
    [InlineData("Ile_weights_weights.png","ile_weights")]
    public void NamesPreserveSpacesAccentsAndEarlierSuffixes(string file,string expected)
        =>Assert.Equal(expected,WorldMachinePixelMetadata.NameFromWeights(file));

    [Fact] public void NamedExportChecksSizeWithoutWritingBesideSources()
    {
        var folder=Path.Combine(Path.GetTempPath(),"wm-meta-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try {
            var glb=Path.Combine(folder,"Belle Île.glb");var weights=Path.Combine(folder,"Belle Île_weights.png");
            var raw=WorldMachinePreparationTests.Raw(192);File.WriteAllBytes(glb,raw);
            File.WriteAllBytes(weights,Image(0,320).WriteRgb());
            Assert.Throws<InvalidDataException>(()=>WorldMachinePreparation.PrepareIfNeeded(glb));
            Assert.False(File.Exists(Path.ChangeExtension(glb,".json")));
            var png=Image(0,192).WriteRgb();File.WriteAllBytes(weights,png);
            var prepared=WorldMachinePreparation.PrepareIfNeeded(glb);var package=WorldMachinePackage.Read(prepared);
            Assert.Equal(192,package.Size);Assert.Equal("OW",package.Biome);
            Assert.False(File.Exists(Path.ChangeExtension(glb,".json")));
            Assert.Equal(2,Directory.GetFiles(folder).Length);
            Assert.Equal(raw,File.ReadAllBytes(glb));Assert.Equal(png,File.ReadAllBytes(weights));
        } finally {Directory.Delete(folder,true);}
    }
}


