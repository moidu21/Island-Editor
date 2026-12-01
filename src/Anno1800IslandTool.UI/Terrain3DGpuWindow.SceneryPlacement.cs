using Anno1800IslandTool.Core.Localization;
using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Pipeline.Services;
using Anno1800IslandTool.UI.Rendering;

namespace Anno1800IslandTool.UI;
public partial class Terrain3DGpuWindow
{
    private sealed record SceneryChoice(string File,string Label,int Category);
    private List<SceneryChoice> _sceneryCatalog=new();
    private readonly List<SceneryPlacement> _pendingScenery=new();
    private bool _refreshingSceneryCatalog,_bindingScenery;
    private string? _selectedScenery;
    private int _pendingSceneryRevision;
    private readonly SemaphoreSlim _pendingSceneryWorker=new(1,1);
    private async void RefreshSceneryCatalog_Click(object sender,RoutedEventArgs e)=>await RefreshSceneryCatalogAsync();
    private async Task RefreshSceneryCatalogAsync()
    {
        if(_refreshingSceneryCatalog)return;
        _refreshingSceneryCatalog=true;
        try
        {
            var prepared = await GameResourcesUi.PrepareAsync(this, new Progress<string>(p => { if (!_previewClosed) SceneryPlacementStatus.Text = p; }), _resourceLifetime.Token);
            var root = _previewDataRoot = prepared.Root;
            var directory=root;
            _sceneryCatalog=await Task.Run(()=>GameResourcesUi.SceneryFiles(root)
                .Select(path=>{
                    string relative=Path.GetRelativePath(root,path).Replace('\\','/');
                    bool water = SeededIslandScenery.Aquatic(relative) || relative.Contains("waterfall") || relative.Contains("water_canal");
                    int category=IsIceScenery(relative)?4:water?3:relative.Contains("/rocks/",StringComparison.OrdinalIgnoreCase)?0:relative.Contains("/vegetation/",StringComparison.OrdinalIgnoreCase)?1:2;
                    return new SceneryChoice("data/"+relative,IsIceScenery(relative)?IceSceneryLabel(relative):relative.Replace("graphics/props/", ""),category);
                }).OrderBy(p=>p.Label,StringComparer.OrdinalIgnoreCase).ToList());
            _sceneryCatalog.AddRange(AnimatedSceneryPlacement.Catalog.Select(a => new SceneryChoice(a.File,UiLocalizationManager.T(a.Label),3)));
            if(!_previewClosed)BindSceneryCatalog();
        }
        catch(Exception ex){if(!_previewClosed)SceneryPlacementStatus.Text=ex.Message;}
        finally{_refreshingSceneryCatalog=false;}
    }
    private void SceneryCategory_Changed(object sender,SelectionChangedEventArgs e)
    {if(!_initializing && SceneryModel is not null)BindSceneryCatalog();}
    private void SceneryModel_Changed(object sender,SelectionChangedEventArgs e)
    {
        if (_bindingScenery || _initializing) return;
        _selectedScenery=(SceneryModel.SelectedItem as SceneryChoice)?.File;
        if (_selectedScenery is not null) BrushToolListBox.SelectedIndex=14;
        UpdateWaterfallTiltControls();
        if (IsLoaded) ApplyGamePreviewLighting();
        _ = LoadPlacementCursorAsync();
    }
    private void BindSceneryCatalog()
    {
        _bindingScenery=true;
        try
        {
            var choices=_sceneryCatalog.Where(c=>c.Category==SceneryCategory.SelectedIndex).ToArray();
            SceneryModel.ItemsSource=choices;
            SceneryModel.SelectedItem=choices.FirstOrDefault(c=>c.File==_selectedScenery)??choices.FirstOrDefault();
            _selectedScenery=(SceneryModel.SelectedItem as SceneryChoice)?.File;
            if (SceneryCategory.SelectedIndex == 4) SceneryPlacementStatus.Text = TextCatalog.T("Glace : plaques, icebergs et rochers. La hauteur suit le terrain sous le pointeur ; ajustez le décalage pour la surface de l’eau. Validez le terrain pour enregistrer.");
            else if (SceneryCategory.SelectedIndex == 3) SceneryPlacementStatus.Text = TextCatalog.T("Plantes aquatiques : cliquez sur un fond immergé. Pour les cascades, réglez la hauteur et l’inclinaison.");
        }
        finally{_bindingScenery=false;}
        if(IsLoaded)ApplyGamePreviewLighting();
        UpdateWaterfallTiltControls();
        _ = LoadPlacementCursorAsync();
    }
    private void UpdateWaterfallTiltControls()
    {
        if (SceneryTilt is null) return;
        bool cascade = _selectedScenery is not null && AnimatedSceneryPlacement.Supports(_selectedScenery);
        SceneryTilt.IsEnabled = cascade;
        SceneryTiltLabel.IsEnabled = cascade;
    }
    private static bool IsIceScenery(string file)
    {
        var path = file.Replace('\\', '/');
        return path.Contains("/ice/", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/rocks_ice/", StringComparison.OrdinalIgnoreCase);
    }
    private static string IceSceneryLabel(string file)
    {
        string name = Path.GetFileNameWithoutExtension(file);
        string label = name.StartsWith("iceberg_", StringComparison.OrdinalIgnoreCase) ? TextCatalog.T("Iceberg")
            : name.StartsWith("rock_ice_", StringComparison.OrdinalIgnoreCase) ? UiLocalizationManager.T("Rocher de glace")
            : name.Contains("small", StringComparison.OrdinalIgnoreCase) ? UiLocalizationManager.T("Plaque de glace — petite")
            : name.Contains("medium", StringComparison.OrdinalIgnoreCase) ? UiLocalizationManager.T("Plaque de glace — moyenne")
            : name.Contains("large", StringComparison.OrdinalIgnoreCase) ? UiLocalizationManager.T("Plaque de glace — grande")
            : name.Contains("giant", StringComparison.OrdinalIgnoreCase) ? Anno1800IslandTool.Core.Localization.TextCatalog.T("Glace — élément géant")
            : Anno1800IslandTool.Core.Localization.TextCatalog.T("Objet pris dans la glace");
        return $"{label} · {name} ({(file.Contains("dlc03/", StringComparison.OrdinalIgnoreCase) ? TextCatalog.T("Arctique") : Anno1800IslandTool.Core.Localization.TextCatalog.T("jeu de base"))})";
    }
    private void GenerateScenery_Click(object sender,RoutedEventArgs e)
    {
        if (_previewOnly || BusyWork.IsBusy) return;
        try
        {
            if (!int.TryParse(ScenerySeed.Text,out int seed)) throw new ArgumentException(TextCatalog.T("Saisissez une graine entière."));
            if (_sceneryCatalog.Count==0) throw new InvalidOperationException(TextCatalog.T("Actualisez la liste des décors pour charger les modèles du biome."));
            var files=_sceneryCatalog.Select(p=>p.File).ToArray();
            var manual=_pendingScenery.Where(p=>!p.Seeded).ToArray();
            var placements=BusyWork.Run(this,()=>SeededIslandScenery.Generate(_project,seed,files,manual,TryVisibleTerrainPoint,_resourceLifetime.Token));
            if (placements.Count==0) { SceneryPlacementStatus.Text=TextCatalog.T("La densité de référence est déjà atteinte ou le terrain ne présente aucun habitat disponible."); return; }
            BeginToolHistoryAction();
            _pendingScenery.RemoveAll(p=>p.Seeded);
            _pendingScenery.AddRange(placements);
            CompleteToolHistoryAction();
            _ = RefreshPendingSceneryAsync();
            if (_project.Rd3d.PropGrid.FileNames.Any(ProtectedScenery.IsSeeded)) _ = BuildGamePreviewAsync();
            RefreshWorkspaceState();
        }
        catch(Exception ex){SceneryPlacementStatus.Text=ex.Message;}
    }

    private Float3? TryVisibleTerrainPoint(Float3 point)
    {
        if (_terrainRayIndex is null || _geometry?.Positions is null) return null;
        var rayTop=Math.Max(_sceneBounds.Max.Y,WorldHeightToSceneY(128))+32f;
        var origin=new Vector3(point.X/_project.Root.MapSize*_project.Rd3d.GridWidth,rayTop,
            point.Z/_project.Root.MapSize*_project.Rd3d.GridHeight);
        if (!_terrainRayIndex.TryFindNearest(new HelixToolkit.Maths.Ray(origin,-Vector3.UnitY),_geometry.Positions,_geometry.Indices,out var distance)) return null;
        return point with {Y=TerrainHeightEncoding.LegacyFineHeightToWorldHeight(SceneYToDecodedHeight(origin.Y-distance))};
    }

    private string? _sceneryRiverSource;
    private PreviewRiverVertex[] _sceneryRiverWater=[];
    private bool SceneryIsSubmerged(Float3 p)
    {
        if (p.Y<0) return true;
        string? source=_project.RawContent.GameDataText;
        if (!ReferenceEquals(source,_sceneryRiverSource))
        {
            _sceneryRiverWater=PreviewSceneReader.Rivers(source);
            _sceneryRiverSource=source;
        }
        return SeededIslandScenery.BelowRiver(p,_sceneryRiverWater);
    }

    private void AddSceneryPoint(Vector3 hit)
    {
        try
        {
            if(SceneryModel.SelectedItem is not SceneryChoice choice)throw new InvalidOperationException(UiLocalizationManager.T("Sélectionnez un décor dans la liste."));
            float scale=PreviewSceneReader.Number(SceneryScale.Text,float.NaN),angle=PreviewSceneReader.Number(SceneryRotation.Text,float.NaN);
            if(!float.IsFinite(scale)||scale<.05f||scale>20||!float.IsFinite(angle))throw new InvalidOperationException(UiLocalizationManager.T("Échelle : 0,05 à 20. Rotation : nombre de degrés."));
            float size=Math.Max(1,_project.Root.MapSize);
            var position=new Float3(hit.X/Math.Max(1,_project.Rd3d.GridWidth)*size,
                TerrainHeightEncoding.LegacyFineHeightToWorldHeight(SceneYToDecodedHeight(hit.Y)),hit.Z/Math.Max(1,_project.Rd3d.GridHeight)*size);
            if (SeededIslandScenery.Aquatic(choice.File) && !SceneryIsSubmerged(position)) throw new InvalidOperationException(TextCatalog.T("Placez ce décor sur le fond immergé de la mer ou d’une rivière."));
            if (AnimatedSceneryPlacement.Supports(choice.File) || IsIceScenery(choice.File))
            {
                float offset=PreviewSceneReader.Number(SceneryHeightOffset.Text,float.NaN);
                if (!float.IsFinite(offset)) throw new ArgumentException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Hauteur invalide."));
                position=position with { Y=position.Y+offset };
            }
            float tilt = AnimatedSceneryPlacement.Supports(choice.File) ? PreviewSceneReader.Number(SceneryTilt.Text,float.NaN) : 0;
            if (!float.IsFinite(tilt)) throw new ArgumentException(UserProfile.L("Inclinaison invalide.", "Invalid tilt.", "Ungültige Neigung."));
            _pendingScenery.Add(new(choice.File,position,angle,scale,SceneryDestructible.IsChecked==true,tilt));
            RefreshAnimatedSceneryMarkers();
            _ = RefreshPendingSceneryAsync();
        }
        catch(Exception ex){SceneryPlacementStatus.Text=ex.Message;}
    }
    private async Task RefreshPendingSceneryAsync()
    {
        int revision=++_pendingSceneryRevision;
        RefreshAnimatedSceneryMarkers();
        var pending=_pendingScenery.ToArray();var root=_previewDataRoot;
        PendingSceneryGroup.Children.Clear();
        SceneryPlacementStatus.Text=string.Format(UiLocalizationManager.T("{0} décors en attente de validation."),_pendingScenery.Count);
        if(pending.Length==0||root is null)return;
        await _pendingSceneryWorker.WaitAsync();
        try
        {
            if(revision!=_pendingSceneryRevision||_previewClosed)return;
            var prepared = await GameResourcesUi.PrepareAsync(this, null, _resourceLifetime.Token);
            root = _previewDataRoot = prepared.Root;
            await prepared.Cache.EnsureAsync(prepared.Folder, root, pending.Select(p => p.File).Distinct(StringComparer.OrdinalIgnoreCase), null, _resourceLifetime.Token);
            bool enhanceColors=PreviewColor.ShouldEnhance(_project);
            var scene=await Task.Run(()=>{
                var names=pending.Select(p=>p.File).Distinct().ToArray();
                var instances=pending.Select(p=>SceneryPlacementService.Serialize(AnimatedSceneryPlacement.Supports(p.File)?p with {RotationDegrees=-p.RotationDegrees}:p,Array.IndexOf(names,p.File))).ToArray();
                using var decoder=new GamePreviewDdsReader();
                return ReadPreviewScenery(root,names,instances,null,new(),decoder,_resourceLifetime.Token,enhanceColors);
            });
            if(revision!=_pendingSceneryRevision||_previewClosed)return;
            AddSceneryBatches(scene.Batches,PendingSceneryGroup);
            if(scene.Missing.Length>0)SceneryPlacementStatus.Text+="\n"+string.Join("\n",scene.Missing.Take(3));
        }
        catch(Exception ex){if(revision==_pendingSceneryRevision&&!_previewClosed)SceneryPlacementStatus.Text=ex.Message;}
        finally{_pendingSceneryWorker.Release();}
    }
    private void CommitPendingScenery()
    {
        if(_pendingScenery.Count==0)return;
        var placements=_pendingScenery.ToArray();
        for(int i=0;i<placements.Length;i++)
        {
            var item=placements[i];
            if(!SeededIslandScenery.Aquatic(item.File))continue;
            var floor=TryVisibleTerrainPoint(item.Position);
            if(floor is not Float3 p || !SceneryIsSubmerged(p))
                throw new InvalidOperationException(TextCatalog.F($"Décor aquatique hors de l’eau en ({item.Position.X:0.#}, {item.Position.Z:0.#}). Déplacez-le avant de valider."));
            placements[i]=item with {Position=p};
        }
        SceneryPlacementService.Commit(_project,placements,_previewDataRoot ?? throw new InvalidOperationException(TextCatalog.T("Chargez les ressources du jeu.")));
        _pendingScenery.Clear(); RefreshAnimatedSceneryMarkers(); ++_pendingSceneryRevision;PendingSceneryGroup.Children.Clear();
        SceneryPlacementStatus.Text=UiLocalizationManager.T("Décors enregistrés dans l’île.");
    }
}
