using System.IO;
using System.Windows;
using Microsoft.Win32;
using Anno1800IslandTool.Pipeline.Services;
using Anno1800IslandTool.Pipeline.Import;

namespace Anno1800IslandTool.UI;
public partial class MainWindow
{
    private async void ImportWorldMachineFile_Click(object sender, RoutedEventArgs e)
    {
        if(workspaceNavigating || BusyWork.IsBusy)return;
        var picker=new OpenFileDialog {
            Title=UiLocalizationManager.T("Choisir l’île World Machine"),
            Filter="World Machine (*.glb)|*.glb",InitialDirectory=AppContext.BaseDirectory,
            CheckFileExists=true,Multiselect=false
        };
        if(picker.ShowDialog(this)!=true)return;
        var input=picker.FileName;
        if(_currentProject is not null && MessageBox.Show(this,
            UiLocalizationManager.T("Créer une nouvelle île remplace le projet ouvert. Enregistrez votre travail avant de continuer. Continuer ?"),
            "World Machine",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        await WorkspaceAction(() => {
            try {
                var basePath=Path.Combine(AppContext.BaseDirectory,"WorldMachineEmptyBase.zip");
                if(!File.Exists(basePath))throw new FileNotFoundException(UiLocalizationManager.T("La base WorldMachineEmptyBase.zip est absente. Extrayez l’archive complète du programme."));
                var name=WorldMachineCleanImport.ValidateName(Path.GetFileNameWithoutExtension(input));
                string weights=Path.Combine(Path.GetDirectoryName(input)!,name+"_weights.png");
                if(!File.Exists(weights) && !File.Exists(Path.Combine(Path.GetDirectoryName(input)!,"weights_raw.png")))
                    throw new FileNotFoundException(UiLocalizationManager.T("Le fichier de poids associé au GLB est absent."),weights);
                BusyWork.RunOnUi(this, () => {
                    var prepared=BusyWork.Run(this,()=>WorldMachinePreparation.PrepareIfNeeded(input));
                    var package=BusyWork.Run(this,()=>WorldMachinePackage.Read(prepared));
                    var staged=BusyWork.Run(this,()=>_importer.Import(basePath,new ImportOptions{ReadPagePayloads=false}));
                    var controller=new Terrain3DWindow(staged,true);
                    try {
                        controller.ApplyObjTerrainFromGpuCore(new GpuObjTerrainImportDefinition(
                            prepared,2,false,32,0,package.SeaLevel,true,true,package.Biome,name));
                        var validation=BusyWork.Run(this,()=>_validator.Validate(staged));
                        if(validation.HasErrors)throw new InvalidDataException(validation.ToDisplayText());
                        // Publish only a fully imported and validated project.
                        staged.Metadata.ProjectName=name;
                        _currentProject=staged;
                    } finally {controller.Close();}
                });
                workspaceSection="";
                RefreshProjectDisplay();
                PropertiesPage.Visibility=Visibility.Collapsed;
                WorkspaceSurface.Visibility=Visibility.Visible;
                ScheduleRecovery();
            } catch(Exception ex) {
                MessageBox.Show(this,ex.Message,UiLocalizationManager.T("Erreur d’import World Machine"),MessageBoxButton.OK,MessageBoxImage.Error);
            }
        });
    }
}
