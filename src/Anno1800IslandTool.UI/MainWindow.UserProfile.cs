using System.Windows;
using Anno1800IslandTool.Pipeline.Services;
namespace Anno1800IslandTool.UI;
public partial class MainWindow
{
    private void ProfileLanguageChanged(object sender, EventArgs e) => RefreshUserProfileLabel();
    private bool updatingRecoveryPreference;
    private void RefreshUserProfileLabel()
    {
        GameFolderButton.Content = UserProfile.L("Dossier du jeu…", "Game folder…", "Spielordner…");
        GameFolderButton.ToolTip = RdaGameResources.SavedGameFolder();
        UserProfileButton.Content = UserProfile.L("Utilisateur : ", "User: ", "Benutzer: ") + UserProfile.Name;
        AutomaticRecoveryLabel.Text = UserProfile.L("Copie de récupération automatique", "Automatic recovery copy", "Automatische Wiederherstellungskopie");
        updatingRecoveryPreference = true;
        try { AutomaticRecoveryCheckBox.IsChecked = UserProfile.RecoveryEnabled; }
        finally { updatingRecoveryPreference = false; }
    }
    private void AutomaticRecoveryChanged(object sender, RoutedEventArgs e)
    {
        if (updatingRecoveryPreference || !IsLoaded) return;
        try
        {
            UserProfile.SaveRecoveryPreference(AutomaticRecoveryCheckBox.IsChecked == true);
            if (UserProfile.RecoveryEnabled) { recoveryTimer?.Start(); ScheduleRecovery(); }
            else { recoveryTimer?.Stop(); pendingRecovery?.Stop(); }
        }
        catch (Exception ex)
        {
            RefreshUserProfileLabel();
            MessageBox.Show(this, ex.Message, UiLocalizationManager.T("Préférences"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
    private void ApplyUserProfile()
    {
        if (_currentProject is not null && !string.IsNullOrWhiteSpace(UserProfile.Name))
            IslandAuthor.Apply(_currentProject, UserProfile.Name);
    }
    private void ChangeGameFolder_Click(object sender, RoutedEventArgs e)
    {
        if (BusyWork.IsBusy || workspaceNavigating) return;
        new GameSetupWindow(true) { Owner = this }.ShowDialog();
        RefreshUserProfileLabel();
    }
    private void ChangeUserProfile_Click(object sender, RoutedEventArgs e)
    {
        if (BusyWork.IsBusy || workspaceNavigating) return;
        var dialog = new UserProfileWindow { Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        if (dialog.ShowDialog() != true) return;
        RefreshUserProfileLabel();
        ApplyUserProfile();
        RefreshProjectDisplay();
    }
}
