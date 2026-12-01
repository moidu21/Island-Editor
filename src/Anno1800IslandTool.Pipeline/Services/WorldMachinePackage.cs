using Anno1800IslandTool.Core.Localization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using SharpGLTF.Schema2;
namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>Validated source package. Loading is read-only and never changes a project.</summary>
public sealed class WorldMachinePackage
{
    public WorldMachineRelief? Relief {get;private set;}
    public string MeshPath {get;internal set;} = "";
    public string Biome {get;private set;} = "";
    public int Size {get;private set;}
    public float SeaLevel {get;private set;}
    public Vector3 Minimum {get;private set;}
    public Vector3 Maximum {get;private set;}
    public List<Vector3> Positions {get;} = new();
    public List<Vector3> Normals {get;} = new();
    public List<Vector2> Uvs {get;} = new();
    public List<(int A,int B,int C)> Triangles {get;} = new();
    public Dictionary<string,byte[]> Files {get;} = new(StringComparer.OrdinalIgnoreCase);
    public string[] Channels {get;private set;} = [];
    public int VerifiedHashes {get;private set;}
    public JsonElement Manifest {get;private set;}
    public JsonElement Material {get;private set;}
    public static WorldMachinePackage Read(string input)
    {
        if(Directory.Exists(input)) input=Path.Combine(input,"island.anno.json");
        bool manifest=Path.GetExtension(input).Equals(".json",StringComparison.OrdinalIgnoreCase);
        // Selecting a mesh next to a manifest still honours the manifest as the authority.
        var sibling=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(input))!,"island.anno.json");
        if(!manifest && File.Exists(sibling)){input=sibling;manifest=true;}
        var result=new WorldMachinePackage();
        string root=Path.GetDirectoryName(Path.GetFullPath(input))!;
        JsonElement metadata=default;
        if(manifest)
        {
            using var doc=JsonDocument.Parse(File.ReadAllBytes(input));metadata=doc.RootElement.Clone();
            result.MeshPath=SafePath(root,metadata.GetProperty("mesh").GetString()!);
            if(metadata.TryGetProperty("sha256",out var hashes))foreach(var hash in hashes.EnumerateObject())
            {
                var bytes=File.ReadAllBytes(SafePath(root,hash.Name));
                if(!Convert.ToHexString(SHA256.HashData(bytes)).Equals(hash.Value.GetString(),StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(TextCatalog.T("SHA-256 mismatch: ")+hash.Name);
                result.VerifiedHashes++;
            }
        }
        else result.MeshPath=Path.GetFullPath(input);
        byte[] glb=File.ReadAllBytes(result.MeshPath);
        if(glb.Length<28 || BitConverter.ToUInt32(glb,0)!=0x46546c67 || BitConverter.ToInt32(glb,4)!=2 || BitConverter.ToInt32(glb,8)!=glb.Length)
            throw new InvalidDataException(TextCatalog.T("GLB 2 required"));
        int jsonLength=BitConverter.ToInt32(glb,12);
        if(jsonLength<2 || jsonLength>glb.Length-28 || BitConverter.ToUInt32(glb,16)!=0x4e4f534a)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("GLB JSON chunk"));
        using var json=JsonDocument.Parse(glb.AsMemory(20,jsonLength));var docRoot=json.RootElement;
        if(docRoot.GetProperty("buffers").EnumerateArray().Any(b=>b.TryGetProperty("uri",out _)))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("GLB buffers must be embedded"));
        int binaryStart=28+jsonLength;
        if(BitConverter.ToUInt32(glb,24+jsonLength)!=0x004e4942)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("GLB BIN chunk"));
        if(!manifest) metadata=docRoot.GetProperty("extras").GetProperty("annoTerrain").Clone();
        result.Manifest=metadata;
        if(metadata.GetProperty("schemaVersion").GetInt32()!=2 || metadata.GetProperty("units").GetString()!="meters" || metadata.GetProperty("upAxis").GetString()!="Y")
            throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("World Machine schemaVersion 2, meters, Y required"));
        result.Biome=metadata.GetProperty("biome").GetString()!;
        if(result.Biome is not ("OW" or "NW" or "AR" or "EN"))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Unknown biome"));
        result.SeaLevel=metadata.TryGetProperty("seaLevel",out var seaLevel)?seaLevel.GetSingle():20;
        var span=metadata.GetProperty("horizontalSpan");float size=span[0].GetSingle();
        if(!float.IsFinite(size) || size!=span[1].GetSingle() || size!=(int)size || !new[]{192,320,384,768,2040}.Contains((int)size))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Unsupported island dimensions"));
        result.Size=(int)size;
        var weights=metadata.GetProperty("weights");var channels=weights.GetProperty("channels");
        if(weights.GetProperty("texCoord").GetInt32()!=0 || weights.GetProperty("colorSpace").GetString()!="linear" || weights.GetProperty("orientation").GetString()!="matchesGLTF_UV0")throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Weights must use linear UV0"));
        result.Channels=new[]{"R","G","B"}.Select(c=>channels.GetProperty(c).GetString()!).ToArray();
        string[] expected=result.Biome switch{"AR"=>["snow","rock","ice"],"EN"=>["dryGrass","rock","sand"],_=>["grass","rock","sand"]};
        if(!result.Channels.SequenceEqual(expected))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Weights channels disagree with biome"));
        bool hasSurface = metadata.TryGetProperty("regionalSurface", out var surface);
        if (hasSurface && (surface.GetProperty("version").GetInt32()!=1 || surface.GetProperty("texCoord").GetInt32()!=0 ||
            surface.GetProperty("colorSpace").GetString()!="linear" || surface.GetProperty("orientation").GetString()!="matchesGLTF_UV0"))
            throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("La carte de surface régionale doit utiliser le format linéaire UV0 version 1."));
        var materials=docRoot.GetProperty("materials");
        if(materials.GetArrayLength()!=1)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("One terrain PBR material is required"));
        result.Material=materials[0].Clone();
        int ImageIndex(string channel)
        {
            if(channel=="surface")return surface.GetProperty("image").GetInt32();
            if(channel=="weights")return weights.GetProperty("image").GetInt32();
            var texture=channel switch {"basecolor"=>result.Material.GetProperty("pbrMetallicRoughness").GetProperty("baseColorTexture"),"orm"=>result.Material.GetProperty("pbrMetallicRoughness").GetProperty("metallicRoughnessTexture"),_=>result.Material.GetProperty("normalTexture")};
            if(texture.TryGetProperty("texCoord",out var coord)&&coord.GetInt32()!=0 || texture.TryGetProperty("extensions",out _))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Only untransformed UV0 textures are supported"));
            return docRoot.GetProperty("textures")[texture.GetProperty("index").GetInt32()].GetProperty("source").GetInt32();
        }
        foreach(var channel in hasSurface ? new[]{"basecolor","orm","normal","weights","surface"} : new[]{"basecolor","orm","normal","weights"})
        {
            int index=ImageIndex(channel);var image=docRoot.GetProperty("images")[index];
            var view=docRoot.GetProperty("bufferViews")[image.GetProperty("bufferView").GetInt32()];
            int offset=view.TryGetProperty("byteOffset",out var off)?off.GetInt32():0, length=view.GetProperty("byteLength").GetInt32();
            if(offset<0||length<=0||offset>(glb.Length-binaryStart)-length)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Embedded image bounds"));
            byte[] bytes=glb.AsSpan(binaryStart+offset,length).ToArray();
            if(manifest)
            {
                var entry=channel=="surface"?surface:channel=="weights"?weights:metadata.GetProperty("textures").GetProperty(channel);
                if(entry.GetProperty("image").GetInt32()!=index || entry.GetProperty("texCoord").GetInt32()!=0 || entry.GetProperty("colorSpace").GetString()!=(channel=="basecolor"?"sRGB":"linear"))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Texture declaration mismatch: ")+channel);
                bytes=File.ReadAllBytes(SafePath(root,entry.GetProperty("path").GetString()!));
                if(!bytes.AsSpan().SequenceEqual(glb.AsSpan(binaryStart+offset,length)))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("External/embedded texture mismatch: ")+channel);
            }
            result.Files["textures/"+channel+".png"]=bytes;
        }
        var model=ModelRoot.Load(result.MeshPath);var scene=model.DefaultScene??throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("GLB scene missing"));
        foreach(var node in Node.Flatten(scene))
        {
            if(node.Mesh is null)continue;
            if(node.Skin is not null || node.Mesh.Primitives.Any(p=>p.MorphTargetsCount>0)||node.GetExtension<MeshGpuInstancing>() is not null)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Static terrain required"));
            var transform=node.WorldMatrix;
            if(!Matrix4x4.Invert(transform,out var inverse))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Singular node transform"));
            var normalTransform=Matrix4x4.Transpose(inverse);bool mirrored=transform.GetDeterminant()<0;
            foreach(var primitive in node.Mesh.Primitives)
            {
                var pos=primitive.GetVertexAccessor("POSITION").AsVector3Array();
                var uv=primitive.GetVertexAccessor("TEXCOORD_0")?.AsVector2Array()??throw new InvalidDataException(TextCatalog.T("UV0 missing"));
                var normals=primitive.GetVertexAccessor("NORMAL")?.AsVector3Array()??throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Normals missing"));
                int start=result.Positions.Count;
                for(int i=0;i<pos.Count;i++)
                {
                    var p=Vector3.Transform(pos[i],transform);var n=Vector3.TransformNormal(normals[i],normalTransform);var t=uv[i];
                    if(!float.IsFinite(p.X+p.Y+p.Z+n.X+n.Y+n.Z+t.X+t.Y)||n.LengthSquared()<1e-12f)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Invalid vertex attributes"));
                    result.Positions.Add(p);result.Normals.Add(Vector3.Normalize(n));result.Uvs.Add(t);
                }
                foreach(var(a,b,c) in primitive.GetTriangleIndices())result.Triangles.Add(mirrored?(start+a,start+c,start+b):(start+a,start+b,start+c));
            }
        }
        if(result.Triangles.Count==0)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Terrain has no triangles"));
        result.Minimum=new(result.Positions.Min(p=>p.X),result.Positions.Min(p=>p.Y),result.Positions.Min(p=>p.Z));
        result.Maximum=new(result.Positions.Max(p=>p.X),result.Positions.Max(p=>p.Y),result.Positions.Max(p=>p.Z));
        var declared=metadata.GetProperty("bounds");
        for(int i=0;i<3;i++)if(Math.Abs(result.Minimum[i]-declared.GetProperty("min")[i].GetSingle())>.001f || Math.Abs(result.Maximum[i]-declared.GetProperty("max")[i].GetSingle())>.001f)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Transformed geometry disagrees with manifest bounds"));
        if(!float.IsFinite(result.SeaLevel) || result.Minimum.Y-result.SeaLevel< -128 || result.Maximum.Y-result.SeaLevel>127.99609375 || result.Maximum.Y>=metadata.GetProperty("heightCeiling").GetSingle())throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Heights exceed declared or Anno limits; no automatic rescaling"));
        if(Math.Abs(result.Maximum.X-result.Minimum.X-size)>.01 || Math.Abs(result.Maximum.Z-result.Minimum.Z-size)>.01)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Mesh span mismatch"));
        string reliefPath=metadata.TryGetProperty("reliefPath",out var reliefEntry)?SafePath(root,reliefEntry.GetString()!):Path.Combine(Path.GetDirectoryName(result.MeshPath)!,Path.GetFileNameWithoutExtension(result.MeshPath)+"_relief.png");
        if(File.Exists(reliefPath)){var bytes=File.ReadAllBytes(reliefPath);result.Relief=WorldMachineRelief.Read(bytes,result.SeaLevel);result.Relief.Validate(result);result.Files["island_relief.png"]=bytes;}
        else if(metadata.TryGetProperty("reliefPath",out _))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Relief déclaré mais absent du paquet : ")+reliefPath);
        result.Files["island.glb"]=glb;
        var saved=System.Text.Json.Nodes.JsonNode.Parse(metadata.GetRawText())!.AsObject();
        saved["mesh"]="island.glb";saved["format"]="anno-world-machine-package";
        var textures=new System.Text.Json.Nodes.JsonObject();
        foreach(var channel in new[]{"basecolor","orm","normal"})textures[channel]=new System.Text.Json.Nodes.JsonObject{
            ["path"]="textures/"+channel+".png",["image"]=ImageIndex(channel),["texCoord"]=0,["colorSpace"]=channel=="basecolor"?"sRGB":"linear"};
        saved["seaLevel"]=result.SeaLevel;
        if(result.Relief is not null)saved["reliefPath"]="island_relief.png";
        saved["textures"]=textures;
        saved["weights"]!["path"]="textures/weights.png";
        if (hasSurface) saved["regionalSurface"]!["path"]="textures/surface.png";
        var savedHashes=new System.Text.Json.Nodes.JsonObject();
        foreach(var file in result.Files)savedHashes[file.Key]=Convert.ToHexString(SHA256.HashData(file.Value)).ToLowerInvariant();
        saved["sha256"]=savedHashes;
        result.Files["island.anno.json"]=System.Text.Encoding.UTF8.GetBytes(saved.ToJsonString());
        return result;
    }
    private static string SafePath(string root,string relative)
    {
        if(Path.IsPathRooted(relative))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Package path must be relative"));
        var path=Path.GetFullPath(Path.Combine(root,relative));
        if(!path.StartsWith(Path.TrimEndingDirectorySeparator(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Package path escapes folder"));
        return path;
    }
}

