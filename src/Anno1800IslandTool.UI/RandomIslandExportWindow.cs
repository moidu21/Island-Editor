using System.Windows;

using System.Windows.Controls;

using System.Windows.Media;

using Anno1800IslandTool.Core.Models;

using Anno1800IslandTool.Pipeline.Export;
using Anno1800IslandTool.Pipeline.Services;

namespace Anno1800IslandTool.UI;

internal sealed class RandomIslandExportWindow : Window

{


 public string? ExistingModPath { get; private set; }

 public static bool Confirm(Window owner,IslandProject project,out string? existingMod) { var dialog=new RandomIslandExportWindow(project){Owner=owner}; var ok=dialog.ShowDialog()==true;existingMod=dialog.ExistingModPath;return ok; }

 private RandomIslandExportWindow(IslandProject project)

 {

  Title=UiLocalizationManager.T("Sélection aléatoire de l’île");Width=530;SizeToContent=SizeToContent.Height;ResizeMode=ResizeMode.NoResize;WindowStartupLocation=WindowStartupLocation.CenterOwner;ShowInTaskbar=false;

  var panel=new StackPanel{Margin=new Thickness(20)};Content=panel;

  void Text(string text)=>panel.Children.Add(new TextBlock{Text=UiLocalizationManager.T(text),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,5)});

  var settings=project.RandomIsland;

  // Keep the imported mod context even if its ZIP was moved: report the missing source instead of silently dropping its regions.
  ExistingModPath=settings.SourceModArchive;

  bool sharedPool = IslandTemplatePools.UsesSharedPool(project.Root.MapSize, settings);
  var enabled=new CheckBox{Content=UiLocalizationManager.T("Ajouter l’île aux pools aléatoires"),IsEnabled=!sharedPool,IsChecked=sharedPool || settings.Enabled || (!settings.Configured && settings.Guid==0 && RandomIslandIntegration.ActiveSize(project) is >0 and <=384),Margin=new Thickness(0,0,0,12)};panel.Children.Add(enabled);
  if(sharedPool)Text(UiLocalizationManager.T("Les îles de 768 du même biome partagent un pool entre les mods actifs. Choisissez « Ajouter en fixe » dans la vue 2D pour imposer une île à cet emplacement."));

  // Always resolve the current island; a previously saved region may belong to an older biome.

  var detectedRegion=RandomIslandIntegration.DetectRegion(project);

  if(string.IsNullOrEmpty(detectedRegion) && settings.SourceModArchive is not null && RandomIslandIntegration.Regions.Contains(settings.Region))detectedRegion=settings.Region;

  string RegionName(string region) => region switch {"Moderate"=>Anno1800IslandTool.Core.Localization.TextCatalog.T("Ancien Monde"),"Colony01"=>Anno1800IslandTool.Core.Localization.TextCatalog.T("Nouveau Monde"),"Africa"=>"Enbesa","Arctic"=>Anno1800IslandTool.Core.Localization.TextCatalog.T("Arctique"),_=>Anno1800IslandTool.Core.Localization.TextCatalog.T("Région non reconnue")};

  if(sharedPool && detectedRegion.Length==0)
  {
   Text(UiLocalizationManager.T("Sélectionnez la région de destination."));
   var biomes=new ComboBox{ItemsSource=RandomIslandIntegration.Regions.Select(r=>new System.Collections.Generic.KeyValuePair<string,string>(r,RegionName(r))).ToArray(),DisplayMemberPath="Value",SelectedValuePath="Key"};
   biomes.SelectionChanged+=(_,_)=>detectedRegion=biomes.SelectedValue as string??"";
   if(settings.Configured)biomes.SelectedValue=settings.Region;
   panel.Children.Add(biomes);
  }
  else Text(UiLocalizationManager.T("Région détectée automatiquement")+" : "+RegionName(detectedRegion));

  Text(Anno1800IslandTool.Core.Localization.TextCatalog.T("GUID de votre plage réservée (unique pour cette île)"));var guid=new TextBox{Text=settings.Guid>0?settings.Guid.ToString():""};panel.Children.Add(guid);

  CustomSessionSettings? custom=settings.CustomSession?.Copy();

  RandomIslandSettings PendingSettings(int id)
  {
   bool sameMod = string.Equals(ExistingModPath, settings.SourceModArchive, StringComparison.OrdinalIgnoreCase);
   return new RandomIslandSettings { Configured=true, Enabled=enabled.IsChecked==true,
    Guid=id, Region=detectedRegion, CustomSession=custom, SourceModArchive=ExistingModPath,
    SourceIslandPath=sameMod?settings.SourceIslandPath:null, SourceIslandAsset=sameMod?settings.SourceIslandAsset:null,
    SourceModRegions=settings.SourceModRegions };
  }

  var sessionText=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,5)};panel.Children.Add(sessionText);

  static void Selected(Button button,bool selected){button.Background=selected?Brushes.ForestGreen:SystemColors.ControlBrush;button.Foreground=selected?Brushes.White:SystemColors.ControlTextBrush;button.FontWeight=selected?FontWeights.Bold:FontWeights.Normal;}



  var sessionButtons=new WrapPanel();panel.Children.Add(sessionButtons);var create=new Button{Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Créer / choisir une région"),Margin=new Thickness(3)};var vanilla=new Button{Content=Anno1800IslandTool.Core.Localization.TextCatalog.T(sharedPool ? "Pool partagé 768" : "Région du jeu"),Margin=new Thickness(3)};sessionButtons.Children.Add(create);sessionButtons.Children.Add(vanilla);

  void ShowSession()
  {
   sessionText.Text=custom is null?UiLocalizationManager.T(sharedPool ? "Pool partagé 768" : "Destination : région du jeu"):"Destination : "+custom.Name+UiLocalizationManager.T(" (région personnalisée)");
   if (custom == null && enabled.IsChecked == true && detectedRegion == "Arctic" && project.Root.MapSize <= ArcticPassageExport.Footprint &&
       RandomIslandIntegration.ActiveSize(project) is > 272 and <= 384 &&
       RandomIslandIntegration.CanRegisterInPassage(settings.SourceIslandAsset))
    sessionText.Text+="\n"+UiLocalizationManager.T("Le Passage utilise une carte carrée avec le continent en haut à gauche. Un emplacement tire une grande île arctique parmi les mods actifs.");
   Selected(create,custom is not null);Selected(vanilla,custom is null);
  }
  enabled.Checked+=(_,_)=>ShowSession();enabled.Unchecked+=(_,_)=>ShowSession();

  create.Click+=(_,_)=>{if(sharedPool && detectedRegion.Length==0){MessageBox.Show(this,UiLocalizationManager.T("Sélectionnez la région de destination."));return;}int.TryParse(guid.Text,out int islandId);if(islandId<=0){MessageBox.Show(this,Anno1800IslandTool.Core.Localization.TextCatalog.T("Saisissez d’abord le GUID de l’île."));return;}var dialog=new CustomSessionWindow(detectedRegion,islandId,custom,ExistingModPath,RandomIslandIntegration.ActiveSize(project),project.Root.MapSize,IslandIntegrationTemplates.ResolveMapPath(project,PendingSettings(islandId)),project.Metadata.IslandInternalName){Owner=this};if(dialog.ShowDialog()==true){custom=dialog.Result;enabled.IsChecked=true;ShowSession();}};

  vanilla.Click+=(_,_)=>{custom=null;ShowSession();};ShowSession();

  if(!sharedPool) Text("Dans une nouvelle partie, le jeu peut tirer cette île sur un emplacement compatible avec sa taille et son biome.");

  Text(Anno1800IslandTool.Core.Localization.TextCatalog.T("Le GUID et la région seront conservés dans le projet. Utilisez un GUID différent pour chaque nouvelle île. Une plage réservée ne peut pas être vérifiée automatiquement."));

  var destination=new TextBlock{TextWrapping=TextWrapping.Wrap,Text=ExistingModPath??""};

  if(settings.SourceModRegions.Count>0)Text(Anno1800IslandTool.Core.Localization.TextCatalog.T("Régions du mod conservées : ")+string.Join(", ",settings.SourceModRegions));

  var targets=new WrapPanel{Orientation=Orientation.Horizontal};panel.Children.Add(targets);

  var folder=new Button{Content=UiLocalizationManager.T("Ajouter à un dossier de mod"),Margin=new Thickness(3)};

  var zip=new Button{Content=UiLocalizationManager.T("Ajouter à un mod ZIP"),Margin=new Thickness(3)};

  var clear=new Button{Content=UiLocalizationManager.T("Nouveau mod"),Margin=new Thickness(3)};

  targets.Children.Add(folder);targets.Children.Add(zip);targets.Children.Add(clear);panel.Children.Add(destination);

  var suggestion=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,5)};panel.Children.Add(suggestion);

  void ShowTarget(){Selected(folder,ExistingModPath is not null && !ExistingModPath.EndsWith(".zip",StringComparison.OrdinalIgnoreCase));Selected(zip,ExistingModPath?.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)==true);Selected(clear,ExistingModPath is null);}ShowTarget();

  async System.Threading.Tasks.Task SelectMod(string path)

  {

   folder.IsEnabled=zip.IsEnabled=clear.IsEnabled=false;

   suggestion.Text=UiLocalizationManager.T("Lecture des GUID du mod…");

   try

   {

    var next=await System.Threading.Tasks.Task.Run(()=>ExistingModExport.SuggestNextGuid(path));

    destination.Text=ExistingModPath=path;ShowTarget();

    if(next.HasValue)guid.Text=next.Value.ToString();

    suggestion.Text=UiLocalizationManager.T(next.HasValue ? "GUID suivant proposé. Vérifiez qu’il appartient à votre plage réservée." : "Aucun GUID d’asset trouvé : saisissez un GUID de votre plage réservée.");

   }

   catch(System.Exception ex){suggestion.Text=UiLocalizationManager.T("Lecture des GUID impossible : ")+ex.Message;}

   finally{folder.IsEnabled=zip.IsEnabled=clear.IsEnabled=true;}

  }

  folder.Click+=async (_,_)=>{var pick=new Microsoft.Win32.OpenFolderDialog{Title=UiLocalizationManager.T("Dossier du mod existant")};if(pick.ShowDialog(this)==true)await SelectMod(pick.FolderName);};

  zip.Click+=async (_,_)=>{var pick=new Microsoft.Win32.OpenFileDialog{Filter="ZIP (*.zip)|*.zip"};if(pick.ShowDialog(this)==true)await SelectMod(pick.FileName);};

  clear.Click+=(_,_)=>{ExistingModPath=null;destination.Text="";suggestion.Text="";ShowTarget();};

  Text(Anno1800IslandTool.Core.Localization.TextCatalog.T("Le mod existant sera sauvegardé avant la fusion. Ses autres fichiers et son modinfo.json seront conservés."));

  var error=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=System.Windows.Media.Brushes.Firebrick};panel.Children.Add(error);

  var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,15,0,0)};panel.Children.Add(buttons);

  var cancel=new Button{Content=UiLocalizationManager.T("Annuler"),IsCancel=true,MinWidth=90,Margin=new Thickness(5)};var ok=new Button{Content=UiLocalizationManager.T("Continuer"),IsDefault=true,MinWidth=90,Margin=new Thickness(5)};buttons.Children.Add(cancel);buttons.Children.Add(ok);

  void Update(){guid.IsEnabled=enabled.IsChecked==true;ShowSession();}enabled.Checked+=(_,_)=>Update();enabled.Unchecked+=(_,_)=>Update();Update();

  ok.Click+=(_,_)=>{

   if(!folder.IsEnabled)return;

   int.TryParse(guid.Text.Trim(),out var id);var value=PendingSettings(id);

   if(value.Enabled && string.IsNullOrEmpty(detectedRegion)){error.Text=UiLocalizationManager.T(sharedPool?"Sélectionnez la région de destination.":"Impossible de déterminer la région de cette île. Vérifiez son biome dans l’éditeur ou désactivez l’ajout aux pools aléatoires.");return;}

   var problem=RandomIslandIntegration.Validate(value,RandomIslandIntegration.ActiveSize(project),project.Root.MapSize);if(problem is not null){error.Text=UiLocalizationManager.T(problem);return;}

   if(settings.SourceModArchive!=value.SourceModArchive || custom is not null || settings.CustomSession is not null || !settings.Configured||settings.Enabled!=value.Enabled||settings.Guid!=value.Guid||settings.Region!=value.Region){project.RandomIsland=value;project.IsModified=true;}


   DialogResult=true;

  };

 }

}

