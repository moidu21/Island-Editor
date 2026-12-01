using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Pipeline.Services;
using Anno1800IslandTool.UI.Rendering;
using HelixToolkit;
using HelixToolkit.Maths;
using Color = System.Windows.Media.Color;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
namespace Anno1800IslandTool.UI;

public partial class Terrain3DGpuWindow
{
    private HelixToolkit.Wpf.SharpDX.Material? _technicalPreviewMaterial;
    private string? _previewDataRoot;
    private CancellationTokenSource? _previewCancellation;
    private readonly SemaphoreSlim _previewWorker = new(1,1);
    private bool _previewClosed;
    private readonly CancellationTokenSource _resourceLifetime = new();
    private void InitializeGamePreview()
    {
        _previewDataRoot = RdaGameResources.ActiveDataRoot;
        InitializePreviewPerformance();
        GpuViewport.CameraChanged += (_,_) => {UpdatePreviewCameraClipping();UpdateAdaptivePreview();};
        GamePreviewPath.Text=RdaGameResources.SavedGameFolder() ?? UiLocalizationManager.T("Dossier du jeu ou maindata");
    }
    private async void GamePreviewFolder_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var prepared = await GameResourcesUi.PrepareAsync(this, new Progress<string>(p => GamePreviewStatus.Text = p), _resourceLifetime.Token, true);
            _previewDataRoot = prepared.Root; GamePreviewPath.Text = prepared.Folder;
            await BuildGamePreviewAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { GamePreviewStatus.Text = ex.Message; }
    }
    private async void GamePreview_Changed(object sender,RoutedEventArgs e)
    {
        if(_initializing || _previewClosed || !IsLoaded)return;
        ApplyGamePreviewLighting();
        if(GamePreviewCheck.IsChecked!=true)
        {
            _previewCancellation?.Cancel();TerrainLayerPreview.Install(_effectsManager,TerrainModel,null);TerrainModel.Material=_technicalPreviewMaterial;
            if(_geometry is not null)_geometry.TextureCoordinates=null;
            _finePreviewGeometry=null;_coarsePreviewGeometry=null;TerrainModel.Geometry=_geometry;
            PreviewOceanModel.Geometry=null;PreviewOceanModel.Material=null;ClearPreviewScenery();
        RequestViewportRefresh();
            GamePreviewStatus.Text="";return;
        }
        await BuildGamePreviewAsync();
    }
    private Task BuildGamePreviewAsync()
    {
        if (BusyWork.IsBusy && !BusyWork.OwnsOperation) return Task.CompletedTask;
        if (_previewClosed || GamePreviewCheck.IsChecked != true || _geometry is null) return Task.CompletedTask;
        // Keep the existing operation when called by import/material/geometry work.
        // Direct activation uses the same modal overlay through the entire async chain.
        BusyWork.RunOperation(this, BuildGamePreviewCoreAsync);
        return Task.CompletedTask;
    }
    private async Task BuildGamePreviewCoreAsync()
    {
        _previewCancellation?.Cancel();
        var cancellation=new CancellationTokenSource();_previewCancellation=cancellation;
        var token=cancellation.Token;
        try
        {
            await _previewWorker.WaitAsync(token);
            try
            {
                if(_previewClosed)return;
                var progress = new Progress<string>(p => { if (!_previewClosed && ReferenceEquals(_previewCancellation, cancellation)) GamePreviewStatus.Text = p; });
                // Resource extraction survives display setting changes; closing the window cancels it.
                var prepared = await GameResourcesUi.PrepareAsync(this, progress, _resourceLifetime.Token);
                token.ThrowIfCancellationRequested();
                var root = _previewDataRoot = prepared.Root;
                GamePreviewPath.Text = prepared.Folder;
                var original=_previewMaterialMap ?? _project.Rd3d.MaterialMap;
                var map=new TerrainMaterialMap{Width=original.Width,Height=original.Height,MaterialIdBlockSize=original.MaterialIdBlockSize,
                    PackedMaterialIds=(uint[])original.PackedMaterialIds.Clone(),PackedMaterialAlphas=(uint[])original.PackedMaterialAlphas.Clone()};
                var materialSet=_project.MaterialSet;
                if(materialSet is null && _embeddedMaterialSets.TryRead(_project.EffectiveMaterialSetName,out var setText))
                    materialSet=new Anno1800IslandTool.Formats.Readers.MaterialSetReader().Read(_project.EffectiveMaterialSetName,setText);
                bool enhanceColors=PreviewColor.ShouldEnhance(_project);
                var definitions = materialSet?.Materials.Where(m => m.IsPaintableSurface()).ToArray() ?? [];
                var objectIds = materialSet?.Materials.Where(m => m.Type?.Trim() == "1").Select(m => m.Id).ToHashSet() ?? [];
                bool arctic = materialSet?.UsesArcticShading(_project.EffectiveMaterialSetName) == true;
                int size=GamePreviewQuality.SelectedIndex switch{0=>1024,2=>4096,_=>2048};
                bool gpuLayers=PreviewGpuLayersCheck.IsChecked==true;
                var privateNormals=PreviewPrivateNormals.Snapshot(_project,definitions);
                int sourceSize=GamePreviewQuality.SelectedIndex switch{0=>256,2=>1024,_=>512};
                float worldWidth=Math.Max(1,_project.Root.MapSize),worldHeight=worldWidth*Math.Max(1,_project.Rd3d.GridHeight)/Math.Max(1,_project.Rd3d.GridWidth);
                var propFiles=_project.Rd3d.PropGrid.FileNames.Select(ProtectedScenery.PreviewResource).ToArray();
                var hiddenSeeded=_pendingScenery.Any(p=>p.Seeded) ? _project.Rd3d.PropGrid.FileNames.Select(ProtectedScenery.IsSeeded).ToArray() : [];
                var propInstances=_project.Rd3d.PropGrid.Instances.Select(p=>p.RawNoneXml)
                    .Where(xml=>hiddenSeeded.Length==0 || !hiddenSeeded.ElementAtOrDefault((int?)System.Xml.Linq.XElement.Parse(xml).Element("Index") ?? -1)).ToArray();
                var gameDataText=_project.RawContent.GameDataText;
                var slotGuids=_project.Root.SlotObjects.Select(s=>s.ObjectGuid).ToHashSet();
                var tintPages = _project.TintMapPages.Values.Select(p => new PreviewTintPage(p.Key, p.RawDdsBytes)).ToArray();
                float rawWidth = worldWidth * 32, rawHeight = worldHeight * 32;
                var wanted = new HashSet<string>(slotGuids);
                if (!string.IsNullOrWhiteSpace(gameDataText))
                    foreach (var obj in System.Xml.Linq.XDocument.Parse(gameDataText).Descendants().Where(n =>
                        n.Element("guid") is not null && n.Element("Position") is not null &&
                        (slotGuids.Contains(n.Element("guid")!.Value) || DepositSlotService.IsDepositGuid(n.Element("guid")!.Value) || n.Element("Slot") is not null)))
                        wanted.Add(obj.Element("guid")!.Value);
                var assetModels = await Task.Run(() => PreviewSceneReader.AssetModels(root, wanted, token), token);
                await Task.Run(() => prepared.Cache.EnsureAsync(prepared.Folder, root,
                    definitions.Select(d => d.FileName ?? "").Concat(propFiles).Concat(assetModels.Values).Concat(AnimatedSceneryPlacement.Catalog.Select(a=>a.File))
                    .Append("data/graphics/effects/water/water_plane_02_norm_0.dds"), progress, _resourceLifetime.Token), token);
                token.ThrowIfCancellationRequested();
                GamePreviewStatus.Text=UiLocalizationManager.T("Préparation des textures…");
                var result=await Task.Run(()=>
                {
                    if(map.Width<=0 || map.Height<=0 || map.MaterialIdBlockSize<=0
                        || map.PackedMaterialIds.Length!=map.ExpectedPackedMaterialIdCount
                        || map.PackedMaterialAlphas.Length!=map.ExpectedPackedAlphaCount)
                        throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Invalid material map."));
                    uint used = 0;
                    for (int by = 0; by < map.BlockHeight; by++)
                    {
                        token.ThrowIfCancellationRequested();
                        for (int bx = 0; bx < map.BlockWidth; bx++)
                        {
                            uint weights = 0, ids = map.PackedMaterialIds[by * map.BlockWidth + bx];
                            int right = Math.Min((bx + 1) * map.MaterialIdBlockSize, map.Width);
                            int bottom = Math.Min((by + 1) * map.MaterialIdBlockSize, map.Height);
                            for (int y = by * map.MaterialIdBlockSize; y < bottom; y++)
                                for (int x = bx * map.MaterialIdBlockSize; x < right; x++)
                                    weights |= map.PackedMaterialAlphas[y * map.Width + x];
                            for (int shift = 0; shift < 30; shift += 5)
                                if (((weights >> shift) & 31) != 0) used |= 1u << (int)((ids >> shift) & 31);
                        }
                    }
                    var textures=new Dictionary<int,PreviewTexture>();
                    var normals=new Dictionary<int,PreviewTexture>();var specular=new Dictionary<int,PreviewTexture>();
                    var missing=new List<string>();
                    using var decoder=new GamePreviewDdsReader();
                    for (int id = 0; id < 32; id++)
                    {
                        if ((used & (1u << id)) == 0) continue;
                        token.ThrowIfCancellationRequested();
                        var definition=definitions.FirstOrDefault(d=>d.Id==id);
                        if (definition is null)
                        {
                            if (!objectIds.Contains(id)) missing.Add($"{id} ({materialSet?.FileName})");
                            continue;
                        }
                        if(!GameDataTextureResolver.TryResolveTerrainTextures(root,definition,out var diffuse,out var normal)) {missing.Add($"{id} ({definition.FileName})");continue;}
                        try { textures[id]=decoder.Read(diffuse!,Math.Max(.1f,definition.Repetition ?? 4f),sourceSize); }
                        catch(Exception ex) when(ex is IOException or NotSupportedException or SharpDX.SharpDXException) {missing.Add(id.ToString());}
                        ReadOptional(normal,normals);
                        if(privateNormals.TryGetValue(id,out var privateNormal))
                            normals[id]=decoder.ReadBytes(privateNormal,Math.Max(.1f,definition.Repetition ?? 4f),sourceSize);
                        ReadOptional(GameDataTextureResolver.ResolveTerrainSpecular(root,definition),specular);
                        void ReadOptional(string? path,Dictionary<int,PreviewTexture> target)
                        {
                            if(path is null)return;
                            try { target[id]=decoder.Read(path,Math.Max(.1f,definition.Repetition ?? 4f),sourceSize); }
                            catch(Exception ex) when(ex is IOException or NotSupportedException or SharpDX.SharpDXException)
                            { missing.Add($"{id} ({Path.GetFileName(path)})"); }
                        }
                    }
                    token.ThrowIfCancellationRequested();
                    var layers=definitions.Select(d=>new PreviewLayer(d.Id,d.AlphaSharpness ?? 5)).ToArray();
                    var surface=gpuLayers?null:GamePreviewTextureBaker.BakeSurface(map,textures,normals,specular,size,worldWidth,worldHeight,token,layers);
                    TerrainLayerPreview? gpu = null;
                    if (gpuLayers)
                    {
                        var tint = GamePreviewTint.BuildGpuTexture(size, tintPages, rawWidth, rawHeight, token);
                        gpu = TerrainLayerPreview.Build(map,textures,normals,specular,layers,worldWidth,worldHeight,sourceSize,tint.Pixels,tint.Size,token,arctic);
                    }
                    else
                    {
                        GamePreviewTint.Apply(surface!.DiffuseBgra,size,tintPages,rawWidth,rawHeight,token);
                        if(enhanceColors) PreviewColor.Enhance(surface.DiffuseBgra,true);
                    }
                    var reflection=GamePreviewTextureBaker.Bake(map,textures,256,worldWidth,worldHeight,token,layers);
                    GamePreviewTint.Apply(reflection,256,tintPages,rawWidth,rawHeight,token);
                    var scenery=ReadPreviewScenery(root,propFiles,propInstances,gameDataText,slotGuids,decoder,token,enhanceColors,gpuLayers);
                    return (surface,gpu,scenery,reflection,loaded:textures.Count,missing:string.Join(", ",missing));
                },token);
                if(token.IsCancellationRequested || _previewClosed)return;
                TerrainLayerPreview.Install(_effectsManager,TerrainModel,result.gpu?.Shader);
                TerrainModel.Material=result.gpu is not null ? (PhongMaterial)result.gpu.Material.Clone() : new PhongMaterial{DiffuseColor=Color4.White,AmbientColor=new Color4(.22f,.22f,.22f,1),
                    DiffuseMap=new TextureModel(result.surface!.DiffuseBgra,SharpDX.DXGI.Format.B8G8R8A8_UNorm,size,size),RenderDiffuseMap=true,RenderShadowMap=true,VertexColorBlendingFactor=0,
                    NormalMap=new TextureModel(result.surface!.NormalRgba,SharpDX.DXGI.Format.R8G8B8A8_UNorm,size,size),RenderNormalMap=true,
                    SpecularColorMap=new TextureModel(result.surface!.SpecularRgba,SharpDX.DXGI.Format.R8G8B8A8_UNorm,size,size),RenderSpecularColorMap=true,
                    SpecularColor=Color4.White,SpecularShininess=12,EnableAutoTangent=true};
                if (result.gpu is not null && TerrainModel.Material is PhongMaterial detailedTerrain)
                    detailedTerrain.ReflectiveColor = new Color4(DecodedHeightToSceneY(0),
                        TerrainHeightEncoding.MeshAndNormalUnitsPerRawStep / _sceneHeightScale, 0, 0);
                _waterTerrainColor=result.reflection;
                RefreshGamePreviewGeometry();ApplyPreviewScenery(result.scenery);
                await PrepareFinePreviewAsync(token);
                await WaitForGamePreviewRenderAsync(token);
                GamePreviewStatus.Text=string.Format(UiLocalizationManager.T(gpuLayers?"Rendu GPU · {0} matériaux · textures {1} × {1}.":"{0} textures chargées · aperçu {1} × {1}."),result.loaded,gpuLayers?sourceSize:size)
                    +(result.missing.Length>0 ? "\n"+UiLocalizationManager.T("Textures absentes ou non prises en charge (ID) : ")+result.missing : "");
            }
            finally{_previewWorker.Release();}
        }
        catch(OperationCanceledException) { }
        catch(Exception ex){if(!_previewClosed && !token.IsCancellationRequested)GamePreviewStatus.Text=UiLocalizationManager.T("Aperçu indisponible : ")+ex.Message;}
        finally{if(ReferenceEquals(_previewCancellation,cancellation))_previewCancellation=null;cancellation.Dispose();}
    }
    private async Task WaitForGamePreviewRenderAsync(CancellationToken token)
    {
        // DispatcherPriority.Render alone runs before a Direct3D frame is finished.
        // Wait for the viewport's completion event after attaching the final scene.
        await Dispatcher.InvokeAsync(() => UpdateLayout(), System.Windows.Threading.DispatcherPriority.Loaded);
        token.ThrowIfCancellationRequested();
        var rendered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int frames = 0;
        void OnRendered(object? sender, EventArgs args)
        {
            if (Interlocked.Increment(ref frames) >= 2) rendered.TrySetResult(true);
            else Dispatcher.BeginInvoke(new Action(RequestViewportRefresh));
        }
        GpuViewport.OnRendered += OnRendered;
        try
        {
            RequestViewportRefresh();
            // A lost/minimized rendering surface must not leave the editor locked forever.
            try { await rendered.Task.WaitAsync(TimeSpan.FromSeconds(45), token); }
            catch (TimeoutException)
            {
                throw new InvalidOperationException(UserProfile.L(
                    "Le rendu n’a pas abouti. Rétablissez la fenêtre puis réactivez l’aperçu jeu.",
                    "Rendering did not complete. Restore the window and enable the game preview again.",
                    "Das Rendern wurde nicht abgeschlossen. Stellen Sie das Fenster wieder her und aktivieren Sie die Spielvorschau erneut."));
            }
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        }
        finally { GpuViewport.OnRendered -= OnRendered; }
    }
    private void RefreshGamePreviewGeometry()
    {
        InvalidateAdaptivePreview();
        if(_geometry is null || GamePreviewCheck.IsChecked!=true)return;
        float w=_project.Rd3d.GridWidth>0?_project.Rd3d.GridWidth:Math.Max(1,_project.Root.MapSize*32),h=_project.Rd3d.GridHeight>0?_project.Rd3d.GridHeight:Math.Max(1,_project.Root.MapSize*32);
        var uv=new Vector2Collection(_geometry.Positions.Count);
        foreach(var p in _geometry.Positions)uv.Add(new Vector2(p.X/w,p.Z/h));
        // Reattach after changing the vertex layout: meshes were initially uploaded without UVs.
        TerrainModel.Geometry=null;
        RequestViewportRefresh();
        _geometry.TextureCoordinates=uv;
        _geometry.UpdateTextureCoordinates();
        TerrainModel.Geometry=_geometry;
        RequestViewportRefresh();
        float sea=DecodedHeightToSceneY(TerrainHeightEncoding.WorldHeightToLegacyFineHeight(-.025f));
        PreviewOceanModel.Geometry=new HelixToolkit.SharpDX.MeshGeometry3D{
            Positions=new Vector3Collection{new(-w*.25f,sea,-h*.25f),new(w*1.25f,sea,-h*.25f),new(w*1.25f,sea,h*1.25f),new(-w*.25f,sea,h*1.25f)},
            Normals=new Vector3Collection{Vector3.UnitY,Vector3.UnitY,Vector3.UnitY,Vector3.UnitY},Indices=new IntCollection{0,2,1,0,3,2}};
        PreviewOceanModel.Material=new PhongMaterial{DiffuseColor=new Color4(.025f,.16f,.23f,.75f),AmbientColor=new Color4(.07f,.18f,.25f,1),SpecularColor=Color4.White,SpecularShininess=100};
        PreviewShadowMap.OrthoWidth=Math.Max(w,h)*1.7;
        PreviewShadowMap.Distance=Math.Max(w,h)*2;
        PreviewShadowMap.FarFieldDistance=Math.Max(w,h)*6;
        ApplyGamePreviewLighting();
    }
    private void GamePreviewLighting_Changed(object sender,RoutedEventArgs e)
    {if(!_initializing && IsLoaded)ApplyGamePreviewLighting();}
    private void ApplyGamePreviewLighting()
    {
        if(GameSunAzimuth is null || HeightLegend is null)return;
        bool active=GamePreviewCheck.IsChecked==true;
        if(active && !ReferenceEquals(TerrainModel.Material, _technicalPreviewMaterial) && TerrainModel.Material is PhongMaterial terrainMaterial)
        {
            bool details=PreviewSurfaceDetailsCheck?.IsChecked==true;
            terrainMaterial.RenderNormalMap=details;
            terrainMaterial.RenderSpecularColorMap=details;
            terrainMaterial.SpecularColor=details?Color4.White:new Color4(.015f,.015f,.015f,1);
        }
        HeightLegend.Visibility=active?Visibility.Collapsed:Visibility.Visible;
        bool revealBed=RevealAquaticBed?.IsChecked==true && GetBrushMode()==GpuBrushMode.Scenery &&
            _selectedScenery is not null && SeededIslandScenery.Aquatic(_selectedScenery);
        PreviewOceanModel.IsRendering=active && !revealBed && GamePreviewWater.IsChecked==true;
        PreviewFillLight.IsRendering=!active;
        if(PreviewSceneryGroup is not null)PreviewSceneryGroup.IsRendering=active && PreviewSceneryCheck.IsChecked==true;
        if(PreviewRiverWaterModel is not null)PreviewRiverWaterModel.IsRendering=active && !revealBed && PreviewRiversCheck.IsChecked==true;
        GpuViewport.EnableSSAO=active && PreviewGpuLayersCheck?.IsChecked==true && PreviewEconomyCheck?.IsChecked!=true;
        UpdateWaterAnimation(active);
        if(active)
        {
            double az=GameSunAzimuth.Value*Math.PI/180,el=GameSunElevation.Value*Math.PI/180;
            PreviewSunLight.Direction=new Vector3D(-Math.Cos(az)*Math.Cos(el),-Math.Sin(el),-Math.Sin(az)*Math.Cos(el));
            byte sun=(byte)(GameSunIntensity.Value*255),ambient=(byte)(GameAmbientIntensity.Value*255);
            PreviewSunLight.Color=Color.FromRgb(sun,sun,sun);PreviewAmbientLight.Color=Color.FromRgb(ambient,ambient,ambient);
        }
        else{PreviewSunLight.Direction=new Vector3D(-.35,-.75,-.4);PreviewSunLight.Color=Colors.White;PreviewAmbientLight.Color=Color.FromRgb(104,104,104);}
        PreviewShadowMap.IsRendering=active && GamePreviewShadows.IsChecked==true;
        GpuViewport.IsShadowMappingEnabled=PreviewShadowMap.IsRendering;
        UpdatePreviewCameraClipping();
        SyncGuideControls(active);
        ApplyQuickLayers();

    }
    private void UpdatePreviewCameraClipping()
    {
        if(GpuViewport.Camera is not HelixToolkit.Wpf.SharpDX.PerspectiveCamera camera)return;
        bool active=GamePreviewCheck.IsChecked==true;
        var span=Math.Max(1,Math.Max(_project.Rd3d.GridWidth,_project.Rd3d.GridHeight));
        var clipping=GamePreviewCamera.Clipping(camera.LookDirection.Length,span);
        double near=active?clipping.Near:.1,far=active?clipping.Far:2_000_000;
        if(Math.Abs(camera.NearPlaneDistance-near)>.0001)camera.NearPlaneDistance=near;
        if(Math.Abs(camera.FarPlaneDistance-far)>.01)camera.FarPlaneDistance=far;
    }
    private void CloseGamePreview(){ClearPreviewScenery();_previewClosed=true;_resourceLifetime.Cancel();_previewCancellation?.Cancel();TerrainModel.Material=null;PreviewOceanModel.Geometry=null;}
}



