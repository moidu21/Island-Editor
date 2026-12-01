using System.IO;
using System.Windows;
using System.Windows.Threading;
using Anno1800IslandTool.Pipeline.Export;
using Anno1800IslandTool.Pipeline.Import;

namespace Anno1800IslandTool.UI;
public partial class MainWindow
{
    private readonly string recoveryDirectory = Path.Combine(AppContext.BaseDirectory, "Recovery");
    private DispatcherTimer? recoveryTimer;
    private bool savingRecovery;
    private readonly RecoveryCheckpoint recoveryCheckpoint = new();
    private readonly RecoveryCheckpoint recoveryAttempt = new();
    private void InitializeRecovery()
    {
        Loaded += (_, _) =>
        {
            var archive = Path.Combine(recoveryDirectory, "latest.zip");
            var marker = Path.Combine(recoveryDirectory, "session-open");
            try
            {
                Directory.CreateDirectory(recoveryDirectory);
                if (File.Exists(marker) && File.Exists(archive) && MessageBox.Show(this,
                    Anno1800IslandTool.Core.Localization.TextCatalog.F($"La session précédente n’a pas été fermée normalement. Récupérer la copie du {File.GetLastWriteTime(archive):dd/MM à HH:mm} ?\nCette copie contient les dernières modifications appliquées ; les aperçus non validés peuvent manquer."),
                    Anno1800IslandTool.Core.Localization.TextCatalog.T("Récupération du projet"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    _currentProject = BusyWork.Run(this, () => _importer.Import(archive, new ImportOptions { ReadPagePayloads = true }));
                    RefreshProjectDisplay();
                }
                File.WriteAllText(marker, DateTime.UtcNow.ToString("O"));
            }
            catch (Exception ex) { WorkspaceSaveState.Text = Anno1800IslandTool.Core.Localization.TextCatalog.T("Récupération indisponible : ") + ex.Message; }
            recoveryTimer = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMinutes(3) };
            recoveryTimer.Tick += (_, _) => { if (workspaceViews.Count == 0) SaveRecovery(); };
            if (UserProfile.RecoveryEnabled) recoveryTimer.Start();
        };
        Closed += (_, _) =>
        {
            recoveryTimer?.Stop();
            pendingRecovery?.Stop();
            try { File.Delete(Path.Combine(recoveryDirectory, "session-open")); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        };
    }
    private DispatcherTimer? pendingRecovery;
    private void ScheduleRecovery()
    {
        if (IsExitingWithoutSaving || !UserProfile.RecoveryEnabled || !recoveryCheckpoint.NeedsSave(_currentProject)) return;
        pendingRecovery ??= new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(20) };
        pendingRecovery.Stop();
        pendingRecovery.Tick -= PendingRecoveryTick;
        pendingRecovery.Tick += PendingRecoveryTick;
        pendingRecovery.Start();
    }
    private void PendingRecoveryTick(object? sender, EventArgs e)
    {
        if (workspaceViews.Count > 0 || BusyWork.IsBusy || workspaceNavigating || System.Windows.Input.Mouse.LeftButton == System.Windows.Input.MouseButtonState.Pressed) return;
        pendingRecovery?.Stop();
        SaveRecovery();
    }
    private void SaveRecovery()
    {
        if (IsExitingWithoutSaving || !UserProfile.RecoveryEnabled || workspaceViews.Count > 0 || _currentProject is null || (!recoveryCheckpoint.NeedsSave(_currentProject) || !recoveryAttempt.NeedsSave(_currentProject)) ||
            savingRecovery || BusyWork.IsBusy || workspaceNavigating || !IsActive || !IsEnabled ||
            System.Windows.Input.Mouse.LeftButton == System.Windows.Input.MouseButtonState.Pressed) return;
        var project = _currentProject;
        savingRecovery = true;
        var temporary = Path.Combine(recoveryDirectory, "next.zip");
        try
        {
            Directory.CreateDirectory(recoveryDirectory);
            BusyWork.Run(this, () => _exporter.Export(project, temporary, new ExportOptions()));
            File.Move(temporary, Path.Combine(recoveryDirectory, "latest.zip"), true);
            // Export may regenerate derived data and mark the project again.
            recoveryCheckpoint.Acknowledge(project);
            WorkspaceSaveState.ToolTip = Anno1800IslandTool.Core.Localization.TextCatalog.F($"Copie de récupération : {DateTime.Now:HH:mm:ss}. Dernières modifications appliquées. {recoveryDirectory}");
        }
        catch (Exception ex) { WorkspaceSaveState.Text = Anno1800IslandTool.Core.Localization.TextCatalog.T("Copie de récupération impossible : ") + ex.Message; }
        finally
        {
            // A failed export must not loop on a timer. A new edit permits another attempt.
            recoveryAttempt.Acknowledge(project);
            savingRecovery = false;
        }
    }
}
