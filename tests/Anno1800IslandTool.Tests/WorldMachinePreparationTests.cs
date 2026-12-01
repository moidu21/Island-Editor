using System.Text.Json.Nodes;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Pipeline.Editing;
using Anno1800IslandTool.Pipeline.Import;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class WorldMachinePreparationTests
{
    [Fact]
    public void MetadataOverridesKeepClusterMasksObjectsAndIndependentBuffers()
    {
        var project = new IslandProject();
        project.Metadata.OriginalIslandInternalName = "test_island";
        project.Rd3d.GridWidth = project.Rd3d.GridHeight = 2048;
        WorldMachineCleanImport.CompleteMetadataPages(project);
        var pages = project.MeshPages.Values.Where(p => p.Key.Lod == 0).ToArray();
        Assert.Equal(4, pages.Length);
        pages[0].Clusters[10].UsedMaterialBits = 37;
        pages[1].Clusters[0].GroundObjects.Add(new() { Id = 71, ObjectFileName = "test.cfg" });
        WorldMachineCleanImport.CompleteMetadataPages(project);
        var writer = new MeshPageXmlWriter();
        foreach (var page in pages)
            Assert.Equal(writer.WriteFullPageFromModel(page),
                System.Text.Encoding.UTF8.GetString(project.GeneratedBinaryFileReplacements[page.OriginalRelativePath]));
        var first = project.GeneratedBinaryFileReplacements[pages[2].OriginalRelativePath];
        var second = project.GeneratedBinaryFileReplacements[pages[3].OriginalRelativePath];
        Assert.Equal(first, second);
        first[0] ^= 0xff;
        Assert.NotEqual(first[0], second[0]);
    }

    [Fact]
    public void DamagedOrTruncatedPngIsRejected()
    {
        var bytes=Map(0);bytes[^1]^=1;
        Assert.Throws<InvalidDataException>(()=>WorldMachineImage.Read(bytes));
        Assert.Throws<InvalidDataException>(()=>WorldMachineImage.Read(Map(0)[..^12]));
    }
    private static byte[] Map(int biome,bool markers=true)
    {
        byte[] rgba=[10,100,145,255,20,110,125,255,30,120,105,255,40,130,85,255];
        if(markers){rgba[0]=rgba[8]=17;rgba[1]=rgba[9]=42;rgba[2]=rgba[10]=(byte)(30+60*biome);}
        return new WorldMachineImage(2,2,rgba).WriteRgb();
    }
    [Theory][InlineData(0,"OW")][InlineData(1,"NW")][InlineData(2,"AR")][InlineData(3,"EN")]
    public void MarkersAreRemovedAndRowsFlippedOnce(int index,string expected)
    {
        var result=WorldMachinePreparation.PrepareWeights(Map(index),out var biome);
        Assert.Equal(expected,biome);
        Assert.Equal(new byte[]{40,130,85,255,40,130,85,255,20,110,125,255,20,110,125,255},result.Rgba);
        Assert.Equal(result.Rgba,WorldMachineImage.Read(result.WriteRgb()).Rgba);
        Assert.Throws<InvalidDataException>(()=>WorldMachinePreparation.PrepareWeights(result.WriteRgb(),out _));
    }
    [Theory][InlineData(0)][InlineData(1)][InlineData(2)]
    public void InvalidWeightsAreRejected(int kind)
    {
        var map=WorldMachineImage.Read(Map(0));
        if(kind==0)map.Rgba[8]=0;
        if(kind==1)map.Rgba[10]=90;
        if(kind==2)map.Rgba[4]=200;
        Assert.Throws<InvalidDataException>(()=>WorldMachinePreparation.PrepareWeights(map.WriteRgb(),out _));
    }
    [Theory][InlineData(192)][InlineData(320)][InlineData(384)][InlineData(768)][InlineData(2040)]
    public void NativePackagePreservesRawDataAndPreparedPackages(int size)
    {
        var root=Path.Combine(Path.GetTempPath(),"wm-native-"+Guid.NewGuid());Directory.CreateDirectory(Path.Combine(root,"exports"));
        try
        {
            var raw=Raw(size);var path=Path.Combine(root,"exports/island.glb");File.WriteAllBytes(path,raw);File.WriteAllBytes(Path.Combine(root,"exports/weights_raw.png"),Map(3));
            var manifest=WorldMachinePreparation.PrepareIfNeeded(path);var package=WorldMachinePackage.Read(manifest);
                        foreach(var target in new[]{"OW","NW","AR","EN"}){
                var mapping=WorldMachineImport.ResolveMaterials(package,new Anno1800IslandTool.Core.Models.IslandProject(),target);
                Assert.Equal(3,mapping.Ids.Distinct().Count());
                Assert.Equal(target switch{"OW"=>"terra_01.xml","NW"=>"south_america_01.xml","AR"=>"arctic_01.xml",_=>"colony02_01.xml"},mapping.Name);
                Assert.Equal("EN",package.Biome);
            }
            Assert.Throws<InvalidDataException>(()=>WorldMachineImport.ResolveMaterials(package,new Anno1800IslandTool.Core.Models.IslandProject(),"invalid"));
            Assert.Equal(size,package.Size);Assert.Equal("EN",package.Biome);Assert.Equal(5,package.VerifiedHashes);Assert.Equal(20,package.SeaLevel);
                        Assert.Equal(raw,File.ReadAllBytes(path));
            File.WriteAllText(Path.Combine(root,"Template_Iles_Anno_1800.tmd"),"snapshot");
            WorldMachinePreparation.PrepareIfNeeded(path);
            Assert.Equal("snapshot",File.ReadAllText(Path.Combine(root,"packages/EN/template_snapshot.tmd")));Assert.Equal(manifest,File.ReadAllText(Path.Combine(root,"Dernier_export.txt")));
            
            Assert.Equal(manifest,WorldMachinePreparation.PrepareIfNeeded(manifest));
            var glb=Path.Combine(root,"packages/EN/island.glb");var prepared=File.ReadAllBytes(glb);
            Assert.Equal(Path.GetFullPath(glb),WorldMachinePreparation.PrepareIfNeeded(glb));Assert.Equal(prepared,File.ReadAllBytes(glb));
            var rawJson=JsonNode.Parse(raw.AsSpan(20,BitConverter.ToInt32(raw,12)))!;
            var cookedJson=JsonNode.Parse(prepared.AsSpan(20,BitConverter.ToInt32(prepared,12)))!;
            foreach(var key in new[]{"accessors","meshes","nodes","scenes","materials","textures"})Assert.True(JsonNode.DeepEquals(rawJson[key],cookedJson[key]),key);
            int binaryLength=rawJson["buffers"]![0]!["byteLength"]!.GetValue<int>();
            Assert.Equal(raw.AsSpan(28+BitConverter.ToInt32(raw,12),binaryLength).ToArray(),prepared.AsSpan(28+BitConverter.ToInt32(prepared,12),binaryLength).ToArray());
                        File.Delete(Path.Combine(root,"Dernier_export.txt"));Directory.CreateDirectory(Path.Combine(root,"Dernier_export.txt"));
            Assert.True(Record.Exception(()=>WorldMachinePreparation.PrepareIfNeeded(path)) is IOException or UnauthorizedAccessException);Assert.Equal(prepared,File.ReadAllBytes(glb));
            Directory.Delete(Path.Combine(root,"Dernier_export.txt"));File.WriteAllText(Path.Combine(root,"Dernier_export.txt"),manifest);
            // Failed preparation must preserve the last valid package and success marker.
            File.WriteAllBytes(path,Raw(123));Assert.Throws<InvalidDataException>(()=>WorldMachinePreparation.PrepareIfNeeded(path));Assert.Equal(prepared,File.ReadAllBytes(glb));
            Assert.Equal(manifest,File.ReadAllText(Path.Combine(root,"Dernier_export.txt")));
            File.WriteAllBytes(path,Raw(size,141));Assert.Throws<InvalidDataException>(()=>WorldMachinePreparation.PrepareIfNeeded(path));
            File.Delete(Path.Combine(root,"exports/weights_raw.png"));Assert.Throws<InvalidDataException>(()=>WorldMachinePreparation.PrepareIfNeeded(path));
            Assert.Empty(Directory.GetDirectories(Path.Combine(root,"packages"),".preparation-*"));
        }
        finally{Directory.Delete(root,true);}
    }
    [Theory]
    [InlineData(192, "NW")]
    [InlineData(320, "EN")]
    public void CombinedCanvasMatchesSeparatePreparationOnPartialTemplate(int size, string biome)
    {
        var folder = Directory.CreateTempSubdirectory("wm-canvas-");
        try
        {
            var exports = folder.CreateSubdirectory("exports");
            string mesh = Path.Combine(exports.FullName, "island.glb");
            File.WriteAllBytes(mesh, Raw(size));
            File.WriteAllBytes(Path.Combine(exports.FullName, "weights_raw.png"), Map(1));
            var package = WorldMachinePreparation.Open(mesh);
            var reference = LoadPartialTemplate();
            var combined = LoadPartialTemplate();
            var mapping = WorldMachineImport.ResolveMaterials(package, reference, biome);
            var editor = new IslandProjectEditor();

            WorldMachineCleanImport.Reset(reference, size, "test_island");
            WorldMachineImport.PrepareCanvas(reference, package);
            editor.ReplaceMaterialSet(reference, mapping.Name, mapping.Text, null, true, false);
            editor.PrepareWorldMachineCanvas(combined, package, "test_island", mapping.Name, mapping.Text);

            Assert.Equal(reference.RawContent.RootText, combined.RawContent.RootText);
            Assert.Equal(reference.RawContent.GameDataText, combined.RawContent.GameDataText);
            Assert.Equal(reference.RawContent.Rd3dText, combined.RawContent.Rd3dText);
            Assert.Equal(reference.Root.ActiveMapGridBits, combined.Root.ActiveMapGridBits);
            Assert.Equal(reference.GameData.TerrainHeightMap.Samples, combined.GameData.TerrainHeightMap.Samples);
            Assert.Equal(reference.Rd3d.MaterialMap.PackedMaterialAlphas, combined.Rd3d.MaterialMap.PackedMaterialAlphas);
            Assert.Equal(reference.Rd3d.MaterialMap.PackedMaterialIds, combined.Rd3d.MaterialMap.PackedMaterialIds);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    private static IslandProject LoadPartialTemplate()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "TestData", "WorldMachineEmptyBase.zip");
        var project = new IslandImporter().Import(path, new() { ReadPagePayloads = false });
        var grid = project.Root.ActiveMapGrid;
        var cells = new bool[grid.X * grid.Y];
        cells[0] = cells[cells.Length / 2] = true;
        project.Root.ActiveMapGridBits = ActiveMapGridMaskCodec.Encode(grid, cells);
        project.Root.ActiveMapRect = project.Metadata.ActiveMapRect = ActiveMapGridMaskCodec.ComputeActiveRect(grid, cells);
        return project;
    }

    internal static byte[] Raw(int size,float height=50)
    {
        using var data=new MemoryStream();using var writer=new BinaryWriter(data);var views=new JsonArray();var accessors=new JsonArray();
        int Access(float[] values,string type,int components)
        {
            int offset=(int)data.Length;foreach(var v in values)writer.Write(v);
            views.Add(new JsonObject{["buffer"]=0,["byteOffset"]=offset,["byteLength"]=values.Length*4});
            accessors.Add(new JsonObject{["bufferView"]=views.Count-1,["componentType"]=5126,["count"]=values.Length/components,["type"]=type});return accessors.Count-1;
        }
        int pos=Access([0,0,0,size,height,0,0,20,size],"VEC3",3),norm=Access([0,1,0,0,1,0,0,1,0],"VEC3",3),uv=Access([0,0,1,0,0,1],"VEC2",2);
        accessors[pos]!["min"]=new JsonArray(0,0,0);accessors[pos]!["max"]=new JsonArray(size,height,size);
        int offset=(int)data.Length;writer.Write((uint)0);writer.Write((uint)2);writer.Write((uint)1);
        views.Add(new JsonObject{["buffer"]=0,["byteOffset"]=offset,["byteLength"]=12});accessors.Add(new JsonObject{["bufferView"]=views.Count-1,["componentType"]=5125,["count"]=3,["type"]="SCALAR"});
        var png=Map(0,false);offset=(int)data.Length;writer.Write(png);views.Add(new JsonObject{["buffer"]=0,["byteOffset"]=offset,["byteLength"]=png.Length});
        var json=JsonNode.Parse("""
        {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],"nodes":[{"mesh":0}],"meshes":[{"primitives":[{"attributes":{"POSITION":0,"NORMAL":1,"TEXCOORD_0":2},"indices":3,"material":0}]}],"materials":[{"pbrMetallicRoughness":{"baseColorTexture":{"index":0},"metallicRoughnessTexture":{"index":0}},"normalTexture":{"index":0}}],"textures":[{"source":0}]}
        """)!;
        json["images"]=new JsonArray(new JsonObject{["bufferView"]=views.Count-1,["mimeType"]="image/png"});json["bufferViews"]=views;json["accessors"]=accessors;json["buffers"]=new JsonArray(new JsonObject{["byteLength"]=(int)data.Length});
        var text=System.Text.Encoding.UTF8.GetBytes(json.ToJsonString());int jl=(text.Length+3)&~3,bl=((int)data.Length+3)&~3;
        using var output=new MemoryStream();using var result=new BinaryWriter(output);result.Write(0x46546c67);result.Write(2);result.Write(28+jl+bl);result.Write(jl);result.Write(0x4e4f534a);result.Write(text);for(int i=text.Length;i<jl;i++)result.Write((byte)32);result.Write(bl);result.Write(0x004e4942);result.Write(data.ToArray());while(output.Length<28+jl+bl)result.Write((byte)0);return output.ToArray();
    }
}
