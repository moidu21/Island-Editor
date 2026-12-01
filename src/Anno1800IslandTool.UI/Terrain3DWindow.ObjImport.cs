using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Pipeline.Services;

namespace Anno1800IslandTool.UI;

public partial class Terrain3DWindow
{
    private string ApplyObjTerrainFromGpu(GpuObjTerrainImportDefinition definition)
    {
        Anno1800IslandTool.Core.Diagnostics.CrashSession.Current?.Record("Terrain import started; World Machine="+definition.ImportWorldMachineMaterials);
        if(!definition.ImportWorldMachineMaterials)return ApplyObjTerrainFromGpuCore(definition);
        // Build separately: a failed validation/import never publishes a half-reset project.
        var staged=new Anno1800IslandTool.Pipeline.Import.IslandImporter().Import(
            _project.Metadata.SourceArchivePath,new Anno1800IslandTool.Pipeline.Import.ImportOptions {ReadPagePayloads=false});
        var worker=new Terrain3DWindow(staged,true);
        try
        {
            var result=worker.ApplyObjTerrainFromGpuCore(definition);
            var validation=new Anno1800IslandTool.Pipeline.Validation.IslandValidator().Validate(staged);
            if(validation.HasErrors)throw new InvalidOperationException(validation.ToDisplayText());
            staged.ValidationReport = validation;
            foreach(var property in typeof(Anno1800IslandTool.Core.Models.IslandProject).GetProperties().Where(p=>p.CanRead&&p.CanWrite))
                property.SetValue(_project,property.GetValue(staged));
            _project.SuppressedTerrainPagePaths.Clear();_project.SuppressedTerrainPagePaths.UnionWith(staged.SuppressedTerrainPagePaths);
            _project.SceneryBlocking = staged.SceneryBlocking;
            _project.RandomIsland = staged.RandomIsland;
            _project.GeneratedBinaryFileReplacements.Clear();foreach(var pair in staged.GeneratedBinaryFileReplacements)_project.GeneratedBinaryFileReplacements.Add(pair.Key,pair.Value);
            _project.EmergedTintPages.Clear();_project.EmergedTintPages.UnionWith(staged.EmergedTintPages);
            _project.ModifiedSections.Clear();_project.ModifiedSections.UnionWith(staged.ModifiedSections);
            _editedCoarseSamples=_project.GameData.TerrainHeightMap.Samples.ToArray();
            InitializeActiveMapMask();_activeMapMaskDirty=false;
            return result;
        }
        finally {worker.Close();}
    }

    internal string ApplyObjTerrainFromGpuCore(GpuObjTerrainImportDefinition definition)
    {
        WorldMachinePackage? wm=null;
        bool[]? importedFootprint=null;
        (Anno1800IslandTool.Core.Terrain.TerrainMaterialMap Map,Anno1800IslandTool.Core.Models.WorldMachineImportState State) baked=default;
        if(definition.ImportWorldMachineMaterials)
        {
            // Complete validation and image decoding before touching the project.
            wm=definition.PreparedPackage ?? WorldMachinePreparation.Open(definition.Path);
            var footprintGrid=_project.Root.MapSize==wm.Size && _project.Root.ActiveMapGrid.X>0 && _project.Root.ActiveMapGrid.Y>0
                ? _project.Root.ActiveMapGrid : new Int2(Math.Max(1,wm.Size/8),Math.Max(1,wm.Size/8));
            importedFootprint=WorldMachineFootprint.Build(wm,footprintGrid);
            var mapping=WorldMachineImport.ResolveMaterials(wm,_project,definition.WorldMachineBiome);
            baked=WorldMachineImport.Bake(wm,mapping.Ids,mapping.Set.Materials.Select(m=>m.Id).ToArray(),definition.WorldMachineBiome);
            var internalName=WorldMachineCleanImport.ValidateName(definition.WorldMachineInternalName ?? _project.Metadata.IslandInternalName);
            bool regionalSurface = wm.Files.ContainsKey("textures/surface.png");
            bool nativeBlending = regionalSurface || definition.GenerateWorldMachineGround;
            if(!nativeBlending)
                foreach(var layer in mapping.Set.Materials.Where(m=>mapping.Ids.Contains(m.Id)))layer.AlphaSharpness=0;
            var smoothSet=new Anno1800IslandTool.Formats.Writers.MaterialSetWriter().WritePreserving(mapping.Set,mapping.Text);
            _editor.PrepareWorldMachineCanvas(_project, wm, internalName, mapping.Name, smoothSet);
            InitializeActiveMapMask();
            _editedCoarseSamples=_project.GameData.TerrainHeightMap.Samples.ToArray();
            baked.State.MaterialIds=mapping.Ids;baked.State.SetName=mapping.Name;baked.State.SetText=smoothSet;baked.State.SetReference=_project.Rd3d.MaterialSetFileName;
            baked.State.CleanImport=true;
            baked.State.NativeMaterialBlending=nativeBlending;
            baked.State.RegionalReliefTint = nativeBlending;
            baked.State.ProceduralGroundSeed=definition.GenerateWorldMachineGround?definition.WorldMachineGroundSeed:null;
            _project.SurfaceDetails=null;
            definition=definition with {Path=wm.MeshPath,SourceSeaLevel=wm.SeaLevel,FitToActiveFootprint=false};
            var channelNames = WorldMachineImport.ChannelsForBiome(baked.State.Biome);
            baked.State.Report=$"World Machine {wm.Biome} → Anno {baked.State.Biome} — {wm.Size} × {wm.Size} m.\n"+
                Anno1800IslandTool.Core.Localization.TextCatalog.F($"Source Y : {wm.Minimum.Y:F4} à {wm.Maximum.Y:F4} m ; mer : {wm.SeaLevel:F4} m.\n")+
                Anno1800IslandTool.Core.Localization.TextCatalog.F($"Anno Y : {wm.Minimum.Y-wm.SeaLevel:F4} à {wm.Maximum.Y-wm.SeaLevel:F4} m, sans mise à l’échelle verticale.\n")+
                Anno1800IslandTool.Core.Localization.TextCatalog.F($"Empreintes SHA-256 vérifiées : {wm.VerifiedHashes}.\n")+
                string.Join("\n",mapping.Ids.Select((id,i)=>
                    $"{(i<3 ? channelNames[i] : "surface."+"RGB"[i-3])} → ID {id} : {mapping.Set.Materials.First(m=>m.Id==id).FileName}"))+"\n"+
                (definition.GenerateWorldMachineGround
                    ? Anno1800IslandTool.Core.Localization.TextCatalog.F($"Sol automatique du biome : graine {definition.WorldMachineGroundSeed}, mélanges natifs conservés.\n")
                    : regionalSurface ? Anno1800IslandTool.Core.Localization.TextCatalog.T("Surface World Machine régionale : six couches et accentuation native des matériaux.\n")
                    : Anno1800IslandTool.Core.Localization.TextCatalog.T("Transitions : poids normalisés convertis en couches ordonnées Anno ; jeu de matériaux privé sans accentuation des alphas, fourni dans data.\n"))+
                Anno1800IslandTool.Core.Localization.TextCatalog.T(wm.Relief is not null ? "Export : relief 16 bits filtré selon le LOD, découpé aux frontières des pages.\n" : "Export : surface source découpée aux frontières des pages, sans rééchantillonnage. Quantification X/Z ≤ 1/64 m ; Y ≤ 1/512 m. Des jupes de raccord restent nécessaires.\n")+
                Anno1800IslandTool.Core.Localization.TextCatalog.T("UV0 utilisés pour projeter les images, sans retournement. Couleur sRGB et facteur glTF appliqué une fois, convertis en tintmaps. Les tintmaps modulent les matériaux Anno : la couleur finale n’est pas un rendu PBR identique.\n")+
                Anno1800IslandTool.Core.Localization.TextCatalog.T(wm.Relief is not null ? "Normales géométriques calculées depuis le relief ; pages natives de hauteur synchronisées avec les retouches.\n" : "Normales géométriques glTF conservées entre les LOD. La normalmap glTF reste jointe au projet ; les détails fins du rendu utilisent les matériaux Anno. UV de pages Anno reconstruits, UV source conservés dans le GLB joint.\n")+
                Anno1800IslandTool.Core.Localization.TextCatalog.T("ORM conservée dans le paquet source ; metallic/roughness/occlusion ne sont pas transposés dans le shader terrain. Le jeu utilise les propriétés des matériaux du biome.\n")+
                Anno1800IslandTool.Core.Localization.TextCatalog.T("Aperçu éditeur : géométrie et matériaux Anno ; vérifier le rendu final en jeu. Définissez les zones côtières et contrôlez les surfaces constructibles avant export.");
        }
        else
        {
            _project.WorldMachineImport=null;
            foreach(var key in _project.GeneratedBinaryFileReplacements.Keys.Where(k=>k.StartsWith(WorldMachineImport.Root)).ToArray())_project.GeneratedBinaryFileReplacements.Remove(key);
        }
        LodComboBox.SelectedItem = LodComboBox.Items.OfType<System.Windows.Controls.ComboBoxItem>()
            .FirstOrDefault(item => item.Tag is int lod && lod == definition.Lod);

        if(wm?.Relief is not null)_project.WorldMachineImport=baked.State;
        var importedKeys = _project.MeshPages.Values.Where(p => Anno1800IslandTool.Core.Terrain.MeshPageClassifier.IsGeometryCandidateLod(p.Key) && p.HasEditablePayload).Select(p => p.Key).ToArray();
        var result = ObjTerrainImporter.Import(_project, definition.Path,
            new ObjTerrainImportOptions(definition.Lod, definition.FitToActiveFootprint,
                definition.GridStepRaw, definition.SmoothingPasses, definition.SourceSeaLevel, definition.PreserveSourceMesh, wm));

        // All rendered LODs must describe the same surface, including distant views.
        foreach (var lod in importedKeys.Select(key => key.Lod).Distinct().Where(l => l != definition.Lod))
            ObjTerrainImporter.Import(_project, definition.Path,
                new ObjTerrainImportOptions(lod, definition.FitToActiveFootprint,
                    definition.GridStepRaw, definition.SmoothingPasses, definition.SourceSeaLevel, definition.PreserveSourceMesh, wm));
        foreach (var page in importedKeys.Select(key => _project.MeshPages[key]))
            _project.HeightEditState.MeshVerticesTouched[page.Key] = page.Clusters.Sum(c => c.Vertices.Count);
        // The relief sampler shades every vertex. Its final snapshot is taken below.
        if (wm?.Relief is null)
            CommitDirectTerrainMeshWrites(Anno1800IslandTool.Core.Localization.TextCatalog.T("Import : surface source conservée sur tous les LOD."), includeEmptyPages: true);

        var working = BuildWorkingMap();
        // A full replacement must not recover the old island where the source has no surface.
        Array.Fill(working.Samples, (float)Anno1800IslandTool.Core.Terrain.TerrainHeightEncoding.WorldHeightToGameDataRaw(Math.Min(-8f, result.MinimumWorldHeight)));
        var full = new RectI(0, 0, Math.Max(0, working.Width - 1), Math.Max(0, working.Height - 1));
        var meshBacked = _localRegenerator.BuildMeshBackedCoarseHeightMap(_project, working, definition.Lod, full);
        _editedCoarseSamples = meshBacked.Samples.ToArray();
        // Publish new heights before material regeneration classifies emerged land.
        // A World Machine import is staged and validated in full before publication.
        if (wm is not null)
            _editor.StageWorldMachineHeights(_project, meshBacked);
        else
            _editor.ReplaceCoarseHeightMap(_project, meshBacked);
        // Old land paint must not survive underneath the imported ocean.
        var material = _project.Rd3d.MaterialMap.Clone();
        var coast = BuildAutomaticHeightMaterialOptions();
        var reset = ImportedTerrainMaterials.ResetSubmerged(material, meshBacked, coast.DeepWaterMaterialId, coast.BeachMaterialId);
        if (reset > 0)
        {
            var state = new Anno1800IslandTool.Core.Terrain.TerrainMaterialEditState();
            state.AddGeneratedOperation(new Anno1800IslandTool.Core.Terrain.TerrainMaterialPaintResult
            { CellsChanged=reset, CellsVisited=material.Width*material.Height,
              AffectedBounds=new RectI(0,0,material.Width-1,material.Height-1) }, Anno1800IslandTool.Core.Localization.TextCatalog.T("Nettoyage des anciens matériaux sous-marins après import"));
            if (wm is not null)
                _editor.StageWorldMachineMaterials(_project, material, state);
            else
                _editor.ReplaceTerrainMaterialMap(_project, material, state);
        }
        MergeDirtyRegionFromWorldBounds(result.MinX, result.MinZ, result.MaxX, result.MaxZ);
        // The imported surface now fills the canvas. An old maximum-expansion
        // toggle must not fill tiny quantization gaps with the pre-import heightmap
        // on the next validation (nor skip synchronization of gameplay heights).
        IslandExpansionModeCheckBox.IsChecked = false;
        _activeMapMaskDirty = false;
        var validation = ValidateEntireTerrainCore(definition.Lod, useCoarseHeightMap: false, forceGeometryRegeneration: true, preserveDirectMeshWrites: true, preserveSourceBoundary: wm is not null, importedHeightLod: wm is null ? null : definition.Lod);

        if(wm is not null)
        {
            var state=new Anno1800IslandTool.Core.Terrain.TerrainMaterialEditState();
            state.NativeMaterialBlending=baked.State.NativeMaterialBlending;
            state.AddGeneratedOperation(new Anno1800IslandTool.Core.Terrain.TerrainMaterialPaintResult {CellsChanged=baked.Map.Width*baked.Map.Height,CellsVisited=baked.Map.Width*baked.Map.Height,AffectedBounds=new RectI(0,0,baked.Map.Width-1,baked.Map.Height-1)},"World Machine weights");
            if(definition.GenerateWorldMachineGround)
            {
                var generated=WorldMachineNaturalGround.Generate(_project,baked.Map,definition.WorldMachineGroundSeed,importedFootprint);
                state.AddGeneratedOperation(generated,Anno1800IslandTool.Core.Localization.TextCatalog.T("Sol automatique à l’import World Machine"));
                baked.State.Report += Anno1800IslandTool.Core.Localization.TextCatalog.F($"\nSol généré automatiquement : {generated.CellsChanged:N0} cellules modifiées.");
            }
            else if (baked.State.Biome == "OW" && wm.Files.ContainsKey("textures/surface.png"))
            {
                var profile = TerrainTopologyProfile.Create(_project.MaterialSet).Options;
                profile.WorldWidth = profile.WorldHeight = wm.Size;
                TerrainTopologyMaterialPainter.PaintTemperateSummits(baked.Map, _project.GameData.TerrainHeightMap,
                    profile, new RectI(0,0,baked.Map.Width,baked.Map.Height));
            }
            if (wm.Relief is not null)
                _editor.StageWorldMachineMaterials(_project, baked.Map, state);
            else
                _editor.ReplaceTerrainMaterialMap(_project, baked.Map, state, validate: false);
            // Keep one source normal field across all partitioned LODs. A generic
            // commit otherwise recomputes each LOD and discards these attributes.
            WorldMachineTerrainShading.Apply(_project, wm);
            CommitDirectTerrainMeshWrites("World Machine shading", includeEmptyPages:true, rebuildNormals:false, validate:false);
            WorldMachineFootprint.Apply(_project,importedFootprint!);
            InitializeActiveMapMask();
            ApplyActiveMapMaskToProject(regenerateText:true, validate:false);
            baked.State.Report += Anno1800IslandTool.Core.Localization.TextCatalog.T("\nEmprise adaptée automatiquement aux terres émergées, avec une cellule de marge côtière. Hauteurs et maillage inchangés.");
            if(wm.Relief is not null)baked.State.Report += Anno1800IslandTool.Core.Localization.TextCatalog.F($"\nRelief 16 bits {wm.Relief.State.Width} × {wm.Relief.State.Height} : source détaillée utilisée, altitude q × 460,8 / 65535 − {wm.SeaLevel} m. Géométrie reconstruite et filtrée par LOD ; retouches conservées par rapport à la surface de référence.");
            WorldMachineImport.SaveSource(_project,wm,baked.State);
            WorldMachineAssetExport.ApplyInternalName(_project);
            WorldMachineCleanImport.RefreshMaterialMetadata(_project, validate: false);
            foreach(var pair in TerrainTintMapExportSynchronizer.BuildAllTintMapReplacements(_project,out _))
            {
                _project.GeneratedBinaryFileReplacements[pair.Key]=pair.Value;
                var match=System.Text.RegularExpressions.Regex.Match(pair.Key,@"tintmaps/(\d+)/(\d+)x(\d+)\.dds$");
                if(match.Success){var key=new Anno1800IslandTool.Core.Terrain.TerrainPageKey(int.Parse(match.Groups[1].Value),int.Parse(match.Groups[2].Value),int.Parse(match.Groups[3].Value));
                    _project.TintMapPages[key]=new Anno1800IslandTool.Core.Terrain.TintMapPage{Key=key,OriginalRelativePath=pair.Key,RawDdsBytes=pair.Value,Width=BitConverter.ToInt32(pair.Value,16),Height=BitConverter.ToInt32(pair.Value,12)};}
            }
            return baked.State.Report;
        }
        return (result.ConvertedWorldMachineAxes ? UiLocalizationManager.T("World Machine : axe vertical Z converti vers Y. ") : string.Empty) + Anno1800IslandTool.Core.Localization.TextCatalog.F($"Maillage chargé : {result.SourceVertices:N0} sommets et {result.SourceTriangles:N0} triangles source ; ") +
               Anno1800IslandTool.Core.Localization.TextCatalog.F($"{result.ImportedVertices:N0} sommets et {result.ImportedTriangles:N0} triangles répartis dans {result.PagesChanged} page(s) du LOD {definition.Lod}. ") +
               Anno1800IslandTool.Core.Localization.TextCatalog.F($"Éléments terrain utilisés : {result.UsedObjectNames} ({result.UsableSourceTriangles:N0} triangles). ") +
               (string.IsNullOrWhiteSpace(result.IgnoredObjectNames) ? string.Empty : Anno1800IslandTool.Core.Localization.TextCatalog.F($"Éléments décoratifs ignorés : {result.IgnoredObjectNames}. ")) +
               Anno1800IslandTool.Core.Localization.TextCatalog.F($"Hauteurs proportionnelles (sans écrêtage) : {result.MinimumWorldHeight:0.##} à {result.MaximumWorldHeight:0.##}. ") +
               Anno1800IslandTool.Core.Localization.TextCatalog.F($"{result.IgnoredVerticalTriangles:N0} triangle(s) vertical(aux) ignoré(s). Raw0 à Raw7, UV, normales et tangentes ont été reconstruits.\n") + validation;
    }
}


