using System.Numerics;
using System.Text.Json;
using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Formats.Readers;
using Anno1800IslandTool.Pipeline.Editing;
namespace Anno1800IslandTool.Pipeline.Services;

public static class WorldMachineImport
{
    public const string Root="_anno1800islandtool/world-machine/";
    public const string StatePath=Root+"import-state.json";
    public static string[] ChannelsForBiome(string biome)=>biome switch {
        "OW" or "NW"=>["grass","rock","sand"],"AR"=>["snow","rock","ice"],"EN"=>["dryGrass","rock","sand"],
        _=>throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Unknown target biome: ")+biome)};
    public static (MaterialSetDefinition Set,string Name,string Text,int[] Ids) ResolveMaterials(WorldMachinePackage package,IslandProject project,string? targetBiome=null)
    {
        string biome=targetBiome??package.Biome;var channels=ChannelsForBiome(biome);
        string name=biome switch{"OW"=>"terra_01.xml","NW"=>"south_america_01.xml","AR"=>"arctic_01.xml",_=>"colony02_01.xml"};
        var library=new EmbeddedMaterialSetLibrary();
        if(!library.TryRead(name,out var text))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Biome material set unavailable: ")+name);
        var set=new MaterialSetReader().Read(name,text);
        var profile=TerrainTopologyProfile.Create(set).Options;
        bool regional = package.Files.ContainsKey("textures/surface.png");
        int Resolve(string semantic)
        {
            string[] names=semantic switch{
                "snow"=>["p_snow_01.xml","a_snow_01.xml"],"ice"=>["p_ice_01.xml"],
                "dryGrass"=>["colony02_grass_07.xml"],
                "grass"=>biome=="OW"?["m_gras_02.xml","m_gras_01.xml"]:regional?["d_grass_07.xml"]:["b_grass_02.xml","b_grass_01.xml"],
                "rock"=>biome switch{"OW"=>["m_mountain_01.xml"],"NW" when regional=>["tropical_mountain_04.xml"],"NW"=>["b_mountain_01.xml"],"AR"=>["p_mountain_02.xml"],_=>["colony02_mountain_01.xml"]},
                _=>biome switch{"OW"=>["m_beach_01.xml"],"NW" when regional=>["s_beach_06.xml"],"NW"=>["b_beach_01.xml"],_=>["colony02_beach_06.xml"]}};
            var candidates=set.Materials.Where(m=>m.Type=="0"&&m.Id>=0&&m.Id<=31).ToArray();
            foreach(string preferred in names){var match=candidates.FirstOrDefault(m=>Path.GetFileName((m.FileName??"").Replace('\\','/')).Equals(preferred,StringComparison.OrdinalIgnoreCase));if(match is not null)return match.Id;}
            int? fallback=semantic switch{"grass" or "dryGrass" or "snow"=>profile.FlatMaterialId,"rock"=>profile.SteepSlopeMaterialId,"sand"=>profile.OpaqueBaseMaterialId,_=>null};
            if(fallback is int id&&candidates.Any(m=>m.Id==id))return id;
            throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("No material for ")+semantic+" in "+name);
        }
        var ids=channels.Select(Resolve).ToArray();
        if(ids.Distinct().Count()!=3)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Material mapping must contain three distinct layers"));
        if (regional)
        {
            string[] extra = biome switch {
                "OW" => ["d_grass_03.xml","a_hill_01.xml","m_mud_01.xml"],
                "NW" => ["d_grass_08.xml","tropical_mountain_02.xml","b_mud_04.xml"],
                "AR" => ["p_snowdune_02.xml","p_mountain_01.xml","p_snowdune_01.xml"],
                _ => ["colony02_grass_08.xml","colony02_rock_01.xml","colony02_mud_03.xml"] };
            var regionalIds = extra.Select(file => set.Materials.First(m => m.Type=="0" && m.Id is >=0 and <=31 &&
                string.Equals(Path.GetFileName(m.FileName?.Replace('\\','/')),file,StringComparison.OrdinalIgnoreCase)).Id);
            ids = ids.Concat(regionalIds).ToArray();
            if (ids.Distinct().Count()!=6) throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Palette de surface régionale incohérente."));
        }
        return(set,name,text,ids);
    }
    public static (TerrainMaterialMap Map,WorldMachineImportState State) Bake(WorldMachinePackage package,int[] ids,IReadOnlyList<int>? drawOrder=null,string? targetBiome=null)
    {
        string biome=targetBiome??package.Biome;_=ChannelsForBiome(biome);
        var detail = package.Files.TryGetValue("textures/surface.png",out var detailPng) ? WorldMachineImage.Read(detailPng) : null;
        if (ids.Length != (detail is null ? 3 : 6)) throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Nombre de matériaux incorrect pour les masques World Machine."));
        var order=drawOrder?.ToArray();
        var ordered=Enumerable.Range(0,ids.Length).OrderBy(i=>order is null?i:Array.IndexOf(order,ids[i])).ToArray();
        var sampler=new WorldMachineSampler(package);var weights=WorldMachineImage.Read(package.Files["textures/weights.png"]);
        if (detail != null && (detail.Width!=weights.Width || detail.Height!=weights.Height))
            throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Les cartes de surface et de poids ont des dimensions différentes."));
        var color=WorldMachineImage.Read(package.Files["textures/basecolor.png"]);
        // Validate data maps even though Anno cannot directly use this island-wide PBR shader.
        _=WorldMachineImage.Read(package.Files["textures/normal.png"]);_=WorldMachineImage.Read(package.Files["textures/orm.png"]);
        var factor=Vector4.One;var pbr=package.Material.GetProperty("pbrMetallicRoughness");
        if(pbr.TryGetProperty("baseColorFactor",out var f))factor=new(f[0].GetSingle(),f[1].GetSingle(),f[2].GetSingle(),f[3].GetSingle());
        int side=package.Size*2;
        var map=new TerrainMaterialMap{Width=side,Height=side,MaterialIdBlockSize=2,PackedMaterialIds=new uint[(side/2)*(side/2)],PackedMaterialAlphas=new uint[side*side]};
        Array.Fill(map.PackedMaterialIds,TerrainMaterialPackEncoding.EncodeMaterialIds(ids.Length == 6 ? ids : [ids[0],ids[1],ids[2],0,0,0]));
        int tintSide=Math.Min(2048,package.Size*4);var colors=new byte[tintSide*tintSide*4];
        bool SampleUv(float x, float z, out Vector2 uv)
        {
            if (package.Relief is null) return sampler.Sample(x, z, out uv, out _, out _);
            uv = new Vector2(Math.Clamp(x / package.Size, 0, 1), 1 - Math.Clamp(z / package.Size, 0, 1));
            return true;
        }
        Parallel.For(0,side,y=>{
            Span<float> values = stackalloc float[6];
            for(int x=0;x<side;x++)
            {
                if(!SampleUv((x+.5f)/side*package.Size,(y+.5f)/side*package.Size,out var uv))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Source terrain does not cover its declared square"));
                var sample=weights.Sample(uv);float sum=sample.X+sample.Y+sample.Z;
                if(sum<1e-6f)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Empty material weights"));
                values[0] = sample.X / sum; values[1] = sample.Y / sum; values[2] = sample.Z / sum;
                if (detail != null)
                {
                    var fractions = detail.Sample(uv);
                    values[5] = values[0] * fractions.Z; // soil or sheltered snow
                    values[0] -= values[5];
                    values[3] = values[0] * fractions.X; // secondary grass or snow dune
                    values[0] -= values[3];
                    values[4] = values[1] * fractions.Y; // secondary rock
                    values[1] -= values[4];
                }
                uint packed = 31u << (ordered[0] * 5);
                float accumulated = values[ordered[0]];
                for (int layer = 1; layer < ordered.Length; layer++)
                {
                    int slot = ordered[layer];
                    accumulated += values[slot];
                    int alpha = accumulated > 1e-6f ? (int)MathF.Round(values[slot] / accumulated * 31) : 0;
                    packed = TerrainMaterialPackEncoding.SetSlotValue(packed, slot, alpha);
                }
                map.PackedMaterialAlphas[y * side + x] = packed;
            }
        });
        Parallel.For(0,tintSide,y=>{for(int x=0;x<tintSide;x++){
            SampleUv((x+.5f)/tintSide*package.Size,(y+.5f)/tintSide*package.Size,out var uv);
            var pixel=color.Sample(uv,true)*factor;int i=(y*tintSide+x)*4;
            colors[i]=(byte)Math.Clamp((int)MathF.Round(WorldMachineImage.Srgb(pixel.X)*255),0,255);
            colors[i+1]=(byte)Math.Clamp((int)MathF.Round(WorldMachineImage.Srgb(pixel.Y)*255),0,255);
            colors[i+2]=(byte)Math.Clamp((int)MathF.Round(WorldMachineImage.Srgb(pixel.Z)*255),0,255);colors[i+3]=255;
        }});
        return(map,new(){Relief=package.Relief?.State,SeaLevel=package.SeaLevel,Size=package.Size,Biome=biome,SourceBiome=package.Biome,Width=tintSide,Height=tintSide,BaseColorRgba=colors});
    }
    public static void PrepareCanvas(IslandProject project,WorldMachinePackage package)
    {
        if(project.Root.MapSize!=package.Size)IslandCanvasResizer.Resize(project,package.Size);
        OriginalBeachCleaner.Remove(project);
        if(!string.IsNullOrWhiteSpace(project.RawContent.GameDataText))
        {
            var doc=System.Xml.Linq.XDocument.Parse(project.RawContent.GameDataText);
            var coasts=doc.Descendants().Where(e=>e.Element("CoastLine") is not null&&e.Element("ID") is not null).ToArray();
            var ids=coasts.Select(e=>e.Element("ID")!.Value).ToHashSet();
            foreach(var coast in coasts)coast.Remove();
            project.Root.SlotObjects.RemoveAll(s=>ids.Contains(s.ObjectId.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            project.RawContent.GameDataText=doc.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
        }
        var grid=project.Root.ActiveMapGrid;
        project.Root.ActiveMapRect=project.Metadata.ActiveMapRect=new RectI(0,0,grid.X-1,grid.Y-1);
        project.Root.ActiveMapGridBits=ActiveMapGridMaskCodec.Encode(grid,Enumerable.Repeat(true,grid.X*grid.Y).ToArray());
        project.PendingNewLandOriginalSize=null;project.SuppressedTerrainPagePaths.Clear();
        PrepareGeometryPages(project, package.Size);
        // Objects on the previous surface have no valid placement after replacement.
        foreach(var page in project.MeshPages.Values)foreach(var cluster in page.Clusters)cluster.GroundObjects.Clear();
    }

    public static void PrepareGeometryPages(IslandProject project, int size)
    {
        foreach(var group in project.MeshPages.Values.Where(p=>MeshPageClassifier.IsGeometryCandidateLod(p.Key)).GroupBy(p=>p.Key.Lod).ToArray())
        {
            var template=group.First();
            int pageSize=TerrainPageCoverage.ResolvePageWorldSize(TerrainPageCoverage.MeshFamily,group.Key);
            int count=(size*32+pageSize-1)/pageSize;
            string path=template.OriginalRelativePath.Replace('\\','/');
            string directory=path[..(path.LastIndexOf('/')+1)];
            for(int y=0;y<count;y++)for(int x=0;x<count;x++)
            {
                var key=new TerrainPageKey(group.Key,x,y);
                if (!project.MeshPages.TryGetValue(key, out var page))
                    project.MeshPages[key]=page=new MeshPage{Key=key,OriginalRelativePath=directory+$"{x}x{y}.xml"};
                // Existing empty template pages are valid destinations too. Otherwise
                // the importer skips them and routes their triangles into adjacent pages.
                page.DeclaredWidth=page.DeclaredWidth>0?page.DeclaredWidth:32;
                page.DeclaredHeight=page.DeclaredHeight>0?page.DeclaredHeight:32;
                page.DeclaredClusterCount=page.DeclaredWidth*page.DeclaredHeight;
                page.HasEditablePayload=true;
                page.HasDecodedPayload=true;
                page.ContainsStructuredMeshPayload=true;
                page.VertexStride=8;
            }
        }
    }
    public static void SaveSource(IslandProject project,WorldMachinePackage package,WorldMachineImportState state)
    {
        project.WorldMachineImport=state;
        foreach(var old in project.GeneratedBinaryFileReplacements.Keys.Where(k=>k.StartsWith(Root)).ToArray())project.GeneratedBinaryFileReplacements.Remove(old);
        foreach(var file in package.Files)project.GeneratedBinaryFileReplacements[Root+file.Key]=file.Value;
        project.GeneratedBinaryFileReplacements[StatePath]=JsonSerializer.SerializeToUtf8Bytes(state);
        project.GeneratedBinaryFileReplacements[Root+"comparison.txt"]=System.Text.Encoding.UTF8.GetBytes(state.Report);
    }
    public static (float R,float G,float B) SampleTint(WorldMachineImage image,double u,double v)
    {
        // The same atlas and sampling are used for every page/LOD and for preview.
        var p=image.Sample(new Vector2((float)u,(float)v),true);
        return(WorldMachineImage.Srgb(p.X)*255,WorldMachineImage.Srgb(p.Y)*255,WorldMachineImage.Srgb(p.Z)*255);
    }
}

