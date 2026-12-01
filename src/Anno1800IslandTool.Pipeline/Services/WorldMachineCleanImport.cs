using Anno1800IslandTool.Core.Localization;
using Anno1800IslandTool.Core.Common;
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
        => RefreshMaterialMetadata(project, validate: true);

    public static void RefreshMaterialMetadata(IslandProject project, bool validate)
    {
        // Material weights are applied after mesh construction. Refresh the per-cluster
        // palettes last, including the binary overrides for geometry-free near pages.
        CompleteMetadataPages(project, writeOverrides: false);
        new IslandProjectEditor().ResynchronizeMeshUsedMaterialBitsFromMaterialMap(project, validate);
        CompleteMetadataPages(project);
    }

    public static string ValidateName(string name)
    {
        if (!Regex.IsMatch(name, @"^[\p{L}\p{N}_][\p{L}\p{M}\p{N}_ -]{0,63}$") ||
            Regex.IsMatch(name, "^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])$", RegexOptions.IgnoreCase))
            throw new ArgumentException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Nom interne : 1–64 lettres, chiffres, espaces, tirets ou _, sans nom réservé Windows."));
        return name.ToLowerInvariant();
    }

    public static void Reset(IslandProject p, int size, string name)
    {
        ResetCanvasData(p, size, name, readGameplayBlocks: true);
        var regenerator = new ProjectTextRegenerator();
        regenerator.RegenerateGameDataText(p, rebuildAllTerrainAreas: true);
        regenerator.RegenerateRd3dText(p);
        regenerator.RegenerateRootText(p);
    }

    internal static void PrepareCanvasForMaterialSet(IslandProject project, WorldMachinePackage package, string name)
    {
        ResetCanvasData(project, package.Size, name, readGameplayBlocks: false);
        // AreaIDs is rebuilt using the template footprint before opening the full canvas.
        // The flat gameplay grid is then complete for the material conversion.
        var regenerator = new ProjectTextRegenerator();
        regenerator.RegenerateGameDataText(project, rebuildAllTerrainAreas: true);
        ProjectTextRegenerator.PrepareTerrainMaterials(project, validate: false);
        regenerator.RegenerateRootText(project);
        WorldMachineImport.PrepareCanvas(project, package);
    }

    private static void ResetCanvasData(IslandProject p, int size, string name, bool readGameplayBlocks)
    {
        name = ValidateName(name);
        // Dimensions are normalized before discarding all old values, even for equal-size imports.
        IslandCanvasResizer.Resize(p, size);

        var rd = XDocument.Parse(p.RawContent.Rd3dText!);
        var gd = string.IsNullOrWhiteSpace(p.RawContent.GameDataText) ? null : XDocument.Parse(p.RawContent.GameDataText);
        // Complete sparse template documents through the normal writer before resetting the grid.
        if (gd?.Root?.Element("GameSessionManager")?.Element("TerrainManager")?.Element("HeightMap")?.Element("HeightMap") is null)
        {
            new ProjectTextRegenerator().RegenerateGameDataText(p);
            gd = XDocument.Parse(p.RawContent.GameDataText!);
        }
        var session = gd.Root!.Element("GameSessionManager") ?? throw new InvalidDataException(TextCatalog.T("GameSessionManager missing"));
        var heightMap = session.Element("TerrainManager")?.Element("HeightMap");
        var resizedHeights = p.GameData.TerrainHeightMap;
        if (heightMap is not null)
        {
            // The replacement grid is flat. Avoid encoding and decoding all heights of the previous island.
            heightMap.SetElementValue("Width", resizedHeights.Width);
            heightMap.SetElementValue("Height", resizedHeights.Height);
            heightMap.SetElementValue("HeightMap", IntegerGridText.Repeat(
                TerrainHeightEncoding.FormatRawUInt16(TerrainHeightEncoding.WorldHeightToGameDataRaw(-8)), resizedHeights.Samples.Length));
        }
        var terrain = rd.Root!.Element("Terrain")!;
        terrain.SetElementValue("GridWidth",size*32);terrain.SetElementValue("GridHeight",size*32);
        terrain.SetElementValue("MaterialMapWidth",size*2);terrain.SetElementValue("MaterialMapHeight",size*2);
        terrain.SetElementValue("TintMapWidth",size*4);terrain.SetElementValue("TintMapHeight",size*4);
        terrain.SetElementValue("GritMapWidth",size*4);terrain.SetElementValue("GritMapHeight",size*4);
        terrain.SetElementValue("MaterialIDs2",IntegerGridText.Repeat("3", checked(size * size)));
        terrain.SetElementValue("MaterialAlphas2",IntegerGridText.Repeat("31", checked(size * size * 4)));
        foreach (var grid in rd.Descendants().Where(e => e.Element("map") is not null).ToArray())
        {
            int w = (int?)grid.Element("width") ?? 0, h = (int?)grid.Element("height") ?? 0;
            if (w <= 0 || h <= 0) throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Invalid terrain grid: ") + grid.Name);
            string value = grid.Name.LocalName switch {
                "TintsMap" => GlobalTintPaddingRepair.NeutralBlock,
                "BaseTextureData" when grid.Parent?.Name == "TintMapLevels" => GlobalTintPaddingRepair.NeutralBlock,
                "BaseTextureData" => "0 0 0 0",
                // Grit has two BC4 channels (BC5 = 16 bytes / eight Int16s).
                // Slush has one BC4 channel (8 bytes / four Int16s).
                "GritMap2" => "0 0 0 0 0 0 0 0",
                "SlushMap" => "0 0 0 0",
                "WaterInfos" => "-1 0",
                "WaterFlow" => "32639 255",
                "CoarseHeightMap" => "-8", _ => "0" };
            grid.Element("map")!.Value = IntegerGridText.Repeat(value, checked(w * h));
        }
        foreach (var bits in rd.Descendants("bits")) bits.Value = ZeroTokens(bits.Value);
        var prop = rd.Root!.Element("PropGrid");
        prop?.ReplaceWith(new XElement("PropGrid", new XElement("FileNames"), new XElement("Instances")));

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
        // Material installation will read all managers after writing the final grids.
        // Until then the cleared model needs only the height buffer we just sized.
        p.GameData = readGameplayBlocks || heightMap is null
            ? new GameDataReader().Read(p.RawContent.GameDataText)
            : new GameDataDefinition { TerrainHeightMap = resizedHeights };
        p.GameData.PlayableArea = new RectI(0, 0, size, size);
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
        p.SceneryBlocking = new(); p.RandomIsland = new();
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
            var page = new NormalMapPage {
                Key = key, OriginalRelativePath = prefix + $"normalmaps/{lod}/0x0.xml",
                DownsampledWidth = 66, DownsampledHeight = 66, DownsampledSamples = new int[66 * 66]
            };
            // A constant height survives Hermite refinement exactly. Native residuals
            // encode zero as the midpoint of the unsigned eight-bit range.
            Array.Fill(page.DownsampledSamples, TerrainHeightEncoding.WorldHeightToNormalPageRaw(-8f));
            foreach (int side in new[] { 528, 264, 132 })
            {
                var samples = new int[side * side];
                Array.Fill(samples, 128);
                page.DeltaLevels.Add(new QuantizedDeltaLevel {
                    Width = side, Height = side, ScaleFactor = 256, QuantBits = 8, QuantizedSamples = samples
                });
            }
            p.NormalMapPages[key] = page;
            p.TintMapPages[key] = new TintMapPage {Key=key,OriginalRelativePath=prefix+$"tintmaps/{lod}/0x0.dds",Width=512,Height=512};
        }
    }

    private static string ZeroTokens(string value)
    {
        int count = 0;
        bool inToken = false;
        foreach (char c in value)
        {
            if (char.IsWhiteSpace(c)) inToken = false;
            else if (!inToken) { count++; inToken = true; }
        }
        if (count == 0) return string.Empty;
        return string.Create(checked(2 * count - 1), 0, static (chars, _) =>
        {
            for (int i = 0; i < chars.Length; i++) chars[i] = (i & 1) == 0 ? '0' : ' ';
        });
    }

    public static void CompleteMetadataPages(IslandProject p) => CompleteMetadataPages(p, writeOverrides: true);

    private static void CompleteMetadataPages(IslandProject p, bool writeOverrides)
    {
        var writer=new MeshPageXmlWriter();
        var uniformPages = new Dictionary<(int Width, int Height, int Count, int Mask), byte[]>();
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
                if (!writeOverrides) continue;
                int mask = page.Clusters[0].UsedMaterialBits;
                bool uniform = page.Clusters.TrueForAll(c => c.UsedMaterialBits == mask &&
                    c.Vertices.Count == 0 && c.Indices.Count == 0 && c.GroundObjects.Count == 0);
                byte[] contents;
                if (uniform)
                {
                    var signature = (page.DeclaredWidth, page.DeclaredHeight, page.Clusters.Count, mask);
                    if (!uniformPages.TryGetValue(signature, out var template))
                        uniformPages[signature] = template = System.Text.Encoding.UTF8.GetBytes(writer.WriteFullPageFromModel(page));
                    contents = (byte[])template.Clone();
                }
                else contents = System.Text.Encoding.UTF8.GetBytes(writer.WriteFullPageFromModel(page));
                p.GeneratedBinaryFileReplacements[page.OriginalRelativePath] = contents;
            }
        }
    }
}


