using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Anno1800IslandTool.UI;

public partial class Terrain3DGpuWindow
{
    private DispatcherTimer? _workStateTimer;
    private bool _workspacePreferencesLoaded;

    private void InitializeWorkspaceChrome()
    {
        Loaded += (_, _) =>
        {
            if (_workspacePreferencesLoaded) return;
            _workspacePreferencesLoaded = true;
            var debug = Environment.GetCommandLineArgs().Any(a => string.Equals(a, "-debug", StringComparison.OrdinalIgnoreCase));
            RebuildMeshDebugButton.Visibility = RepairPagesDebugButton.Visibility = debug ? Visibility.Visible : Visibility.Collapsed;
            var prefs = WorkspacePreferences.Current;
            InspectorColumn.Width = new GridLength(WorkspacePreferences.ClampWidth(prefs.TerrainWidth, 350));
            GamePreviewQuality.SelectedIndex = Math.Clamp(prefs.Quality, 0, 2);
            GamePreviewWater.IsChecked = prefs.Ocean;
            PreviewEconomyCheck.IsChecked = prefs.Economy;
            PreviewWaterAnimationCheck.IsChecked = prefs.AnimateWater;
            PreviewSceneryCheck.IsChecked = prefs.Scenery;
            PreviewRiversCheck.IsChecked = prefs.Rivers;
            PreviewGuidesCheck.IsChecked = prefs.Guides;
            UndoButton.Visibility = RedoButton.Visibility = ToolbarValidate.Visibility = _previewOnly ? Visibility.Collapsed : Visibility.Visible;
            _workStateTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
            _workStateTimer.Tick += (_, _) => RefreshWorkspaceState();
            _workStateTimer.Start();
            RefreshWorkspaceState();
            RefreshDirectTools();
            if (Anno1800IslandTool.Pipeline.Services.RdaGameResources.ActiveDataRoot is not null && !_previewOnly)
                _ = RefreshSceneryCatalogAsync();
        };
    }

    private void SaveWorkspacePreferences()
    {
        _workStateTimer?.Stop();
        if (!_workspacePreferencesLoaded) return;
        var prefs = WorkspacePreferences.Current;
        prefs.TerrainWidth = _expandedView ? _inspectorBeforeExpand : InspectorColumn.ActualWidth;
        prefs.Quality = GamePreviewQuality.SelectedIndex;
        prefs.Ocean = GamePreviewWater.IsChecked == true;
        prefs.Economy = PreviewEconomyCheck.IsChecked == true;
        prefs.AnimateWater = PreviewWaterAnimationCheck.IsChecked == true;
        prefs.Scenery = PreviewSceneryCheck.IsChecked == true;
        prefs.Rivers = PreviewRiversCheck.IsChecked == true;
        prefs.Guides = PreviewGuidesCheck.IsChecked == true;
        prefs.Save();
    }

    private bool _showEditingGuides = true;
    private bool _usingPreviewGuides;

    private void SyncGuideControls(bool preview)
    {
        if (preview && !_usingPreviewGuides) _showEditingGuides = LayerGuides.IsChecked == true;
        if (preview || _usingPreviewGuides)
        {
            _usingPreviewGuides = preview;
            LayerGuides.IsChecked = preview ? PreviewGuidesCheck.IsChecked : _showEditingGuides;
        }
    }

    private void QuickLayersChanged(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(sender, LayerGuides) && _usingPreviewGuides && PreviewGuidesCheck.IsChecked != LayerGuides.IsChecked)
        {
            PreviewGuidesCheck.IsChecked = LayerGuides.IsChecked;
            return;
        }
        ApplyQuickLayers();
    }
    private void ApplyQuickLayers()
    {
        RequestViewportRefresh();
        if (LayerTrees is null || LayerDecor is null || LayerResources is null || LayerGuides is null || PreviewSceneryGroup is null) return;
        foreach (var model in PreviewSceneryGroup.Children)
            model.Visibility = ((model.Tag as string) switch { "trees" => LayerTrees.IsChecked, "resources" => LayerResources.IsChecked, _ => LayerDecor.IsChecked }) == true ? Visibility.Visible : Visibility.Collapsed;
        PendingSceneryGroup.Visibility = LayerDecor.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        TreePreviewModel.Visibility = LayerTrees.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        MinePreviewModel.Visibility = LayerResources.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        var guides = LayerGuides.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ExistingMinePreviewModel.Visibility = LayerResources.IsChecked == true ? guides : Visibility.Collapsed;
        MaximumAreaModel.Visibility = FootprintPreviewModel.Visibility = guides;
        RegisteredCoastsModel.Visibility = AnimatedSceneryMarkers.Visibility = guides;
    }

    private bool _expandedView;
    private double _inspectorBeforeExpand;
    private void ToggleExpandedView(object sender, RoutedEventArgs e)
    {
        _expandedView = !_expandedView;
        if (_expandedView) _inspectorBeforeExpand = InspectorColumn.ActualWidth;
        InspectorColumn.MinWidth = _expandedView ? 0 : 310;
        InspectorColumn.Width = new GridLength(_expandedView ? 0 : _inspectorBeforeExpand);
        EditorControlsPanel.Visibility = TerrainInspectorSplitter.Visibility = _expandedView ? Visibility.Collapsed : Visibility.Visible;
        if (sender is Button button) button.Content = _expandedView ? "⛶ Afficher les outils" : Anno1800IslandTool.Core.Localization.TextCatalog.T("⛶ Vue étendue");
    }

    private void DirectTool_Click(object sender, RoutedEventArgs e)
    {
        if (BusyWork.IsBusy || _isValidatingTerrain) return;
        if (sender is Button { Tag: string tag } && int.TryParse(tag, out var index))
        {
            if (BrushToolListBox.SelectedIndex == index)
                BrushToolListBox.SelectedIndex = 0;
            else BrushToolListBox.SelectedIndex = index;
        }
    }

    private bool _selectingToolCategory;
    private void ToolCategories_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_initializing && !_selectingToolCategory && ReferenceEquals(e.OriginalSource, ToolCategories) && BrushToolListBox is not null)
            BrushToolListBox.SelectedIndex = 0;
    }

    private void RefreshDirectTools()
    {
        if (ToolCategories is null) return;
        int index = BrushToolListBox.SelectedIndex;
        foreach (var tab in ToolCategories.Items.OfType<TabItem>())
        {
            if (tab.Content is not WrapPanel panel) continue;
            foreach (var button in panel.Children.OfType<Button>())
            {
                bool active = string.Equals(button.Tag?.ToString(), index.ToString(), StringComparison.Ordinal);
                button.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
                button.Background = active ? new SolidColorBrush(Color.FromRgb(188, 226, 208)) : SystemColors.ControlBrush;
                if (active)
                {
                    _selectingToolCategory = true;
                    try { ToolCategories.SelectedItem = tab; }
                    finally { _selectingToolCategory = false; }
                }
            }
        }
    }

    private void RefreshWorkspaceState()
    {
        if (!IsVisible) return;
        bool pending = _originalRaw1.Count > 0 || _footprintDirty || _pendingFineTerrainStamps.Count > 0 ||
            _pendingTreeInstances.Count > 0 || _pendingRiverPoints.Count > 0 || _pendingRiverSlotClicks.Count > 0 ||
            _pendingMines.Count > 0 || _pendingDeposits.Count > 0 || _pendingScenery.Count > 0 || _mineEntrance is not null ||
            _hasBeachStartPoint;
        WorkStateText.Text = _previewOnly ? Anno1800IslandTool.Core.Localization.TextCatalog.T("Aperçu du projet — les réglages de vue ne modifient pas l’île.") :
            _isValidatingTerrain ? Anno1800IslandTool.Core.Localization.TextCatalog.T("Validation du terrain en cours…") :
            pending ? Anno1800IslandTool.Core.Localization.TextCatalog.T("Retouches / aperçu en attente — appliquez l’outil, puis validez le terrain. Le ZIP reste à enregistrer.") :
            _hasDirectProjectCommit ? Anno1800IslandTool.Core.Localization.TextCatalog.T("Modifications appliquées au projet — enregistrez le ZIP pour les conserver sur disque.") :
            Anno1800IslandTool.Core.Localization.TextCatalog.T("Aucun aperçu en attente. Enregistrer ZIP conserve le projet sur disque.");
        // These controls now live outside the inspector disabled by long terrain operations.
        ToolbarValidate.IsEnabled = !BusyWork.IsBusy && !_isValidatingTerrain;
        UndoButton.IsEnabled = !BusyWork.IsBusy && !_isValidatingTerrain && _undoHistory.Count > 0;
        RedoButton.IsEnabled = !BusyWork.IsBusy && !_isValidatingTerrain && _redoHistory.Count > 0;
    }
}
