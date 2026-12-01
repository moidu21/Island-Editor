using Anno1800IslandTool.Core.Localization;
using System.Globalization;
using System.Numerics;
using Quaternion=System.Numerics.Quaternion;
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
    private sealed record IslandElement(string Label, Float3 Position, PropGridInstanceDefinition? Prop = null, SlotObjectDefinition? Slot = null, SceneryPlacement? Pending = null, long? EffectId = null)
    { public override string ToString() => Label; }
    private readonly List<IslandElement> _islandElements = new();
    private TabItem? _elementsTab;
    private ListBox? _elementsList;
    private TextBox? _elementX, _elementZ, _elementAngle, _elementScale;
    private IslandElement? _moveOnClick;
    private CheckBox? _elementDestructible;
    private void OpenSceneryEditor(object sender,RoutedEventArgs e)
    {
        BrushToolListBox.SelectedIndex=0;
        OpenElementList(sender,e);
    }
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
            var refresh = new Button { Content = global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Actualiser la liste") }; refresh.Click += (_, _) => RefreshIslandElements(); panel.Children.Add(refresh);
            _elementsList = new ListBox { Height = 220 }; panel.Children.Add(_elementsList);
            _elementsList.SelectionChanged += (_, _) => ShowElementProperties();
            _elementInfo = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) }; panel.Children.Add(_elementInfo);
            TextBox Field(string label) { panel.Children.Add(new TextBlock { Text = TextCatalog.T(label) }); var box = new TextBox { Margin = new Thickness(0, 2, 0, 5) }; panel.Children.Add(box); return box; }
            _elementX = Field("Position X"); _elementZ = Field("Position Z"); _elementAngle = Field("Rotation (degrés)"); _elementScale = Field("Taille");
            _elementDestructible = new CheckBox {Content=UiLocalizationManager.T("Destructible en jeu"), Margin=new Thickness(0,4,0,4)};
            panel.Children.Add(_elementDestructible);
            var move=new Button {Content=UiLocalizationManager.T("Déplacer au prochain clic sur le terrain")};
            move.Click+=(_,_)=>{
                if (_elementsList.SelectedItem is not IslandElement selection || selection.Prop is null && selection.Pending is null && selection.EffectId is null)return;
                _moveOnClick=selection;
                _elementInfo.Text=TextCatalog.T("Cliquez sur le terrain pour déplacer le décor. Échap annule.");
            };
            panel.Children.Add(move);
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
        var previous=_elementsList?.SelectedItem as IslandElement;
        _islandElements.Clear();
        foreach (var slot in _project.Root.SlotObjects)
        {
            var name = MineSlotService.Catalog.FirstOrDefault(m => m.Guid == slot.ObjectGuid)?.Label;
            if(slot.ObjectGuid is "112691" or "113750")name=Anno1800IslandTool.Core.Localization.TextCatalog.T("Gisement de gaz arctique");
            name ??= DepositSlotService.IsDepositGuid(slot.ObjectGuid) ? (slot.ObjectGuid is "100417" or "101061" ? TextCatalog.T("Argile") : Anno1800IslandTool.Core.Localization.TextCatalog.T("Pétrole")) : TextCatalog.T("Ressource ") + slot.ObjectGuid;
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
        foreach(var p in _pendingScenery)
            _islandElements.Add(new(System.IO.Path.GetFileNameWithoutExtension(p.File)+TextCatalog.F($" · {p.Position.X:0.#}, {p.Position.Z:0.#} (en attente)"),p.Position,Pending:p));
        if(!string.IsNullOrWhiteSpace(_project.RawContent.GameDataText))
            foreach(var obj in NativeGameDataXml.Parse(_project.RawContent.GameDataText).Descendants("objects").Elements()
                .Where(n=>n.Element("guid")?.Value==AnimatedSceneryPlacement.WaterfallGuid))
            {
                if(!long.TryParse(obj.Element("ID")?.Value,out long id))continue;
                var p=PreviewSceneReader.Vector(obj.Element("Position")?.Value);
                _islandElements.Add(new(TextCatalog.F($"Cascade · {p.X:0.#}, {p.Z:0.#}"),new(p.X,p.Y,p.Z),EffectId:id));
            }
        var coasts = RegisteredCoasts.Read(_project.RawContent.GameDataText);
        for (int i = 0; i < coasts.Paths.Count; i++)
        { var p = coasts.Paths[i][coasts.Paths[i].Length / 2]; _islandElements.Add(new(Anno1800IslandTool.Core.Localization.TextCatalog.F($"Côte {i + 1}"), new(p.X, p.Y, p.Z))); }
        var rivers = PreviewSceneReader.Rivers(_project.RawContent.GameDataText);
        if (rivers.Length > 0) { var p = rivers[rivers.Length / 2].Position; _islandElements.Add(new(Anno1800IslandTool.Core.Localization.TextCatalog.T("Rivières — surface d’eau"), new(p.X, p.Y, p.Z))); }
        if (_elementsList is not null)
        {
            _elementsList.ItemsSource = _islandElements.ToArray();
            if(previous is not null)
                _elementsList.SelectedItem=_islandElements.FirstOrDefault(i=>SameElement(i,previous));
        }
    }
    private static bool SameElement(IslandElement a,IslandElement b) => b.Prop is not null ? ReferenceEquals(a.Prop,b.Prop)
        : b.Slot is not null ? ReferenceEquals(a.Slot,b.Slot) : b.Pending is not null ? ReferenceEquals(a.Pending,b.Pending)
        : b.EffectId.HasValue ? a.EffectId==b.EffectId : a.Label==b.Label;
    private void ShowElementProperties()
    {
        if (_elementsList?.SelectedItem is not IslandElement item) return;
        _elementX!.Text = item.Position.X.ToString(CultureInfo.InvariantCulture); _elementZ!.Text = item.Position.Z.ToString(CultureInfo.InvariantCulture);
        _elementAngle!.Text = "0"; _elementScale!.Text = "1";
        _elementDestructible!.IsEnabled=item.Prop is not null;
        _elementDestructible.IsChecked=null;
        if(item.Pending is {} staging)
        {
            _elementAngle.Text=staging.RotationDegrees.ToString("R",CultureInfo.InvariantCulture);
            _elementScale.Text=staging.Scale.ToString("R",CultureInfo.InvariantCulture);
            _elementDestructible.IsEnabled=true; _elementDestructible.IsChecked=staging.Destructible;
            _elementInfo!.Text=TextCatalog.T("Décor en attente de validation."); return;
        }
        if(item.EffectId is long id)
        {
            var obj=FindEffect(NativeGameDataXml.Parse(_project.RawContent.GameDataText!),id);
            _elementAngle.Text=(PreviewSceneReader.Number(obj.Element("Direction")?.Value)*180/MathF.PI).ToString("R",CultureInfo.InvariantCulture);
            _elementScale.Text=PreviewSceneReader.Number(obj.Element("Mesh")?.Element("Scale")?.Value,1).ToString("R",CultureInfo.InvariantCulture);
            _elementDestructible.IsEnabled=true; _elementDestructible.IsChecked=!_project.SceneryBlocking.Animated.ContainsKey(id);
            _elementInfo!.Text=TextCatalog.T("Cascade animée."); return;
        }
        if (item.Prop is not null)
        {
            var xml = XElement.Parse(item.Prop.RawNoneXml);
            var file=_project.Rd3d.PropGrid.FileNames.ElementAtOrDefault((int?)xml.Element("Index") ?? -1);
            if(file is not null) _elementDestructible.IsChecked=ProtectedScenery.Destructible(file,_previewDataRoot);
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
        RefreshIslandElements();
        IslandElement? selected = null; double best = 20 * 20;
        foreach (var item in _islandElements)
        {
            var p = item.Position;
            var screen = GpuViewport.Project(new Point3D(p.X * _project.Rd3d.GridWidth / _project.Root.MapSize, WorldHeightToSceneY(p.Y), p.Z * _project.Rd3d.GridHeight / _project.Root.MapSize));
            var d = (screen - pointer).LengthSquared;
            if (d < best) { best = d; selected = item; }
        }
        if (selected is null) return false;
        if (_elementsTab is null) OpenElementList(this, new RoutedEventArgs()); else GpuToolTabs.SelectedItem=_elementsTab;
        _elementsList!.SelectedItem = _islandElements.FirstOrDefault(i => SameElement(i,selected));
        _elementsList.ScrollIntoView(_elementsList.SelectedItem); return true;
    }
    private static XElement FindEffect(XDocument doc,long id) => doc.Descendants("objects").Elements().First(n=>
        n.Element("guid")?.Value==AnimatedSceneryPlacement.WaterfallGuid && (long?)n.Element("ID")==id);

    private (Float3 Position,float Angle,float Scale) ReadElementFields(IslandElement item,string file)
    {
        float angle=PreviewSceneReader.Number(_elementAngle!.Text,float.NaN),scale=PreviewSceneReader.Number(_elementScale!.Text,float.NaN);
        float x=PreviewSceneReader.Number(_elementX!.Text,float.NaN),z=PreviewSceneReader.Number(_elementZ!.Text,float.NaN);
        if (!float.IsFinite(angle)||!float.IsFinite(scale)||scale<.05f||scale>20) throw new ArgumentException(TextCatalog.T("Rotation ou échelle invalide (0,05 à 20)."));
        if (!float.IsFinite(x)||!float.IsFinite(z)||x<0||z<0||x>=_project.Root.MapSize||z>=_project.Root.MapSize)
            throw new ArgumentException(TextCatalog.T("La position doit être dans les limites de l’île."));
        var p=item.Position;
        if(x!=p.X || z!=p.Z)
        {
            var ground=TryVisibleTerrainPoint(new(x,0,z)) ?? throw new InvalidOperationException(TextCatalog.T("Aucun maillage à cette position."));
            if(AnimatedSceneryPlacement.Supports(file) || IsIceScenery(file))
                ground=ground with {Y=ground.Y+p.Y-(TryVisibleTerrainPoint(p)?.Y ?? p.Y)};
            p=ground;
        }
        if(SeededIslandScenery.Aquatic(file) && !SceneryIsSubmerged(p)) throw new InvalidOperationException(TextCatalog.T("Ce décor doit rester immergé."));
        return(p,angle,scale);
    }

    private async void EditSelectedProp(bool delete)
    {
        if (_previewOnly || BusyWork.IsBusy || _elementsList?.SelectedItem is not IslandElement item) return;
        if(item.Pending is {} pending)
        {
            try
            {
                int i=_pendingScenery.FindIndex(p=>ReferenceEquals(p,pending));
                if(i<0)return;
                var next=pending;
                if(!delete)
                {
                    var (point,angle,scale)=ReadElementFields(item,pending.File);
                    next=pending with {Position=point, RotationDegrees=angle, Scale=scale,Destructible=_elementDestructible!.IsChecked==true, Seeded=false};
                }
                BeginToolHistoryAction();
                if(delete)_pendingScenery.RemoveAt(i); else _pendingScenery[i]=next;
                CompleteToolHistoryAction();
                RefreshIslandElements(); await RefreshPendingSceneryAsync(); RefreshWorkspaceState();
            }
            catch(Exception ex){_elementInfo!.Text=ex.Message;}
            return;
        }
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
        if(item.EffectId is long effectId)
        {
            try
            {
                string before=_project.RawContent.GameDataText!;
                var doc=NativeGameDataXml.Parse(before);
                var obj=FindEffect(doc,effectId);
                string? oldProtection=_project.SceneryBlocking.Animated.GetValueOrDefault(effectId);
                if(delete)obj.Remove();
                else
                {
                    var asset=AnimatedSceneryPlacement.Catalog.First(a=>a.Variation==((int?)obj.Element("Variation") ?? 0));
                    var (p,angle,scale)=ReadElementFields(item,asset.File);
                    bool protect=_elementDestructible!.IsChecked!=true;
                    if(protect)
                    {
                        SceneryConstructionBlocking.ValidateArea(_project);
                        SceneryConstructionBlocking.RememberBounds(_project,asset.File,_previewDataRoot);
                    }
                    string N(float n)=>n.ToString("R",CultureInfo.InvariantCulture).Replace('.',',');
                    float yaw=angle*MathF.PI/180,oldYaw=PreviewSceneReader.Number(obj.Element("Direction")?.Value);
                    var mesh=obj.Element("Mesh")!;
                    var v=PreviewSceneReader.Numbers(mesh.Element("Orientation")?.Value);
                    var old=v.Length==4 ? new Quaternion(v[0],v[1],v[2],v[3]) : Quaternion.Identity;
                    var q=Quaternion.CreateFromAxisAngle(Vector3.UnitY,oldYaw-yaw)*old;
                    mesh.SetElementValue("Orientation",$"{N(q.X)} {N(q.Y)} {N(q.Z)} {N(q.W)}");
                    mesh.SetElementValue("Scale",N(scale)); obj.SetElementValue("Direction",N(yaw));
                    obj.SetElementValue("Position",$"{N(p.X)} {N(p.Y)} {N(p.Z)}");
                    if(protect)_project.SceneryBlocking.Animated[effectId]=asset.File;
                }
                if(delete || _elementDestructible!.IsChecked==true)_project.SceneryBlocking.Animated.Remove(effectId);
                _project.RawContent.GameDataText=NativeGameDataXml.Write(doc);
                _propUndo=null;_propUndoTarget=null;
                _resourceUndo=()=>{
                    // Restore only this object so the current blocking cells can be unwound by Apply.
                    var current=NativeGameDataXml.Parse(_project.RawContent.GameDataText!);
                    var orig=FindEffect(NativeGameDataXml.Parse(before),effectId);
                    if(delete)current.Descendants("GameObject").Elements("objects").First().Add(orig);
                    else FindEffect(current,effectId).ReplaceWith(orig);
                    _project.RawContent.GameDataText=NativeGameDataXml.Write(current);
                    if(oldProtection is null)_project.SceneryBlocking.Animated.Remove(effectId); else _project.SceneryBlocking.Animated[effectId]=oldProtection;
                };
                _project.ModifiedSections.Add("GameData"); await ObjectChanged();
            }
            catch(Exception ex){_elementInfo!.Text=ex.Message;}
            return;
        }
        if (item.Prop is null) return;
        string beforeProp=item.Prop.RawNoneXml;
        int previousIndex=_project.Rd3d.PropGrid.Instances.IndexOf(item.Prop);
        try
        {
            var xml = XElement.Parse(item.Prop.RawNoneXml);
            if (!delete)
            {
                var grid=_project.Rd3d.PropGrid;
                var file=grid.FileNames[(int)xml.Element("Index")!];
                var original=ProtectedScenery.PreviewResource(file);
                var (p,angle,scale)=ReadElementFields(item,original);
                bool moved=p!=item.Position;
                string N(float v) => v.ToString("R", CultureInfo.InvariantCulture).Replace('.', ',');
                if(moved) xml.SetElementValue("Position", $"{N(p.X)} {N(p.Y)} {N(p.Z)}");
                var oldScale=PreviewSceneReader.Vector(xml.Element("Scale")?.Value,Vector3.One);
                if(MathF.Abs(scale-oldScale.X)>.00051f)
                {
                    var changed=oldScale.X!=0 ? oldScale*(scale/oldScale.X) : new Vector3(scale);
                    xml.SetElementValue("Scale",$"{N(changed.X)} {N(changed.Y)} {N(changed.Z)}");
                }
                var rotation=PreviewSceneReader.Numbers(xml.Element("Rotation")?.Value);
                var q=rotation.Length==4 ? new Quaternion(rotation[0],rotation[1],rotation[2],rotation[3]) : Quaternion.Identity;
                float delta=angle-360*MathF.Atan2(q.Y,q.W)/MathF.PI;
                if(MathF.Abs(delta)>.00051f)
                {
                    var next=Quaternion.CreateFromAxisAngle(Vector3.UnitY,delta*MathF.PI/180)*q;
                    xml.SetElementValue("Rotation",$"{N(next.X)} {N(next.Y)} {N(next.Z)} {N(next.W)}");
                }
                if (_elementDestructible!.IsChecked is bool value &&
                    (ProtectedScenery.IsSeeded(file) || ProtectedScenery.Destructible(file,_previewDataRoot)!=value))
                {
                    if(!value) SceneryConstructionBlocking.ValidateArea(_project);
                    var prepared=ProtectedScenery.Prepare(_project,new(original,p,angle,scale,value),
                        _previewDataRoot ?? throw new InvalidOperationException(TextCatalog.T("Chargez les ressources du jeu.")),_project.GeneratedBinaryFileReplacements);
                    int index=grid.FileNames.FindIndex(f=>string.Equals(f,prepared,StringComparison.OrdinalIgnoreCase));
                    if(index<0) { index=grid.FileNames.Count;grid.FileNames.Add(prepared); }
                    xml.SetElementValue("Index",index);
                }
            }
            _resourceUndo = null;
            _propUndoTarget = item.Prop; _propUndo = item.Prop.RawNoneXml; _propUndoIndex = _project.Rd3d.PropGrid.Instances.IndexOf(item.Prop);
            if (delete) _project.Rd3d.PropGrid.Instances.Remove(item.Prop); else item.Prop.RawNoneXml = xml.ToString(SaveOptions.DisableFormatting);
            await ObjectChanged();
        }
        catch (Exception ex)
        {
            if(item.Prop.RawNoneXml==beforeProp && _project.Rd3d.PropGrid.Instances.Contains(item.Prop)) { _elementInfo!.Text=ex.Message;return; }
            item.Prop.RawNoneXml=beforeProp;
            if(previousIndex>=0 && !_project.Rd3d.PropGrid.Instances.Contains(item.Prop))
                _project.Rd3d.PropGrid.Instances.Insert(previousIndex,item.Prop);
            SceneryConstructionBlocking.Apply(_project);
            new ProjectTextRegenerator().RegeneratePropGridText(_project);
            _elementInfo!.Text=ex.Message;
        }
    }
    private async Task ObjectChanged()
    {
        SceneryConstructionBlocking.Apply(_project);
        new ProjectTextRegenerator().RegeneratePropGridText(_project);
        _project.IsModified = true; _project.ModifiedSections.UnionWith(new[] { "RD3D", "PropGrid" }); _hasDirectProjectCommit = true;
        RefreshIslandElements(); await BuildGamePreviewAsync();
    }
}
