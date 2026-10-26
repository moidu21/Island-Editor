using System.Windows;
using System.Windows.Controls;

namespace Anno1800IslandTool.UI;

public partial class MainWindow
{
    internal void SetWorkspaceBusy(bool busy) => WorkspaceBusyOverlay.Visibility=busy?Visibility.Visible:Visibility.Collapsed;
    private readonly List<WorkspaceView> workspaceViews = new();
    private bool workspaceNavigating;
    private bool workspaceCloseApproved;
    private async void WorkspaceClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (workspaceCloseApproved) return;
        e.Cancel = true;
        if (BusyWork.IsBusy || workspaceNavigating) return;
        if (new QuitConfirmationWindow { Owner=this }.ShowDialog()!=true) return;
        workspaceNavigating=true;
        try
        {
            if (!await LeaveWorkspaceAsync()) return;
            workspaceCloseApproved=true;
            Dispatcher.BeginInvoke(new Action(Close));
        }
        catch(Exception ex) { MessageBox.Show(this,ex.Message,"Fermeture",MessageBoxButton.OK,MessageBoxImage.Error); }
        finally {workspaceNavigating=false;}
    }
    private object? workspaceStatusProject;
    private void UpdateWorkspaceNavigation()
    {
        if (!ReferenceEquals(workspaceStatusProject, _currentProject))
        {
            workspaceStatusProject = _currentProject;
            WorkspaceSaveState.Text = Anno1800IslandTool.Core.Localization.TextCatalog.T("Aucun ZIP enregistré dans cette session pour cette île");
            WorkspaceSaveState.ToolTip = null;
        }
        foreach(var button in WorkspaceNavigation.Children.OfType<Button>())
        {
            button.IsEnabled=_currentProject is not null;
            button.Background=new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString((string)button.Tag==workspaceSection?"#416B83":"#233649"));
        }
        WorkspaceSaveButton.IsEnabled=WorkspaceExportButton.IsEnabled=_currentProject is not null;
        if(_currentProject is not null && workspaceViews.Count==0 && workspaceSection!="properties")
        {
            WorkspaceWelcome.Visibility=Visibility.Visible;
            WorkspaceHeading.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Île chargée — choisissez un outil");
            WorkspaceWelcomeTitle.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Votre île est prête à être éditée.");
            WorkspaceWelcomeHelp.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Terrain et objets : relief, côtes, rivières, arbres et ressources. Matériaux : peinture et textures. Carte 2D : placement précis. Enregistrez votre travail en ZIP avant de quitter.");
        }
    }

    private string workspaceSection="";

    internal void ShowWorkspaceView(WorkspaceView view)
    {
        if(workspaceViews.Contains(view))return;
        view.Owner=this;
        workspaceViews.Add(view);
        view.Closed+=(_,_)=>
        {
            workspaceViews.Remove(view);
            WorkspaceContent.Children.Remove(view);
            if(workspaceViews.LastOrDefault() is { } previous){previous.Visibility=Visibility.Visible;WorkspaceHeading.Text=previous.Title;}
            WorkspaceBack.Visibility=workspaceViews.Count>1?Visibility.Visible:Visibility.Collapsed;
            if(workspaceViews.Count==0)WorkspaceHeading.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Choisissez un espace à gauche");
            if (!workspaceNavigating) RefreshProjectDisplay();
        };
        PropertiesPage.Visibility=Visibility.Collapsed;
        WorkspaceSurface.Visibility=Visibility.Visible;
        WorkspaceWelcome.Visibility=Visibility.Collapsed;
        foreach(var old in workspaceViews.Where(v=>v!=view))old.Visibility=Visibility.Collapsed;
        WorkspaceContent.Children.Add(view);
        WorkspaceHeading.Text=view.Title;
        WorkspaceBack.Visibility=workspaceViews.Count>1?Visibility.Visible:Visibility.Collapsed;
        UpdateWorkspaceNavigation();
    }
    private async Task<bool> LeaveWorkspaceAsync()
    {
        if(BusyWork.IsBusy)return false;
        foreach(var view in System.Linq.Enumerable.Reverse(workspaceViews.ToArray()))
        {
            if(!view.IsClosed && !await view.CommitForNavigationAsync())return false;
            view.Close();
            if(!view.IsClosed)return false;
        }
        RefreshProjectDisplay();
        ScheduleRecovery();
        return true;
    }
    private async void WorkspaceNavigate(object sender,RoutedEventArgs e)
    {
        if(workspaceNavigating || _currentProject is null)return;
        string target=(string)((Button)sender).Tag;
        if(target==workspaceSection && workspaceViews.Count>0)return;
        workspaceNavigating=true;
        try
        {
            if(!await LeaveWorkspaceAsync())return;
            workspaceSection=target;
            UpdateWorkspaceNavigation();
            PropertiesPage.Visibility=target=="properties"?Visibility.Visible:Visibility.Collapsed;
            WorkspaceSurface.Visibility=target=="properties"?Visibility.Collapsed:Visibility.Visible;
            switch(target)
            {
                case "terrain":OpenTerrain3DWindowButton_Click(sender,e);break;
                case "materials":OpenMaterialMapWindowButton_Click(sender,e);break;
                case "map":OpenMap2DWindowButton_Click(sender,e);break;
            }
        }
        catch(Exception ex) { MessageBox.Show(this,ex.Message,"Changement d’espace",MessageBoxButton.OK,MessageBoxImage.Error); }
        finally {workspaceNavigating=false;}
    }
    private async void WorkspaceBack_Click(object sender,RoutedEventArgs e)
    {
        if(workspaceNavigating || BusyWork.IsBusy || workspaceViews.Count<2)return;
        workspaceNavigating=true;
        try
        {
            var view=workspaceViews[^1];
            if(await view.CommitForNavigationAsync())view.Close();
        }
        catch(Exception ex) { MessageBox.Show(this,ex.Message,Anno1800IslandTool.Core.Localization.TextCatalog.T("Retour à l’outil"),MessageBoxButton.OK,MessageBoxImage.Error); }
        finally {workspaceNavigating=false;}
    }
    private async Task WorkspaceAction(Action action)
    {
        if(workspaceNavigating || BusyWork.IsBusy)return;
        workspaceNavigating=true;
        try { if(await LeaveWorkspaceAsync()) {workspaceSection="";action();} }
        catch(Exception ex) { MessageBox.Show(this,ex.Message,Anno1800IslandTool.Core.Localization.TextCatalog.T("Projet"),MessageBoxButton.OK,MessageBoxImage.Error); }
        finally {workspaceNavigating=false;}
    }
    private async void WorkspaceOpenGame(object s,RoutedEventArgs e)=>await WorkspaceAction(()=>OpenGameIsland_Click(s,e));
    private async void WorkspaceOpenZip(object s,RoutedEventArgs e)=>await WorkspaceAction(()=>OpenArchiveButton_Click(s,e));
    private async void WorkspaceSave(object s,RoutedEventArgs e)=>await WorkspaceAction(()=>ExportArchiveButton_Click(s,e));
    private async void WorkspaceExport(object s,RoutedEventArgs e)=>await WorkspaceAction(() =>
    {
        if (_currentProject is null) return;
        _currentProject.ValidationReport = BusyWork.Run(this, () => _validator.Validate(_currentProject));
        new ExportCheckView(_currentProject, () => ExportCompiledIsland_Click(s, e)).Show();
    });
}
