using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using Anno1800IslandTool.Pipeline.Services;
using HelixToolkit;
using HelixToolkit.SharpDX;

namespace Anno1800IslandTool.UI;
public partial class Terrain3DGpuWindow
{
    private ComboBox? _existingRiverSelector;
    private CheckBox? _showExistingRivers;
    private sealed record ExistingRiverChoice(string Label, GeneratedRiverService.ExistingRiver? River)
    { public override string ToString() => Label; }
    private void InitializeExistingRiverUi()
    {
        if (RiverSettingsExpander.Content is not StackPanel panel) return;
        RiverSettingsExpander.Header = UserProfile.L("Rivières", "Rivers", "Flüsse");
        _existingRiverSelector = new ComboBox { Margin = new Thickness(0, 5, 0, 5) };
        _showExistingRivers = new CheckBox { Content = UserProfile.L("Afficher le tracé des rivières existantes", "Show existing river paths", "Vorhandene Flussverläufe anzeigen"), Margin = new Thickness(0, 5, 0, 5) };
        panel.Children.Insert(0, _showExistingRivers);
        panel.Children.Insert(0, _existingRiverSelector);
        ReloadExistingRiverChoices();
        _existingRiverSelector.SelectionChanged += (_, _) =>
        {
            // Keep an unfinished new river intact when switching to existing rivers.
            bool existing = _existingRiverSelector.SelectedIndex > 0;
            ManualRiverSlotModeCheckBox.IsChecked = existing;
            ManualRiverSlotModeCheckBox.IsEnabled = !existing;
            ApplyRiverButton.IsEnabled = !existing;
            RiverWidthTextBox.IsEnabled = !existing;
            RiverDepthTextBox.IsEnabled = !existing;
            RiverIrrigationRadiusTextBox.IsEnabled = !existing;
            if (existing) _showExistingRivers.IsChecked = true;
            RiverSlotHelpTextBlock.Text = existing
                ? UserProfile.L("Cliquez près de la rivière sélectionnée : le côté du clic choisit la berge. L’accroche est enregistrée immédiatement.", "Click near the selected river: the click side chooses the bank. The anchor is saved immediately.", "Neben den gewählten Fluss klicken: Die Klickseite bestimmt das Ufer. Der Anschlusspunkt wird sofort gespeichert.")
                : UiLocalizationManager.T("Cliquez près du tracé, uniquement aux endroits où vous souhaitez une accroche.");
            RefreshRiverPreview();
        };
        _showExistingRivers.Checked += (_, _) => RefreshRiverPreview();
        _showExistingRivers.Unchecked += (_, _) => RefreshRiverPreview();
    }
    private void ReloadExistingRiverChoices()
    {
        if (_existingRiverSelector is null) return;
        var choices = new List<ExistingRiverChoice> { new(UserProfile.L("Nouvelle rivière", "New river", "Neuer Fluss"), null) };
        choices.AddRange(GeneratedRiverService.ReadExistingRivers(_project).Select((r, i) =>
            new ExistingRiverChoice(UserProfile.L("Rivière", "River", "Fluss") + $" {i + 1} · {r.Id}", r)));
        _existingRiverSelector.ItemsSource = choices;
        _existingRiverSelector.SelectedIndex = 0;
    }
    private GpuRiverPoint[] ExistingRiverPoints(GeneratedRiverService.ExistingRiver river)
    {
        double size = Math.Max(1, _project.Root.MapSize);
        double width = _project.Rd3d.GridWidth > 0 ? _project.Rd3d.GridWidth : size * 32;
        double height = _project.Rd3d.GridHeight > 0 ? _project.Rd3d.GridHeight : size * 32;
        return river.Points.Select(p => new GpuRiverPoint(p.X / size * width, p.Z / size * height, p.Height)).ToArray();
    }
    private void AppendExistingRiverTraces(Vector3Collection positions, IntCollection indices)
    {
        if (_showExistingRivers?.IsChecked != true) return;
        var selected = (_existingRiverSelector?.SelectedItem as ExistingRiverChoice)?.River;
        var rivers = selected is null ? GeneratedRiverService.ReadExistingRivers(_project) : new[] { selected };
        foreach (var river in rivers)
        {
            var points = ExistingRiverPoints(river);
            for (int i = 1; i < points.Length; i++)
            {
                Vector3 At(GpuRiverPoint p) => new((float)p.X, WorldHeightToSceneY(p.WorldHeight) + 3, (float)p.Z);
                AddPreviewSegment(positions, indices, At(points[i - 1]), At(points[i]));
            }
        }
        foreach (var slot in _project.Root.SlotObjects.Where(s => s.ObjectGuid == "117741"))
        {
            double size = Math.Max(1, _project.Root.MapSize);
            float x = (float)(slot.Position.X / size * (_project.Rd3d.GridWidth > 0 ? _project.Rd3d.GridWidth : size * 32));
            float z = (float)(slot.Position.Z / size * (_project.Rd3d.GridHeight > 0 ? _project.Rd3d.GridHeight : size * 32));
            var p = new Vector3(x, WorldHeightToSceneY(slot.Position.Y) + 4, z);
            AddPreviewSegment(positions, indices, p - new Vector3(24,0,0), p + new Vector3(24,0,0));
            AddPreviewSegment(positions, indices, p - new Vector3(0,0,24), p + new Vector3(0,0,24));
        }
    }
    private void AddExistingRiverAnchor(GeneratedRiverService.ExistingRiver river, Vector3 click)
    {
        var savedClicks = _pendingRiverSlotClicks.ToArray();
        var savedWidth = RiverWidthTextBox.Text;
        try
        {
            RiverWidthTextBox.Text = river.Width.ToString(System.Globalization.CultureInfo.InvariantCulture);
            _pendingRiverSlotClicks.Clear(); _pendingRiverSlotClicks.Add(click);
            var slots = BuildManualRiverSlots(ExistingRiverPoints(river), river.Width);
            if (slots.Count == 0) { StatusTextBlock.Text = UiLocalizationManager.T("Cliquez plus près du tracé de la rivière."); return; }
            double size = Math.Max(1, _project.Root.MapSize);
            double width = _project.Rd3d.GridWidth > 0 ? _project.Rd3d.GridWidth : size * 32;
            double height = _project.Rd3d.GridHeight > 0 ? _project.Rd3d.GridHeight : size * 32;
            GeneratedRiverPoint Convert(GpuRiverPoint p) => new((float)(p.X / width * size), (float)p.WorldHeight, (float)(p.Z / height * size));
            _materialSetEditor.AddExistingRiverSlot(_project, river.Id, new(Convert(slots[0].RiverPoint), Convert(slots[0].WorkAreaPoint)));
            ResourcePlacementCommitted();
            StatusTextBlock.Text = UserProfile.L("Accroche enregistrée sur la rivière. Enregistrer ZIP conserve le résultat.", "River anchor saved. Save ZIP to keep the result.", "Flussanschluss gespeichert. Zum Behalten ZIP speichern.");
        }
        catch (Exception ex) { StatusTextBlock.Text = ex.Message; }
        finally
        {
            RiverWidthTextBox.Text = savedWidth;
            _pendingRiverSlotClicks.Clear(); _pendingRiverSlotClicks.AddRange(savedClicks);
            RefreshRiverPreview();
        }
    }
}
