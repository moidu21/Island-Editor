using System.Windows;
using Microsoft.Win32;
using System.Windows.Controls;
using Anno1800IslandTool.Pipeline.Services;

namespace Anno1800IslandTool.UI;

public partial class Terrain3DGpuWindow
{
    private async void ImportWorldMachineButton_Click(object sender,RoutedEventArgs e)
    {
        if(_importObjTerrain is null)return;
        var dialog=new OpenFileDialog {Title="World Machine",Filter="World Machine (*.anno.json;*.glb)|*.anno.json;*.glb",CheckFileExists=true};
        if(dialog.ShowDialog(this)!=true)return;
        ImportWorldMachineButton.IsEnabled=false;
        try
        {
            StatusTextBlock.Text=UiLocalizationManager.T("Vérification du paquet World Machine…");
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            var package=await Task.Run(()=>WorldMachinePreparation.Open(dialog.FileName));
            var selection=ChooseWorldMachineBiome(package.Biome);
            if(selection is null)return;
            BusyWork.RunOperation(this,async()=>{
                var summary=BusyWork.RunOnUi(this,()=>_importObjTerrain(new(package.MeshPath,GetSelectedLod(),false,32,0,null,true,true,selection.Value.Biome,selection.Value.Name,selection.Value.GenerateGround,selection.Value.Seed){PreparedPackage=package}));
                _hasDirectProjectCommit=true;RebaseTransactionAfterDirectCommit();
                InitializeFootprintMask();DrawMaximumAreaBoundary();
                PopulateGpuMaterialSets();InitializeTreeBiomeDisplay();
                await ReloadGpuGeometryAsync();StatusTextBlock.Text=ObjImportStatusTextBlock.Text=summary;
                MessageBox.Show(this,summary,"World Machine",MessageBoxButton.OK,MessageBoxImage.Information);
            });
        }
        catch(Exception ex){MessageBox.Show(this,ex.Message,"World Machine",MessageBoxButton.OK,MessageBoxImage.Error);}
        finally{ImportWorldMachineButton.IsEnabled=true;}
    }
    private (string Biome,string Name,bool GenerateGround,int Seed)? ChooseWorldMachineBiome(string detected)
    {
        string L(string fr,string en,string de)=>UiLocalizationManager.CurrentLanguage.ToString() switch {"German"=>de,"English"=>en,_=>fr};
        var window=new Window {Owner=this,Title=L(Anno1800IslandTool.Core.Localization.TextCatalog.T("Biome de l’île"),"Island biome","Inselbiom"),Width=490,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var panel=new StackPanel {Margin=new Thickness(20)};window.Content=panel;
        panel.Children.Add(new TextBlock {Text=L("Quel biome souhaitez-vous utiliser ?","Which biome would you like to use?","Welches Biom möchten Sie verwenden?"),FontSize=17,Margin=new Thickness(0,0,0,12)});
        var choices=new ComboBox {Margin=new Thickness(0,0,0,12),MinHeight=30};
        var options=new[]{("OW",L("Ancien Monde — Moderate","Old World — Moderate","Alte Welt — Moderate")),("NW",L("Nouveau Monde","New World","Neue Welt")),("AR",L(Anno1800IslandTool.Core.Localization.TextCatalog.T("Arctique"),"Arctic","Arktis")),("EN",L("Enbesa","Enbesa","Enbesa"))};
        foreach(var (code,label) in options){var item=new ComboBoxItem {Content=label,Tag=code};choices.Items.Add(item);if(code==detected)choices.SelectedItem=item;}
        panel.Children.Add(choices);
        panel.Children.Add(new TextBlock {Text=L(Anno1800IslandTool.Core.Localization.TextCatalog.T("Le biome détecté est présélectionné. Les matériaux Anno seront adaptés à votre choix. Les couleurs et textures World Machine restent celles de l’export source."),"The detected biome is preselected. Anno materials will follow your choice. World Machine colours and textures remain those of the source export.","Das erkannte Biom ist vorausgewählt. Die Anno-Materialien werden angepasst. Farben und Texturen aus World Machine bleiben wie im Quellexport."),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,16)});
        panel.Children.Add(new TextBlock {Text=L(Anno1800IslandTool.Core.Localization.TextCatalog.T("Nom interne de l’île"),"Island internal name","Interner Inselname")});
        var nameBox=new TextBox {Text="world_machine_island",MinHeight=28,Margin=new Thickness(0,6,0,12)};panel.Children.Add(nameBox);
        panel.Children.Add(new TextBlock {Text=L(Anno1800IslandTool.Core.Localization.TextCatalog.T("L’import remplace entièrement le terrain, les objets et les zones de l’île ouverte. Le nom sera aussi utilisé pour les fichiers de matériaux."),Anno1800IslandTool.Core.Localization.TextCatalog.T("Import replaces the open island’s terrain, objects and zones completely. The name also identifies the material files."),"Der Import ersetzt Gelände, Objekte und Zonen der geöffneten Insel vollständig. Der Name wird auch für die Materialdateien verwendet."),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)});
        var generateGround=new CheckBox {Content=L(Anno1800IslandTool.Core.Localization.TextCatalog.T("Générer automatiquement le sol à l’import"),"Generate ground automatically on import","Boden beim Import automatisch erzeugen"),IsChecked=true,Margin=new Thickness(0,0,0,8)};
        panel.Children.Add(generateGround);
        panel.Children.Add(new TextBlock {Text=L(Anno1800IslandTool.Core.Localization.TextCatalog.T("Répartit les matériaux du biome selon le relief. Décocher pour conserver les poids de matériaux World Machine."),"Distributes biome materials according to the terrain. Uncheck to keep World Machine material weights.","Verteilt Biommaterialien entsprechend dem Gelände. Deaktivieren, um World-Machine-Materialgewichte zu behalten."),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)});
        panel.Children.Add(new TextBlock {Text=L(Anno1800IslandTool.Core.Localization.TextCatalog.T("Graine du sol (même valeur = même variante)"),"Ground seed (same value = same variant)","Boden-Seed (gleicher Wert = gleiche Variante)")});
        var seedBox=new TextBox {Text=Random.Shared.Next().ToString(System.Globalization.CultureInfo.InvariantCulture),MinHeight=28,Margin=new Thickness(0,6,0,12)};
        panel.Children.Add(seedBox);
        int groundSeed=1;
        var buttons=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};panel.Children.Add(buttons);
        var cancel=new Button {Content=L(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Annuler"),"Cancel","Abbrechen"),IsCancel=true,MinWidth=90,Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,0,10,0)};buttons.Children.Add(cancel);
        var accept=new Button {Content=L("Importer","Import","Importieren"),IsDefault=true,MinWidth=90,Padding=new Thickness(12,6,12,6)};buttons.Children.Add(accept);accept.Click+=(_,_)=>{try {WorldMachineCleanImport.ValidateName(nameBox.Text);
            if(generateGround.IsChecked==true && !int.TryParse(seedBox.Text,out groundSeed))throw new ArgumentException(L("La graine doit être un nombre entier.","The seed must be an integer.","Der Seed muss eine ganze Zahl sein."));
            window.DialogResult=true;}catch(ArgumentException ex){MessageBox.Show(window,ex.Message,"World Machine",MessageBoxButton.OK,MessageBoxImage.Warning);}};
        return window.ShowDialog()==true?((string)((ComboBoxItem)choices.SelectedItem).Tag,WorldMachineCleanImport.ValidateName(nameBox.Text),generateGround.IsChecked==true,groundSeed):null;
    }
    private async void ImportObjTerrainButton_Click(object sender, RoutedEventArgs e)
    {
        if (_importObjTerrain is null)
        {
            ObjImportStatusTextBlock.Text = Anno1800IslandTool.Core.Localization.TextCatalog.T("L'import OBJ n'est pas disponible dans cette fenêtre.");
            return;
        }

        if (!TryParseFlexibleNumber(ObjGridStepTextBox.Text, out var gridStep) ||
            !TryParseFlexibleNumber(ObjSmoothingTextBox.Text, out var smoothing))
        {
            ObjImportStatusTextBlock.Text = Anno1800IslandTool.Core.Localization.TextCatalog.T("Indiquez une précision et un lissage valides.");
            return;
        }

        float? sourceSeaLevel = null;
        if (!string.IsNullOrWhiteSpace(ObjSeaLevelTextBox.Text))
        {
            if (!TryParseFlexibleNumber(ObjSeaLevelTextBox.Text, out var sea) || !float.IsFinite((float)sea))
            {
                ObjImportStatusTextBlock.Text = UiLocalizationManager.T("Indiquez un niveau marin source valide.");
                return;
            }
            sourceSeaLevel = (float)sea;
        }
        var dialog = new OpenFileDialog
        {
            Title = Anno1800IslandTool.Core.Localization.TextCatalog.T("Choisir le maillage du terrain"),
            Filter = Anno1800IslandTool.Core.Localization.TextCatalog.T("Maillages terrain (*.obj;*.gltf;*.glb)|*.obj;*.gltf;*.glb|Wavefront (*.obj)|*.obj|glTF 2 (*.gltf;*.glb)|*.gltf;*.glb"),
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) != true) return;

        ImportObjTerrainButton.IsEnabled = false;
        try
        {
            ObjImportStatusTextBlock.Text = Anno1800IslandTool.Core.Localization.TextCatalog.T("Import du maillage et reconstruction des données terrain…");
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            var definition = new GpuObjTerrainImportDefinition(
                dialog.FileName,
                GetSelectedLod(),
                ObjFitFootprintCheckBox.IsChecked == true,
                Math.Clamp((int)Math.Round(gridStep), 16, 128),
                Math.Clamp((int)Math.Round(smoothing), 0, 8), sourceSeaLevel, ObjResampleCheckBox.IsChecked != true);
            BusyWork.RunOperation(this, async () =>
            {
            var summary = BusyWork.RunOnUi(this, () => _importObjTerrain(definition));
            _hasDirectProjectCommit = true;
            RebaseTransactionAfterDirectCommit();
            await ReloadGpuGeometryAsync();
            ObjImportStatusTextBlock.Text = summary;
            StatusTextBlock.Text = summary;
            });
        }
        catch (Exception ex)
        {
            ObjImportStatusTextBlock.Text = Anno1800IslandTool.Core.Localization.TextCatalog.F($"Échec de l'import OBJ : {ex.Message}");
        }
        finally
        {
            ImportObjTerrainButton.IsEnabled = true;
        }
    }
}
