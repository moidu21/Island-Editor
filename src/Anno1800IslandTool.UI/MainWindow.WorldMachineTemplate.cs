using System.Diagnostics;
using System.IO;
using System.Windows;

namespace Anno1800IslandTool.UI;

public partial class MainWindow
{
    private void DownloadWorldMachine_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://www.world-machine.com/download.php") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, UiLocalizationManager.T("Impossible d’ouvrir le navigateur. Ouvrez https://www.world-machine.com/download.php dans votre navigateur."),
                "World Machine", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OpenWorldMachineTemplate_Click(object sender, RoutedEventArgs e)
    {
        var template = Path.Combine(AppContext.BaseDirectory, "Template_Iles_Anno_1800.tmd");
        if (!File.Exists(template))
        {
            MessageBox.Show(this, UiLocalizationManager.T("Le fichier Template_Iles_Anno_1800.tmd est absent du dossier du programme. Extrayez de nouveau l’archive complète."),
                "World Machine", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        try
        {
            // Open the bundled document using the user's registered .tmd application.
            Process.Start(new ProcessStartInfo(template) { UseShellExecute = true, WorkingDirectory = AppContext.BaseDirectory });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, UiLocalizationManager.T("Impossible d’ouvrir le template. Installez World Machine et associez les fichiers .tmd à cette application, ou ouvrez le fichier depuis World Machine."),
                "World Machine", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
