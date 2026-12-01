using System.Windows;
using System.Windows.Controls;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Validation;

namespace Anno1800IslandTool.UI;
public sealed class ExportCheckView : WorkspaceView
{
    public ExportCheckView(IslandProject project, Action export)
    {
        Title = Anno1800IslandTool.Core.Localization.TextCatalog.T("Vérification avant export");
        var root = new DockPanel { Margin = new Thickness(20) };
        var heading = new TextBlock { Text = global::Anno1800IslandTool.Core.Localization.TextCatalog.F($"{project.ValidationReport.ErrorCount} erreur(s), {project.ValidationReport.WarningCount} avertissement(s)."), FontSize = 20, Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(heading, Dock.Top); root.Children.Add(heading);
        var actions = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(actions, Dock.Bottom); root.Children.Add(actions);
        var list = new ListBox { ItemsSource = project.ValidationReport.Messages.OrderByDescending(m => m.Severity).ToArray(), Margin = new Thickness(0, 8, 0, 8) }; root.Children.Add(list);
        var see = new Button { Content = global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Voir la zone"), IsEnabled = false, Margin = new Thickness(5), Padding = new Thickness(12, 6, 12, 6) }; actions.Children.Add(see);
        list.SelectionChanged += (_, _) => see.IsEnabled = list.SelectedItem is ValidationMessage message && project.MeshPages.Values.Any(p => p.OriginalRelativePath == message.RelatedFile);
        see.Click += (_, _) =>
        {
            if (list.SelectedItem is not ValidationMessage message) return;
            var page = project.MeshPages.Values.FirstOrDefault(p => p.OriginalRelativePath == message.RelatedFile);
            if (page is null) return;
            var view = new Terrain3DGpuWindow(project, page.Key.Lod, previewMaterialMap: project.Rd3d.MaterialMap); view.Loaded += (_, _) => view.FocusTerrainPage(page); view.Show();
        };
        var proceed = new Button { Content = global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Continuer vers l’export"), IsEnabled = !project.ValidationReport.HasErrors, Margin = new Thickness(5), Padding = new Thickness(12, 6, 12, 6) };
        proceed.Click += (_, _) => { Close(); export(); }; actions.Children.Add(proceed);
        actions.Children.Add(new TextBlock { Text = global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Les erreurs bloquent l’export. Les avertissements restent consultables ici."), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10) });
        Content = root;
    }
}
