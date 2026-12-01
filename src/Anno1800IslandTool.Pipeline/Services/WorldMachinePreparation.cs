using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using SharpGLTF.Schema2;

namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>Native, lossless preparation of a World Machine raw export.</summary>
public static class WorldMachinePreparation
{
    public static string PrepareIfNeeded(string input)
        => PrepareIfNeeded(input,out _);

    public static WorldMachinePackage Open(string input)
    {
        var path=PrepareIfNeeded(input,out var validated);
        return validated ?? WorldMachinePackage.Read(path);
    }

    private static string PrepareIfNeeded(string input,out WorldMachinePackage? validated)
    {
        validated=null;
        if(!Path.GetExtension(input).Equals(".glb",StringComparison.OrdinalIgnoreCase))return input;
        input=Path.GetFullPath(input);
        var bytes=File.ReadAllBytes(input);
        var (json,binary)=ReadGlb(bytes);
        // Prepared GLBs must never pass through marker removal or orientation conversion again.
        if(json["extras"]?["annoTerrain"] is not null)return input;
        var folder=Path.GetDirectoryName(input)!;
        var namedWeights=Path.Combine(folder,Path.GetFileNameWithoutExtension(input)+"_weights.png");
        bool named=File.Exists(namedWeights);
        var weightsPath=named?namedWeights:Path.Combine(folder,"weights_raw.png");
        if(!File.Exists(weightsPath))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Export World Machine incomplet : weights_raw.png est absent à côté du GLB. Effectuez Final Build."));
        var rawWeights=File.ReadAllBytes(weightsPath);
        var weightImage=WorldMachineImage.Read(rawWeights);
        var pixelMetadata=WorldMachinePixelMetadata.Read(weightImage);
        if(named)WorldMachinePixelMetadata.NameFromWeights(weightsPath);
        WorldMachineImage? detail = null;
        string surfacePath = Path.Combine(folder, Path.GetFileNameWithoutExtension(input) + "_surface.png");
        if (named && pixelMetadata != null && WorldMachinePixelMetadata.ReadSurfaceKey(weightImage) is int key && File.Exists(surfacePath))
        {
            var raw = WorldMachineImage.Read(File.ReadAllBytes(surfacePath));
            if (raw.Width != weightImage.Width || raw.Height != weightImage.Height ||
                WorldMachinePixelMetadata.Read(raw) != pixelMetadata || WorldMachinePixelMetadata.ReadSurfaceKey(raw) != key)
                throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Le PNG de surface ne correspond pas au PNG de poids. Utilisez les fichiers du même Final Build."));
            detail = OrientMap(raw, hasMetadata: true, validateWeights: false);
        }
        var weights=PrepareWeights(weightImage,out var biome);
        var root=named?Path.Combine(AppContext.BaseDirectory,"workspace","world-machine",Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(input))).Substring(0,16)):
            Directory.GetParent(folder)?.FullName ?? throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Dossier du template introuvable."));
        var packages=Path.Combine(root,"packages");Directory.CreateDirectory(packages);
        var stage=Path.Combine(packages,".preparation-"+Guid.NewGuid().ToString("N"));
        var destination=Path.Combine(packages,biome);
        Directory.CreateDirectory(Path.Combine(stage,"textures"));
        try
        {
            // SharpGLTF validates accessors, indices and topology; the output keeps all original bytes.
            var model=ModelRoot.Load(input);
            var positions=new List<Vector3>();int triangles=0;
            foreach(var node in Node.Flatten(model.DefaultScene ?? throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Export incomplet : scène GLB absente."))))
            {
                if(node.Mesh is null)continue;
                var transform=node.WorldMatrix;
                foreach(var primitive in node.Mesh.Primitives)
                {
                    if(primitive.GetVertexAccessor("NORMAL") is null || primitive.GetVertexAccessor("TEXCOORD_0") is null)
                        throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Export incomplet : normales et UV0 requis."));
                    positions.AddRange(primitive.GetVertexAccessor("POSITION").AsVector3Array().Select(p=>Vector3.Transform(p,transform)));
                    triangles+=primitive.GetTriangleIndices().Count();
                }
            }
            if(positions.Count==0 || triangles==0 || positions.Any(p=>!float.IsFinite(p.X)||!float.IsFinite(p.Y)||!float.IsFinite(p.Z)))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Géométrie World Machine invalide."));
            var min=new Vector3(positions.Min(p=>p.X),positions.Min(p=>p.Y),positions.Min(p=>p.Z));
            var max=new Vector3(positions.Max(p=>p.X),positions.Max(p=>p.Y),positions.Max(p=>p.Z));
            float span=max.X-min.X;
            int declaredSize=pixelMetadata?.Size ?? new[]{192,320,384,768,2040}.OrderBy(n=>Math.Abs(n-span)).First();
            if(Math.Abs(span-declaredSize)>.01f || Math.Abs(max.Z-min.Z-declaredSize)>.01f)
                throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Les dimensions horizontales du GLB ne concordent pas avec la taille déclarée ou une taille prise en charge. Aucun redimensionnement effectué."));
            span=declaredSize;
            int seaLevel=pixelMetadata?.SeaLevel??20; // Historical exports without ANNO headers use 20 m.
            if(max.Y>=140 || min.Y-seaLevel < -128 || max.Y-seaLevel>127.99609375f)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Hauteurs incompatibles : plafond source strictement inférieur à 140 m et plage Anno respectée après soustraction du niveau de mer déclaré. Aucun ajustement automatique."));
            var materials=json["materials"]!.AsArray();
            if(materials.Count!=1)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Un seul matériau PBR de terrain est requis."));
            var material=materials[0]!;var textures=new JsonObject();
            foreach(var name in new[]{"basecolor","orm","normal"})
            {
                var reference=name=="normal"?material["normalTexture"]:material["pbrMetallicRoughness"]?[name=="orm"?"metallicRoughnessTexture":"baseColorTexture"];
                if(reference is null)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Export incomplet : texture ")+name+" absente.");
                int image=json["textures"]![reference["index"]!.GetValue<int>()]!["source"]!.GetValue<int>();
                var view=json["bufferViews"]![json["images"]![image]!["bufferView"]!.GetValue<int>()]!;
                int offset=view["byteOffset"]?.GetValue<int>()??0,length=view["byteLength"]!.GetValue<int>();
                if((view["buffer"]?.GetValue<int>()??0)!=0 || offset<0 || length<=0 || offset>binary.Length-length)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Texture intégrée invalide : ")+name);
                var data=binary.AsSpan(offset,length).ToArray();WorldMachineImage.Read(data);
                File.WriteAllBytes(Path.Combine(stage,"textures",name+".png"),data);
                textures[name]=new JsonObject{["path"]="textures/"+name+".png",["image"]=image,["texCoord"]=reference["texCoord"]?.GetValue<int>()??0,["colorSpace"]=name=="basecolor"?"sRGB":"linear"};
            }
            var views=json["bufferViews"]!.AsArray();var images=json["images"]!.AsArray();
            var maps = new List<(string Name, string Label, byte[] Png)> { ("weights", "AnnoTerrainWeights", weights.WriteRgb()) };
            if (detail != null) maps.Add(("surface", "AnnoRegionalSurface", detail.WriteRgb()));
            int totalBytes = binary.Length;
            foreach (var map in maps) totalBytes = checked(((totalBytes + 3) & ~3) + map.Png.Length);
            var expanded = new byte[totalBytes];
            binary.CopyTo(expanded, 0);
            int cursor = binary.Length, imageIndex = images.Count;
            foreach (var map in maps)
            {
                cursor = (cursor + 3) & ~3;
                views.Add(new JsonObject { ["buffer"]=0, ["byteOffset"]=cursor, ["byteLength"]=map.Png.Length });
                images.Add(new JsonObject { ["bufferView"]=views.Count-1, ["mimeType"]="image/png", ["name"]=map.Label });
                File.WriteAllBytes(Path.Combine(stage, "textures", map.Name+".png"), map.Png);
                map.Png.CopyTo(expanded, cursor);
                cursor += map.Png.Length;
            }
            json["buffers"]![0]!["byteLength"]=expanded.Length;
            JsonArray Vector(Vector3 v)=>new(v.X,v.Y,v.Z);
            var metadata=new JsonObject{
                ["schemaVersion"]=2,["biome"]=biome,["units"]="meters",["upAxis"]="Y",["seaLevel"]=seaLevel,["heightCeiling"]=140,
                ["horizontalSpan"]=new JsonArray(span,span),["bounds"]=new JsonObject{["min"]=Vector(min),["max"]=Vector(max)},
                ["heightRange"]=new JsonArray(min.Y,max.Y),["terrainProfile"]=biome=="EN"?"savannaMountainsNoPlateaus":biome=="AR"?"mountainsPlainsNoPlateaus":"mountainsPlainsAccessiblePlateaus",
                ["weights"]=new JsonObject{["image"]=imageIndex,["path"]="textures/weights.png",["texCoord"]=0,["colorSpace"]="linear",
                    ["channels"]=new JsonObject{["R"]=biome=="AR"?"snow":biome=="EN"?"dryGrass":"grass",["G"]="rock",["B"]=biome=="AR"?"ice":"sand"},
                    ["normalizeAfterSampling"]=true,["orientation"]="matchesGLTF_UV0"},["preserveGeometry"]=true,["editorImportRequired"]=true};
            if (detail != null) metadata["regionalSurface"] = new JsonObject {
                ["image"]=imageIndex+1, ["path"]="textures/surface.png", ["texCoord"]=0, ["colorSpace"]="linear",
                ["orientation"]="matchesGLTF_UV0", ["version"]=1 };
            json["extras"]??=new JsonObject();json["extras"]!["annoTerrain"]=metadata.DeepClone();
            File.WriteAllBytes(Path.Combine(stage,"island.glb"),WriteGlb(json,expanded));
            metadata["format"]="anno-world-machine-package";metadata["mesh"]="island.glb";metadata["textures"]=textures;metadata["vertices"]=positions.Count;metadata["triangles"]=triangles;
            var reliefPath=Path.Combine(folder,Path.GetFileNameWithoutExtension(input)+"_relief.png");
            if(File.Exists(reliefPath)){var reliefBytes=File.ReadAllBytes(reliefPath);_=WorldMachineRelief.Read(reliefBytes);File.WriteAllBytes(Path.Combine(stage,"island_relief.png"),reliefBytes);metadata["reliefPath"]="island_relief.png";}
            var hashes=new JsonObject();foreach(var file in Directory.GetFiles(stage,"*",SearchOption.AllDirectories).Order())hashes[Path.GetRelativePath(stage,file).Replace('\\','/')]=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))).ToLowerInvariant();
            metadata["sha256"]=hashes;
            File.WriteAllText(Path.Combine(stage,"island.anno.json"),metadata.ToJsonString(new JsonSerializerOptions{WriteIndented=true}));
            // Reuse the established reader before publishing or touching an open editor project.
            validated=WorldMachinePackage.Read(stage);
            var template=Path.Combine(named?folder:root,"Template_Iles_Anno_1800.tmd");
            if(File.Exists(template))File.Copy(template,Path.Combine(stage,"template_snapshot.tmd"));
            Publish(stage,destination,Path.Combine(root,"Dernier_export.txt"));
            validated.MeshPath=Path.Combine(destination,"island.glb");
            return Path.Combine(destination,"island.anno.json");
        }
        catch(Exception e) when(e is KeyNotFoundException or NullReferenceException or ArgumentOutOfRangeException)
        {throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Export World Machine incomplet ou invalide. Effectuez Final Build avec le template Anno."),e);}
        finally{if(Directory.Exists(stage))Directory.Delete(stage,true);}
    }
    public static WorldMachineImage PrepareWeights(byte[] png,out string biome)
        => PrepareWeights(WorldMachineImage.Read(png),out biome);

    private static WorldMachineImage PrepareWeights(WorldMachineImage image,out string biome)
    {
        if(image.Width<2 || image.Height<2)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("weights_raw.png : dimensions insuffisantes."));
        var metadata=WorldMachinePixelMetadata.Read(image);
        int index=(int)Math.Round((image.Rgba[2]-30)/60.0);
        bool Marker(int offset)=>Math.Abs(image.Rgba[offset]-17)<=1 && Math.Abs(image.Rgba[offset+1]-42)<=1 && Math.Abs(image.Rgba[offset+2]-(30+60*index))<=1;
        int bottom=(image.Height-1)*image.Width*4;
        if(index<0||index>3||!Marker(0)||!Marker(bottom))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("weights_raw.png : les deux marqueurs de biome sont absents, invalides ou différents."));
        biome=new[]{"OW","NW","AR","EN"}[index];
        return OrientMap(image, metadata != null, validateWeights: true);
    }

    private static WorldMachineImage OrientMap(WorldMachineImage image, bool hasMetadata, bool validateWeights)
    {
        int bottom=(image.Height-1)*image.Width*4;
        if(hasMetadata) {
            image.Rgba.AsSpan(image.Width*4,9*4).CopyTo(image.Rgba.AsSpan(0,9*4));
            image.Rgba.AsSpan((image.Height-2)*image.Width*4,9*4).CopyTo(image.Rgba.AsSpan(bottom,9*4));
        } else {
            image.Rgba.AsSpan(4,4).CopyTo(image.Rgba.AsSpan(0,4));image.Rgba.AsSpan(bottom+4,4).CopyTo(image.Rgba.AsSpan(bottom,4));
        }
        var flipped=new byte[image.Rgba.Length];int stride=image.Width*4;
        for(int y=0;y<image.Height;y++)for(int x=0;x<image.Width;x++)
        {
            int at=y*stride+x*4;
            if(validateWeights && Math.Abs(image.Rgba[at]+image.Rgba[at+1]+image.Rgba[at+2]-255)>3)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.F($"weights_raw.png : somme RGB invalide au pixel ({x}, {y}), attendu 255 ±3."));
            image.Rgba.AsSpan(at,3).CopyTo(flipped.AsSpan((image.Height-1-y)*stride+x*4,3));flipped[(image.Height-1-y)*stride+x*4+3]=255;
        }
        return new(image.Width,image.Height,flipped);
    }
    private static (JsonObject Json,byte[] Binary) ReadGlb(byte[] bytes)
    {
        if(bytes.Length<28||BitConverter.ToUInt32(bytes,0)!=0x46546c67||BitConverter.ToInt32(bytes,4)!=2||BitConverter.ToInt32(bytes,8)!=bytes.Length)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Export incomplet : GLB 2 invalide."));
        int length=BitConverter.ToInt32(bytes,12);
        if(length<2||length>bytes.Length-28||BitConverter.ToUInt32(bytes,16)!=0x4e4f534a||BitConverter.ToUInt32(bytes,24+length)!=0x004e4942)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Export incomplet : blocs GLB invalides."));
        var json=JsonNode.Parse(bytes.AsSpan(20,length))!.AsObject();
        if(json["buffers"]!.AsArray().Count!=1||json["buffers"]![0]!["uri"] is not null)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Un buffer GLB intégré est requis."));
        int count=json["buffers"]![0]!["byteLength"]!.GetValue<int>();
        if(count<0||count>bytes.Length-28-length||BitConverter.ToInt32(bytes,20+length)!=bytes.Length-28-length)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Export incomplet : données GLB tronquées."));
        return(json,bytes.AsSpan(28+length,count).ToArray());
    }
    private static byte[] WriteGlb(JsonObject json,byte[] binary)
    {
        var text=System.Text.Encoding.UTF8.GetBytes(json.ToJsonString());int jl=(text.Length+3)&~3,bl=(binary.Length+3)&~3;
        using var stream=new MemoryStream();using var writer=new BinaryWriter(stream);
        writer.Write(0x46546c67);writer.Write(2);writer.Write(28+jl+bl);writer.Write(jl);writer.Write(0x4e4f534a);writer.Write(text);for(int i=text.Length;i<jl;i++)writer.Write((byte)32);
        writer.Write(bl);writer.Write(0x004e4942);writer.Write(binary);for(int i=binary.Length;i<bl;i++)writer.Write((byte)0);return stream.ToArray();
    }
    private static void Publish(string stage,string destination,string lastExport)
    {
        var backup=destination+".previous-"+Guid.NewGuid().ToString("N");var marker=lastExport+"."+Guid.NewGuid().ToString("N")+".tmp";
        bool moved=false,installed=false;
        try
        {
            File.WriteAllText(marker,Path.Combine(destination,"island.anno.json"));
            if(Directory.Exists(destination)){Directory.Move(destination,backup);moved=true;}
            Directory.Move(stage,destination);installed=true;
            File.Move(marker,lastExport,true);
        }
        catch
        {
            if(installed)Directory.Move(destination,stage);
            if(moved)Directory.Move(backup,destination);
            throw;
        }
        finally{if(File.Exists(marker))File.Delete(marker);}
        // A cleanup failure must not invalidate a successfully installed package.
        if(moved)try{Directory.Delete(backup,true);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
}

