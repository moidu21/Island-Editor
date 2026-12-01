using Anno1800IslandTool.Core.Localization;
using System.Windows;
using System.Windows.Controls;

namespace Anno1800IslandTool.UI;

public partial class MainWindow
{
    internal void SetWorkspaceBusy(bool busy, bool recovery = false)
    {
        WorkspaceBusyOverlay.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        WorkspaceBusyTitle.Text = recovery ? UserProfile.L("Copie de récupération en cours", "Saving recovery copy", "Wiederherstellungskopie wird gespeichert") : UiLocalizationManager.T("Travail en cours");
    }
    private readonly List<WorkspaceView> workspaceViews = new();
    private bool workspaceNavigating;
    private bool workspaceCloseApproved;
    internal bool IsExitingWithoutSaving { get; private set; }
    private void WorkspaceClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (workspaceCloseApproved) return;
        e.Cancel = true;
        if (BusyWork.IsBusy || workspaceNavigating) return;
        if (new QuitConfirmationWindow { Owner=this }.ShowDialog()!=true) return;
        workspaceNavigating=true;
        try
        {
            if (!CloseWorkspaceWithoutSaving()) return;
            workspaceCloseApproved=true;
            Dispatcher.BeginInvoke(new Action(Close));
        }
        catch(Exception ex) { MessageBox.Show(this,ex.Message, TextCatalog.T("Fermeture"),MessageBoxButton.OK,MessageBoxImage.Error); }
        finally {workspaceNavigating=false;}
    }
    internal bool CloseWorkspaceWithoutSaving()
    {
        IsExitingWithoutSaving = true;
        bool closed = false;
        try
        {
            // Exiting discards edits: navigation commits and recovery exports must not run.
            foreach (var view in System.Linq.Enumerable.Reverse(workspaceViews.ToArray()))
            {
                view.Close();
                if (!view.IsClosed) return false;
            }
            recoveryTimer?.Stop();
            pendingRecovery?.Stop();
            closed = true;
            return true;
        }
        finally { if (!closed) IsExitingWithoutSaving = false; }
    }
    private object? workspaceStatusProject;
    private void UpdateWorkspaceNavigation()
    {
        if (!ReferenceEquals(workspaceStatusProject, _currentProject))
        {
            workspaceStatusProject = _currentProject;
            WorkspaceSaveState.Text = Anno1800IslandTool.Core.Localization.TextCatalog.T("Aucun ZIP enregistré dans cette session pour cette île");
            WorkspaceSaveState.ToolTip = null;
            if(_currentProject?.RandomIsland.SourceModArchive is string modZip){
                WorkspaceSaveState.Text=UserProfile.L("Mod ZIP chargé : ","Loaded mod ZIP: ","Geladenes Mod-ZIP: ")+System.IO.Path.GetFileName(modZip);
                if(_currentProject.RandomIsland.SourceModRegions.Count>0)WorkspaceSaveState.Text+=" · "+string.Join(", ",_currentProject.RandomIsland.SourceModRegions);
                WorkspaceSaveState.ToolTip=modZip;
            }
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
            if(!IsExitingWithoutSaving && workspaceViews.LastOrDefault() is { } previous){previous.Visibility=Visibility.Visible;WorkspaceHeading.Text=previous.Title;}
            WorkspaceBack.Visibility=workspaceViews.Count>1?Visibility.Visible:Visibility.Collapsed;
            if(workspaceViews.Count==0)WorkspaceHeading.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Choisissez un espace à gauche");
            if (!workspaceNavigating && !IsExitingWithoutSaving) RefreshProjectDisplay();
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
        catch(Exception ex) { MessageBox.Show(this,ex.Message,Anno1800IslandTool.Core.Localization.TextCatalog.T("Changement d’espace"),MessageBoxButton.OK,MessageBoxImage.Error); }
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
        ExportCompiledIsland_Click(s, e);
    });
}
