using System.Windows;
using System.Windows.Controls;
using Anno1800IslandTool.Pipeline.Services;
using Microsoft.Win32;
namespace Anno1800IslandTool.UI;
internal sealed class GameSetupWindow : Window
{
    private readonly TextBox path = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,12,0,8) };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,12,0,12) };
    private readonly Button browse = new() { MinHeight = 30 };
    private readonly Button retry = new() { MinHeight = 30, Margin = new Thickness(0,6,0,0) };
    private readonly ProgressBar progress = new() { Height = 7, Margin = new Thickness(0,8,0,8) };
    private CancellationTokenSource? operation;
    private bool closeRequested;
    public GameSetupWindow(bool change = false)
    {
        Title = UserProfile.L("Ressources du jeu", "Game resources", "Spielressourcen");
        Width = 620; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(new TextBlock { Text = UserProfile.L(
            "L’installation Steam ou Ubisoft est recherchée automatiquement. Vous pouvez aussi sélectionner Anno 1800 ou son dossier maindata. Le chemin sera mémorisé pour tous les outils. La première préparation des décors, mines et textures peut prendre du temps ; le cache sera réutilisé ensuite.",
            "Steam and Ubisoft installations are detected automatically. You can also select Anno 1800 or its maindata folder. All tools will remember this path. Preparing scenery, mines and textures may take time initially; later launches reuse the cache.",
            "Steam- und Ubisoft-Installationen werden automatisch erkannt. Sie können auch Anno 1800 oder den Ordner maindata wählen. Alle Werkzeuge verwenden diesen gespeicherten Pfad. Die erste Vorbereitung von Dekorationen, Minen und Texturen kann dauern; danach wird der Cache wiederverwendet."), TextWrapping = TextWrapping.Wrap });
        path.Text = RdaGameResources.SavedGameFolder() ?? "";
        panel.Children.Add(path);
        browse.Content = UserProfile.L("Choisir le dossier du jeu…", "Choose game folder…", "Spielordner wählen…");
        browse.Click += async (_, _) => await ChooseAsync(); panel.Children.Add(browse);
        retry.Content = UserProfile.L("Préparer les ressources", "Prepare resources", "Ressourcen vorbereiten");
        retry.Click += async (_, _) => await PrepareAsync(); panel.Children.Add(retry);
        panel.Children.Add(status); panel.Children.Add(progress);
        var cancel = new Button { Content = UserProfile.L("Annuler", "Cancel", "Abbrechen"), MinHeight = 30, HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 100 };
        cancel.Click += (_, _) => Close(); panel.Children.Add(cancel); Content = panel;
        Closing += (_, e) => { if (operation is not null) { e.Cancel = true; closeRequested = true; operation.Cancel(); } };
        Loaded += async (_, _) =>
        {
            if (change) { await ChooseAsync(); return; }
            operation=new();browse.IsEnabled=retry.IsEnabled=false;progress.IsIndeterminate=true;
            status.Text=UserProfile.L("Recherche d’Anno 1800 (Steam / Ubisoft)…", "Looking for Anno 1800 (Steam / Ubisoft)…", "Anno 1800 wird gesucht (Steam / Ubisoft)…");
            string? detected=null;
            try { var saved=path.Text;detected=await Task.Run(()=>GameInstallDiscovery.Find(saved,operation.Token),operation.Token); }
            catch(OperationCanceledException) { }
            catch(Exception ex) { status.Text=ex.Message; }
            finally { operation.Dispose();operation=null;browse.IsEnabled=retry.IsEnabled=true;progress.IsIndeterminate=false; }
            if(closeRequested){Close();return;}
            if(detected is null){status.Text=UserProfile.L("Installation introuvable. Sélectionnez le dossier du jeu ou son dossier maindata.", "Installation not found. Select the game folder or its maindata folder.", "Installation nicht gefunden. Wählen Sie den Spielordner oder maindata.");await ChooseAsync();return;}
            path.Text=detected;
            await PrepareAsync();
        };
    }
    private async Task ChooseAsync()
    {
        if (operation is not null) return;
        var picker = new OpenFolderDialog { Title = Title, InitialDirectory = System.IO.Directory.Exists(path.Text) ? path.Text : "" };
        if (picker.ShowDialog(this) != true) return;
        path.Text = picker.FolderName;
        await PrepareAsync();
    }
    private async Task PrepareAsync()
    {
        if (operation is not null) return;
        operation = new(); var token = operation.Token;
        browse.IsEnabled = retry.IsEnabled = false; progress.IsIndeterminate = true;
        status.Text = UserProfile.L("Préparation des ressources…", "Preparing resources…", "Ressourcen werden vorbereitet…");
        bool success = false;
        try { await GameResourcesUi.PreloadAsync(path.Text, new Progress<string>(text => status.Text = text), token); success = true; }
        catch (OperationCanceledException) { }
        catch (Exception ex) { status.Text = ex.Message; }
        finally { operation.Dispose(); operation = null; progress.IsIndeterminate = false; browse.IsEnabled = retry.IsEnabled = true; }
        if (closeRequested) Close();
        else if (success) DialogResult = true;
    }
}
