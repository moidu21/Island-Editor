using System.Xml.Linq;
using System.Text.RegularExpressions;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Formats.Readers;
using Anno1800IslandTool.Pipeline.Editing;

namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>Discard template payloads; retain only the native document structure and format constants.</summary>
public static class WorldMachineCleanImport
{
    public static void RefreshMaterialMetadata(IslandProject project)
    {
        // Material weights are applied after mesh construction. Refresh the per-cluster
        // palettes last, including the binary overrides for geometry-free near pages.
        CompleteMetadataPages(project);
        new IslandProjectEditor().ResynchronizeMeshUsedMaterialBitsFromMaterialMap(project);
        CompleteMetadataPages(project);
    }

    public static string ValidateName(string name)
    {
        if (!Regex.IsMatch(name, @"^[\p{L}\p{N}_][\p{L}\p{M}\p{N}_ -]{0,63}$") ||
            Regex.IsMatch(name, "^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])$", RegexOptions.IgnoreCase))
            throw new ArgumentException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Nom interne : 1–64 lettres, chiffres, espaces, tirets ou _, sans nom réservé Windows."));
        return name;
    }

    public static void Reset(IslandProject p, int size, string name)
    {
        name = ValidateName(name);
        // Dimensions are normalized before discarding all old values, even for equal-size imports.
        IslandCanvasResizer.Resize(p, size);
        // Resize updates the model. Persist it before rebuilding/re-reading the raw document,
        // otherwise the template's old height-grid dimensions would be restored.
        new ProjectTextRegenerator().RegenerateGameDataText(p);
        var rd = XDocument.Parse(p.RawContent.Rd3dText!);
        var gd = XDocument.Parse(p.RawContent.GameDataText!);
        var terrain = rd.Root!.Element("Terrain")!;
        terrain.SetElementValue("GridWidth",size*32);terrain.SetElementValue("GridHeight",size*32);
        terrain.SetElementValue("MaterialMapWidth",size*2);terrain.SetElementValue("MaterialMapHeight",size*2);
        terrain.SetElementValue("TintMapWidth",size*4);terrain.SetElementValue("TintMapHeight",size*4);
        terrain.SetElementValue("GritMapWidth",size*4);terrain.SetElementValue("GritMapHeight",size*4);
        terrain.SetElementValue("MaterialIDs2",string.Join(" ",Enumerable.Repeat("3",size*size)));
        terrain.SetElementValue("MaterialAlphas2",string.Join(" ",Enumerable.Repeat("31",size*size*4)));
        foreach (var grid in rd.Descendants().Where(e => e.Element("map") is not null).ToArray())
        {
            int w = (int?)grid.Element("width") ?? 0, h = (int?)grid.Element("height") ?? 0;
            if (w <= 0 || h <= 0) throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Invalid terrain grid: ") + grid.Name);
            string value = grid.Name.LocalName switch {
                "TintsMap" => "-31728 31727 0 0",
                "BaseTextureData" when grid.Parent?.Name == "TintMapLevels" => "-31728 31727 0 0",
                "BaseTextureData" => "0 0 0 0",
                // Grit has two BC4 channels (BC5 = 16 bytes / eight Int16s).
                // Slush has one BC4 channel (8 bytes / four Int16s).
                "GritMap2" => "0 0 0 0 0 0 0 0",
                "SlushMap" => "0 0 0 0",
                "WaterInfos" => "-1 0",
                "WaterFlow" => "32639 255",
                "CoarseHeightMap" => "-8", _ => "0" };
            grid.Element("map")!.Value = string.Join(" ", Enumerable.Repeat(value, checked(w * h)));
        }
        foreach (var bits in rd.Descendants("bits")) bits.Value = ZeroTokens(bits.Value);
        var prop = rd.Root!.Element("PropGrid");
        prop?.ReplaceWith(new XElement("PropGrid", new XElement("FileNames"), new XElement("Instances")));
        var session = gd.Root!.Element("GameSessionManager") ?? throw new InvalidDataException("GameSessionManager missing");
        var keep = new HashSet<string> { "SessionSettings", "TerrainManager", "WorldManager", "RegrowManager", "AreaIDs" };
        foreach (var manager in session.Elements().ToArray())
            if (!keep.Contains(manager.Name.LocalName)) manager.RemoveNodes();
        var areas = session.Element("AreaManagerData");
        if (areas is null) { areas = new XElement("AreaManagerData"); session.Add(areas); }
        foreach (int id in new[] {8193,1})
            areas.Add(new XElement("None",id),new XElement("None",new XElement("ByteCount",0),
                new XElement("Data",new XElement("Content",new XElement("AreaObjectManager",
                    new XElement("GameObjectIDCounter",0),new XElement("NonGameObjectIDCounter",0),
                    new XElement("QueuedChangeGUID"),new XElement("QueuedDeletes"),
                    new XElement("GameObject",new XElement("objects")),new XElement("NaturePreset",new XElement("objects")),
                    new XElement("EditorObject",new XElement("objects")))))));
        foreach (var e in session.Descendants().Where(e => !e.HasElements && (e.Name == "bits" || e.Name == "val" || e.Name == "map")).ToArray())
            e.Value = ZeroTokens(e.Value);
        p.RawContent.Rd3dText = rd.Root.ToString();
        p.RawContent.GameDataText = gd.Root.ToString();
        p.Rd3d = new Rd3dReader().Read(p.RawContent.Rd3dText);
        p.GameData = new GameDataReader().Read(p.RawContent.GameDataText);
        var heights = p.GameData.TerrainHeightMap;
        Array.Fill(heights.Samples, TerrainHeightEncoding.WorldHeightToGameDataRaw(-8));
        heights.SampleEncoding = TerrainHeightSampleEncoding.GameDataRawUInt16;
        Array.Fill(p.Rd3d.MaterialMap.PackedMaterialIds, TerrainMaterialPackEncoding.EncodeMaterialIds(new[] {3,0,0,0,0,0}));
        Array.Fill(p.Rd3d.MaterialMap.PackedMaterialAlphas, TerrainMaterialPackEncoding.EncodeAlphaWeights(new[] {31,0,0,0,0,0}));
        p.Root.SlotObjects.Clear(); p.Root.RawUnknownFields.Clear();
        p.GameData.Areas.Clear(); p.GameData.AreaLinks.Clear(); p.GameData.SpawnAreaPoints.Clear();
        p.GeneratedBinaryFileReplacements.Clear(); p.SuppressedTerrainPagePaths.Clear();
        p.MeshPages.Clear(); p.NormalMapPages.Clear(); p.TintMapPages.Clear();
        p.HeightEditState = new(); p.MaterialEditState = new(); p.GroundObjectEditState = new();
        p.LocalRegeneration = null; p.WorldMachineImport = null; p.SurfaceDetails = null;
        p.RawContent.AnnoEditorLevelText=null; p.AnnoEditorLevelFilePath=null;
        p.GeneratedRiverBedDepths.Clear(); p.EmergedTintPages.Clear(); p.EmergedMaterialBounds = null;
        p.PreserveManualGlobalTintBaseTextureData = false; p.PendingNewLandOriginalSize = null;
        p.Metadata.IslandInternalName = name;
        string original = p.Metadata.OriginalIslandInternalName;
        string prefix = "_gamedata/" + original + "/";
        for (int lod = 0; lod < 10; lod++)
        {
            var key = new TerrainPageKey(lod, 0, 0);
            p.MeshPages[key] = new MeshPage { Key = key, OriginalRelativePath = prefix + $"meshes/{lod}/0x0.xml",
                DeclaredWidth = 32, DeclaredHeight = 32, DeclaredClusterCount = 1024,
                HasEditablePayload = lod >= 2 && lod <= 8, HasDecodedPayload = true, ContainsStructuredMeshPayload = true, VertexStride = 8 };
        }
        for (int lod = 0; lod < 6; lod++)
        {
            var key = new TerrainPageKey(lod, 0, 0);
            p.NormalMapPages[key] = NormalMapHeightEncoder.Encode(new NormalMapPage {
                Key = key, OriginalRelativePath = prefix + $"normalmaps/{lod}/0x0.xml",
                DownsampledWidth = 66, DownsampledHeight = 66,
                DeltaLevels = new[] {528,264,132}.Select(n => new QuantizedDeltaLevel {Width=n,Height=n,ScaleFactor=256,QuantBits=8}).ToList()
            }, (_,_) => -8f);
            p.TintMapPages[key] = new TintMapPage {Key=key,OriginalRelativePath=prefix+$"tintmaps/{lod}/0x0.dds",Width=512,Height=512};
        }
        var regenerator = new ProjectTextRegenerator();
        regenerator.RegenerateGameDataText(p, rebuildAllTerrainAreas:true);
        regenerator.RegenerateRd3dText(p);
        regenerator.RegenerateRootText(p);
    }

    private static string ZeroTokens(string value) => string.Join(" ", Enumerable.Repeat("0", value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length));

    public static void CompleteMetadataPages(IslandProject p)
    {
        var writer=new MeshPageXmlWriter();
        string original=p.Metadata.OriginalIslandInternalName;
        foreach(int lod in new[]{0,1,9})
        {
            int span=TerrainPageCoverage.ResolvePageWorldSize(TerrainPageCoverage.MeshFamily,lod);
            int count=(p.Rd3d.GridWidth+span-1)/span;
            for(int y=0;y<count;y++)for(int x=0;x<count;x++)
            {
                var key=new TerrainPageKey(lod,x,y);
                if(!p.MeshPages.TryGetValue(key,out var page))p.MeshPages[key]=page=new MeshPage {Key=key,
                    OriginalRelativePath=$"_gamedata/{original}/meshes/{lod}/{x}x{y}.xml",
                    DeclaredWidth=32,DeclaredHeight=32,DeclaredClusterCount=1024,HasDecodedPayload=true,ContainsStructuredMeshPayload=true,VertexStride=8};
                while(page.Clusters.Count<1024)page.Clusters.Add(new MeshCluster());
                page.ParsedClusterCount=page.Clusters.Count;
                p.GeneratedBinaryFileReplacements[page.OriginalRelativePath]=System.Text.Encoding.UTF8.GetBytes(writer.WriteFullPageFromModel(page));
            }
        }
    }
}


