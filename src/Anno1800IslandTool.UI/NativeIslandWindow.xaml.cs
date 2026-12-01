using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Export;
using Anno1800IslandTool.Pipeline.Services;
using Microsoft.Win32;

namespace Anno1800IslandTool.UI;
public partial class NativeIslandWindow : Window
{
    private readonly IslandProject? _project;
    private readonly string? _zipArchive;
    private readonly string _cache=Path.Combine(RdaGameResources.WorkspaceFolder,"native-islands");
    private GameIslandChoice[] _choices=[];
    private CancellationTokenSource? _operation;
    public string? InterpretedArchive {get;private set;}
    public NativeIslandWindow(IslandProject? project=null)
    {
        InitializeComponent();_project=project;
        Directory.CreateDirectory(_cache);
        GameFolder.Text=RdaGameResources.SavedGameFolder() ?? "";
        if(project is not null){Log.Visibility=Visibility.Collapsed;LogRow.Height=new GridLength(0);ExportStatus.Visibility=Visibility.Visible;ExportStatus.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Choisissez le mode d’export.");BrowserHeader.Visibility=Visibility.Collapsed;Islands.Visibility=Visibility.Collapsed;ActionButton.Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Exporter l’île compilée");Log.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Le projet chargé sera exporté puis réencodé en A7M, TMC et CTT dans un nouveau ZIP.");}
        Closing+=(_,e)=>{if(_operation is not null){e.Cancel=true;_operation.Cancel();}};
        Loaded+=(_,_)=>UiLocalizationManager.ApplyTo(this);
        if(project is not null)Loaded+=async (_,_)=>await ConvertSelectionAsync(null);
        else Loaded+=async (_,_)=>{if(_zipArchive is null && Directory.Exists(GameFolder.Text))await LoadGameCatalogAsync();};
    }
    public NativeIslandWindow(string zipArchive) : this()
    {
        _zipArchive = zipArchive;
        _choices = IslandZipArchive.CompiledChoices(zipArchive);
        if (_choices.Length == 0) throw new InvalidDataException(UiLocalizationManager.T("Cette archive ne contient aucune paire A7M / A7MINFO."));
        BrowserHeader.Visibility = Visibility.Collapsed;
        Islands.ItemsSource = _choices;
        Islands.SelectedIndex = 0;
        Title=UiLocalizationManager.T(IslandZipArchive.IsMod(zipArchive)?"Ouvrir un mod ZIP — choisir une île":"Ouvrir une archive ZIP");
        if (_choices.Length == 1) Loaded += async (_, _) => await ConvertSelectionAsync(null);
    }
    private void ChooseGame_Click(object sender,RoutedEventArgs e)
    {var dialog=new OpenFolderDialog{Title=UiLocalizationManager.T("Dossier du jeu ou maindata")};if(dialog.ShowDialog(this)==true)GameFolder.Text=dialog.FolderName;}
    private void Search_Changed(object sender,TextChangedEventArgs e)
    {
        if(Islands is null)return;var selected=Islands.SelectedItem as GameIslandChoice;
        Islands.ItemsSource=_choices.Where(c=>c.InternalPath.Contains(Search.Text.Trim(),StringComparison.OrdinalIgnoreCase)).ToArray();
        Islands.SelectedItem=selected;if(Islands.SelectedItem is null&&Islands.Items.Count>0)Islands.SelectedIndex=0;
    }
    private void Cancel_Click(object sender,RoutedEventArgs e){if(_operation is not null)_operation.Cancel();else Close();}
    private async Task RunAsync(Func<IslandTools,IslandToolProcess,IProgress<string>,CancellationToken,Task> action)
    {
        if(_operation is not null)return;_operation=new();ActionButton.IsEnabled=ScanButton.IsEnabled=BrowserHeader.IsEnabled=Islands.IsEnabled=false;
        CancelButton.Content=UiLocalizationManager.T("Annuler");
        if(_project is not null){Log.Clear();Log.Visibility=Visibility.Visible;LogRow.Height=new GridLength(260);ExportStatus.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Export en cours…");}
        var progress=new Progress<string>(line=>{foreach(var prefix in new[]{Anno1800IslandTool.Core.Localization.TextCatalog.T("Téléchargement : "),Anno1800IslandTool.Core.Localization.TextCatalog.T("Lecture des archives : "),Anno1800IslandTool.Core.Localization.TextCatalog.T("Extraction de "),Anno1800IslandTool.Core.Localization.TextCatalog.T("Interprétation "),Anno1800IslandTool.Core.Localization.TextCatalog.T("Encodage ")}) if(line.StartsWith(prefix)){line=UiLocalizationManager.T(prefix)+line[prefix.Length..];break;} Log.AppendText(line+Environment.NewLine);Log.ScrollToEnd();if(_project is not null)ExportStatus.Text=line;});
        try
        {
            var token=_operation.Token;
            var tools=await new IslandToolInstaller().EnsureAsync(Path.Combine(AppContext.BaseDirectory,"tools"),progress,token);
            var process=new IslandToolProcess(tools,Environment.ProcessPath);
            await action(tools,process,progress,token);
            if(_project is not null)ExportStatus.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Export terminé.");
        }
        catch(OperationCanceledException){if(_project is not null)ExportStatus.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Export annulé.");Log.AppendText(UiLocalizationManager.T("Opération annulée.")+Environment.NewLine);}
        catch(Exception ex){if(_project is not null){ExportStatus.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("L’export a échoué. Consultez le journal ci-dessous.");Log.Visibility=Visibility.Visible;LogRow.Height=new GridLength(260);}Log.AppendText(ex.Message+Environment.NewLine);File.WriteAllText(Path.Combine(_cache,"last-error.txt"),ex.ToString());}
        finally{_operation.Dispose();_operation=null;ActionButton.IsEnabled=ScanButton.IsEnabled=BrowserHeader.IsEnabled=Islands.IsEnabled=true;CancelButton.Content=UiLocalizationManager.T("Fermer");}
    }
    private async void Scan_Click(object sender,RoutedEventArgs e) => await LoadGameCatalogAsync();
    private async Task LoadGameCatalogAsync()
    {
        var folder=GameFolder.Text;
        await RunAsync(async(_,process,progress,token)=>{
            _choices=await new GameIslandCatalog(process).ScanAsync(folder,GameIslandCatalog.CacheFolder,progress,token);
            RdaGameResources.SaveGameFolder(folder);Search_Changed(this,null!);
            progress.Report(string.Format(UiLocalizationManager.T("{0} variantes d’îles trouvées."),_choices.Length));
        });
    }
    private async void Action_Click(object sender,RoutedEventArgs e)
        => await ConvertSelectionAsync(null);
    private async void OpenExtracted_Click(object sender,RoutedEventArgs e)
    {
        var open=new OpenFileDialog{Filter="A7M / A7MINFO (*.a7m;*.a7minfo)|*.a7m;*.a7minfo",Title=UiLocalizationManager.T("Interpréter une île extraite")};
        if(open.ShowDialog(this)==true)await ConvertSelectionAsync(Path.ChangeExtension(open.FileName,"a7minfo"));
    }
    private async Task ConvertSelectionAsync(string? localInfo)
    {
        var choice=Islands.SelectedItem as GameIslandChoice;
        if(_project is null&&choice is null&&localInfo is null)return;
        string? existingMod=null;
        if (_project is not null && !RandomIslandExportWindow.Confirm(this, _project,out existingMod)) return;
        var automaticImport = _project is null && localInfo is null;
        string destination;
        if (existingMod is not null) destination=existingMod;
        else if (automaticImport)
        {
            // Keep each import independently: an existing project ZIP is never overwritten.
            destination = GameIslandCatalog.SafePath(RdaGameResources.WorkspaceFolder,
                choice!.Name + "__interpreted_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N")[..8] + ".zip");
        }
        else
        {
            var save=new SaveFileDialog{Filter="ZIP (*.zip)|*.zip",FileName=(_project?.Metadata.IslandInternalName??Path.GetFileNameWithoutExtension(localInfo!))+(_project is null?"__interpreted.zip":"__compiled.zip")};
            if(save.ShowDialog(this)!=true)return;
            destination=save.FileName;
        }
        var folder=GameFolder.Text;bool succeeded=false;
        await RunAsync(async(tools,process,progress,token)=>{
            var work=Path.Combine(_cache,"jobs",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(work);
            try
            {
                var converter=new NativeIslandConverter(tools,process);string zip;
                string? snapshot=null;
                if(existingMod is not null) snapshot=await Task.Run(()=>ExistingModExport.Snapshot(existingMod,Path.Combine(work,"existing")),token);
                if(_project is null)
                {
                    string info;
                    if (_zipArchive is not null)
                    {
                        var raw = Path.Combine(work, "raw");
                        Directory.CreateDirectory(raw);
                        await Task.Run(() => IslandZipArchive.Extract(_zipArchive, raw, token), token);
                        info = GameIslandCatalog.SafePath(raw, choice!.InternalPath);
                    }
                    else info=localInfo??await new GameIslandCatalog(process).ExtractAsync(folder,choice!,Path.Combine(work,"raw"),progress,token);
                    if(!File.Exists(info)||!File.Exists(Path.ChangeExtension(info,"a7m")))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("A7M ou A7MINFO absent du dossier sélectionné."));
                    var modContext=_zipArchive is null?null:IslandZipArchive.ReadModContext(_zipArchive,choice!.InternalPath);
                    var sourceMap=localInfo is null?Path.ChangeExtension(choice!.InternalPath,"a7m"):Path.GetFileName(Path.ChangeExtension(info,"a7m"));
                    zip=await Task.Run(()=>converter.DecodeAsync(info,modContext?.SourceIslandPath??sourceMap,work,progress,token),token);
                    if(modContext is not null)IslandZipArchive.AttachModContext(zip,modContext);
                }
                else
                {
                    _project.ValidationReport=await Task.Run(()=>new Anno1800IslandTool.Pipeline.Validation.IslandValidator().Validate(_project),token);
                    if(_project.ValidationReport.Messages.Count>0)progress.Report(_project.ValidationReport.ToDisplayText());
                    if(_project.ValidationReport.HasErrors)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("L’export est bloqué par des erreurs de validation. Consultez le journal."));
                    if(RegisteredCoasts.Read(_project.RawContent.GameDataText).Count==0)progress.Report(Anno1800IslandTool.Core.Localization.TextCatalog.T("Avertissement : aucune zone côtière constructible ; les comptoirs peuvent être impossibles à placer."));
                    var intermediate=Path.Combine(work,"edited.zip");
                    await Task.Run(()=>new IslandExporter().Export(_project,intermediate,new ExportOptions { Progress=progress }),token);
                    progress.Report(UiLocalizationManager.T("Préparation terminée : début du réencodage des fichiers du jeu."));
                    zip=await converter.EncodeAsync(intermediate,work,progress,token,folder,_project.AuthorName,snapshot);
                }
                token.ThrowIfCancellationRequested();
                if(existingMod is not null)
                {
                    var backup=await Task.Run(()=>ExistingModExport.Commit(existingMod,Path.Combine(work,"merged"),snapshot!),token);
                    progress.Report(UiLocalizationManager.T("Sauvegarde du mod : ")+backup);
                    progress.Report(UiLocalizationManager.T("Conversion terminée : ")+destination);succeeded=true;return;
                }
                // Stage beside destination before replacing an existing ZIP.
                var partial=destination+".partial-"+Guid.NewGuid().ToString("N");
                try{File.Copy(zip,partial);File.Move(partial,destination,!automaticImport);}finally{if(File.Exists(partial))File.Delete(partial);}
                if(_project is null)InterpretedArchive=destination;
                progress.Report(UiLocalizationManager.T("Conversion terminée : ")+destination);succeeded=true;
            }
            finally{Directory.Delete(work,true);}
        });
        if(succeeded && _project is not null && existingMod is null)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(destination) { UseShellExecute = true }); }
            catch(Exception ex) { Log.AppendText(Anno1800IslandTool.Core.Localization.TextCatalog.T("Le ZIP a été créé, mais son ouverture automatique a échoué : ")+ex.Message+Environment.NewLine); }
        }
        if(succeeded&&_project is null){DialogResult=true;Close();}
    }
}
