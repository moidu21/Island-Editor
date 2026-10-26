using System.Globalization;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
using Anno1800IslandTool.Pipeline.Editing;
using Anno1800IslandTool.UI.Rendering;
using HelixToolkit.Wpf.SharpDX;

namespace Anno1800IslandTool.UI;
public partial class Terrain3DGpuWindow
{
    private sealed record IslandElement(string Label, Float3 Position, PropGridInstanceDefinition? Prop = null, SlotObjectDefinition? Slot = null)
    { public override string ToString() => Label; }
    private readonly List<IslandElement> _islandElements = new();
    private TabItem? _elementsTab;
    private ListBox? _elementsList;
    private TextBox? _elementX, _elementZ, _elementAngle, _elementScale;
    private TextBlock? _elementInfo;
    private Action? _resourceUndo;
    private string? _propUndo;
    private PropGridInstanceDefinition? _propUndoTarget;
    private int _propUndoIndex;
    private void OpenElementList(object sender, RoutedEventArgs e)
    {
        if (_expandedView) ToggleExpandedView(sender, e);
        if (_elementsTab is null)
        {
            var panel = new StackPanel { Margin = new Thickness(8) };
            panel.Children.Add(new TextBlock { Text = Anno1800IslandTool.Core.Localization.TextCatalog.T("Ctrl + clic sur un repère dans la vue : sélectionner. Les positions sont en cases de l’île."), TextWrapping = TextWrapping.Wrap });
            var refresh = new Button { Content = "Actualiser la liste" }; refresh.Click += (_, _) => RefreshIslandElements(); panel.Children.Add(refresh);
            _elementsList = new ListBox { Height = 220 }; panel.Children.Add(_elementsList);
            _elementsList.SelectionChanged += (_, _) => ShowElementProperties();
            _elementInfo = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) }; panel.Children.Add(_elementInfo);
            TextBox Field(string label) { panel.Children.Add(new TextBlock { Text = label }); var box = new TextBox { Margin = new Thickness(0, 2, 0, 5) }; panel.Children.Add(box); return box; }
            _elementX = Field("Position X"); _elementZ = Field("Position Z"); _elementAngle = Field("Rotation (degrés)"); _elementScale = Field("Taille");
            var center = new Button { Content = Anno1800IslandTool.Core.Localization.TextCatalog.T("⌖ Voir cet élément") }; center.Click += (_, _) => { if (_elementsList.SelectedItem is IslandElement item) CenterOnElement(item.Position); }; panel.Children.Add(center);
            var apply = new Button { Content = Anno1800IslandTool.Core.Localization.TextCatalog.T("Appliquer à l’objet sélectionné") }; apply.Click += (_, _) => EditSelectedProp(false); panel.Children.Add(apply);
            var delete = new Button { Content = Anno1800IslandTool.Core.Localization.TextCatalog.T("Supprimer l’objet sélectionné") }; delete.Click += (_, _) => EditSelectedProp(true); panel.Children.Add(delete);
            var undo = new Button { Content = Anno1800IslandTool.Core.Localization.TextCatalog.T("Annuler la dernière modification d’objet") }; undo.Click += async (_, _) =>
            {
                if (_resourceUndo is not null) { _resourceUndo(); _resourceUndo = null; RefreshMinePreview(); await ObjectChanged(); return; }
                if (_propUndoTarget is null || _propUndo is null) return;
                _propUndoTarget.RawNoneXml = _propUndo;
                if (!_project.Rd3d.PropGrid.Instances.Contains(_propUndoTarget)) _project.Rd3d.PropGrid.Instances.Insert(Math.Min(_propUndoIndex, _project.Rd3d.PropGrid.Instances.Count), _propUndoTarget);
                _propUndoTarget = null; _propUndo = null; await ObjectChanged();
            }; panel.Children.Add(undo);
            _elementsTab = new TabItem { Header = Anno1800IslandTool.Core.Localization.TextCatalog.T("Éléments"), Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
            GpuToolTabs.Items.Add(_elementsTab);
        }
        RefreshIslandElements(); GpuToolTabs.SelectedItem = _elementsTab;
    }
    private void RefreshIslandElements()
    {
        _islandElements.Clear();
        foreach (var slot in _project.Root.SlotObjects)
        {
            var name = MineSlotService.Catalog.FirstOrDefault(m => m.Guid == slot.ObjectGuid)?.Label;
            name ??= DepositSlotService.IsDepositGuid(slot.ObjectGuid) ? (slot.ObjectGuid is "100417" or "101061" ? "Argile" : Anno1800IslandTool.Core.Localization.TextCatalog.T("Pétrole")) : "Ressource " + slot.ObjectGuid;
            _islandElements.Add(new(name + " · " + slot.ObjectId, slot.Position, Slot: slot));
        }
        foreach (var prop in _project.Rd3d.PropGrid.Instances)
        {
            try
            {
                var xml = XElement.Parse(prop.RawNoneXml); var index = (int?)xml.Element("Index") ?? -1;
                var file = _project.Rd3d.PropGrid.FileNames.ElementAtOrDefault(index) ?? Anno1800IslandTool.Core.Localization.TextCatalog.T("Décor");
                var v = PreviewSceneReader.Vector(xml.Element("Position")?.Value);
                _islandElements.Add(new(System.IO.Path.GetFileNameWithoutExtension(file) + $" · {v.X:0.#}, {v.Z:0.#}", new Float3(v.X, v.Y, v.Z), prop));
            }
            catch (System.Xml.XmlException) { }
        }
        var coasts = RegisteredCoasts.Read(_project.RawContent.GameDataText);
        for (int i = 0; i < coasts.Paths.Count; i++)
        { var p = coasts.Paths[i][coasts.Paths[i].Length / 2]; _islandElements.Add(new(Anno1800IslandTool.Core.Localization.TextCatalog.F($"Côte {i + 1}"), new(p.X, p.Y, p.Z))); }
        var rivers = PreviewSceneReader.Rivers(_project.RawContent.GameDataText);
        if (rivers.Length > 0) { var p = rivers[rivers.Length / 2].Position; _islandElements.Add(new(Anno1800IslandTool.Core.Localization.TextCatalog.T("Rivières — surface d’eau"), new(p.X, p.Y, p.Z))); }
        if (_elementsList is not null) _elementsList.ItemsSource = _islandElements.ToArray();
    }
    private void ShowElementProperties()
    {
        if (_elementsList?.SelectedItem is not IslandElement item) return;
        _elementX!.Text = item.Position.X.ToString(CultureInfo.InvariantCulture); _elementZ!.Text = item.Position.Z.ToString(CultureInfo.InvariantCulture);
        _elementAngle!.Text = "0"; _elementScale!.Text = "1";
        if (item.Prop is not null)
        {
            var xml = XElement.Parse(item.Prop.RawNoneXml);
            var q = (xml.Element("Rotation")?.Value ?? "0 0 0 1").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(v => PreviewSceneReader.Number(v)).ToArray();
            if (q.Length == 4) _elementAngle.Text = (MathF.Atan2(q[1], q[3]) * 360 / MathF.PI).ToString("0.###", CultureInfo.InvariantCulture);
            _elementScale.Text = PreviewSceneReader.Vector(xml.Element("Scale")?.Value, Vector3.One).X.ToString("0.###", CultureInfo.InvariantCulture);
        }
        _elementInfo!.Text = item.Slot is not null && ResourceElementEditing.CanEdit(_project, item.Slot) ? Anno1800IslandTool.Core.Localization.TextCatalog.T("Ressource sélectionnée. Rotation = angle ajouté au groupe. La taille des ressources reste fixe.") : item.Prop is null ? Anno1800IslandTool.Core.Localization.TextCatalog.T("Repère de ressource / zone. Navigation disponible ; modification depuis l’outil dédié.") : Anno1800IslandTool.Core.Localization.TextCatalog.T("Décor sélectionné. Appliquer modifie le projet ; Enregistrer ZIP conserve le résultat.");
    }
    internal void FocusTerrainPage(Anno1800IslandTool.Core.Terrain.MeshPage page)
    {
        var vertices = page.Clusters.SelectMany(c => c.Vertices).ToArray();
        if (vertices.Length == 0 || GpuViewport.Camera is not HelixToolkit.Wpf.SharpDX.PerspectiveCamera camera) return;
        var target = new Point3D(vertices.Average(v => v.X), WorldHeightToSceneY(vertices.Average(v => v.WorldHeight)), vertices.Average(v => v.Z));
        camera.Position = target - camera.LookDirection;
    }

    private void CenterOnElement(Float3 p)
    {
        if (GpuViewport.Camera is not HelixToolkit.Wpf.SharpDX.PerspectiveCamera camera) return;
        var target = new Point3D(p.X * _project.Rd3d.GridWidth / _project.Root.MapSize, WorldHeightToSceneY(p.Y), p.Z * _project.Rd3d.GridHeight / _project.Root.MapSize);
        camera.Position = target - camera.LookDirection;
    }
    private bool SelectElementAt(Point pointer)
    {
        if (_islandElements.Count == 0) RefreshIslandElements();
        IslandElement? selected = null; double best = 20 * 20;
        foreach (var item in _islandElements)
        {
            var p = item.Position;
            var screen = GpuViewport.Project(new Point3D(p.X * _project.Rd3d.GridWidth / _project.Root.MapSize, WorldHeightToSceneY(p.Y), p.Z * _project.Rd3d.GridHeight / _project.Root.MapSize));
            var d = (screen - pointer).LengthSquared;
            if (d < best) { best = d; selected = item; }
        }
        if (selected is null) return false;
        OpenElementList(this, new RoutedEventArgs());
        _elementsList!.SelectedItem = _islandElements.FirstOrDefault(i => i.Label == selected.Label);
        _elementsList.ScrollIntoView(_elementsList.SelectedItem); return true;
    }
    private async void EditSelectedProp(bool delete)
    {
        if (_previewOnly || BusyWork.IsBusy || _elementsList?.SelectedItem is not IslandElement item) return;
        if (_originalRaw1.Count > 0 || _footprintDirty || _pendingFineTerrainStamps.Count > 0 ||
            _pendingTreeInstances.Count > 0 || _pendingRiverPoints.Count > 0 || _pendingRiverSlotClicks.Count > 0 ||
            _pendingMines.Count > 0 || _pendingDeposits.Count > 0 || _pendingScenery.Count > 0)
        { _elementInfo!.Text = Anno1800IslandTool.Core.Localization.TextCatalog.T("Validez d’abord les retouches du terrain avant de modifier un élément."); return; }
        if (item.Slot is not null)
        {
            try
            {
                string? previousGame = _project.RawContent.GameDataText, previousRoot = _project.RawContent.RootText;
                var previousSlots = _project.Root.SlotObjects.Select(s => new SlotObjectDefinition { ObjectId=s.ObjectId, ObjectGuid=s.ObjectGuid, Position=s.Position }).ToList();
                ResourceElementEditing.Change(_project, item.Slot, PreviewSceneReader.Number(_elementX!.Text, float.NaN), PreviewSceneReader.Number(_elementZ!.Text, float.NaN), PreviewSceneReader.Number(_elementAngle!.Text, float.NaN), delete);
                _propUndo = null; _propUndoTarget = null;
                _resourceUndo = () => { _project.RawContent.GameDataText=previousGame; _project.RawContent.RootText=previousRoot; _project.Root.SlotObjects=previousSlots; };
                RefreshMinePreview(); await ObjectChanged();
            }
            catch (Exception ex) { _elementInfo!.Text = ex.Message; }
            return;
        }
        if (item.Prop is null) return;
        try
        {
            var xml = XElement.Parse(item.Prop.RawNoneXml);
            if (!delete)
            {
                float x = PreviewSceneReader.Number(_elementX!.Text, float.NaN), z = PreviewSceneReader.Number(_elementZ!.Text, float.NaN);
                float angle = PreviewSceneReader.Number(_elementAngle!.Text, float.NaN), scale = PreviewSceneReader.Number(_elementScale!.Text, float.NaN);
                if (!float.IsFinite(angle) || !float.IsFinite(scale) || scale < .05f || scale > 20) throw new ArgumentException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Rotation et taille invalides (taille : 0,05 à 20)."));
                var p = MineSlotService.TerrainPoint(_project, x, z);
                string N(float v) => v.ToString("R", CultureInfo.InvariantCulture).Replace('.', ',');
                xml.SetElementValue("Position", $"{N(p.X)} {N(p.Y)} {N(p.Z)}");
                xml.SetElementValue("Scale", $"{N(scale)} {N(scale)} {N(scale)}");
                xml.SetElementValue("Rotation", $"0 {N(MathF.Sin(angle*MathF.PI/360))} 0 {N(MathF.Cos(angle*MathF.PI/360))}");
            }
            _resourceUndo = null;
            _propUndoTarget = item.Prop; _propUndo = item.Prop.RawNoneXml; _propUndoIndex = _project.Rd3d.PropGrid.Instances.IndexOf(item.Prop);
            if (delete) _project.Rd3d.PropGrid.Instances.Remove(item.Prop); else item.Prop.RawNoneXml = xml.ToString(SaveOptions.DisableFormatting);
            await ObjectChanged();
        }
        catch (Exception ex) { _elementInfo!.Text = ex.Message; }
    }
    private async Task ObjectChanged()
    {
        new ProjectTextRegenerator().RegenerateRd3dText(_project);
        _project.IsModified = true; _project.ModifiedSections.UnionWith(new[] { "RD3D", "PropGrid" }); _hasDirectProjectCommit = true;
        RefreshIslandElements(); await BuildGamePreviewAsync();
    }
}
