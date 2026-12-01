using System.IO;
using System.Xml.Linq;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Numerics;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Export;
using Anno1800IslandTool.Pipeline.Services;
using Anno1800IslandTool.UI.Rendering;
using Path=System.IO.Path;
namespace Anno1800IslandTool.UI;

internal sealed class CustomSessionWindow : Window
{
 public CustomSessionSettings? Result {get;private set;}
 readonly string region;readonly int islandGuid;CustomSessionSettings settings;
 readonly Viewport3D viewport=new();readonly Canvas overlay=new(){IsHitTestVisible=false};readonly Grid view=new(){Background=new SolidColorBrush(Color.FromRgb(25,60,72)),ClipToBounds=true};
 readonly Grid loadingPanel=new(){Background=new SolidColorBrush(Color.FromArgb(245,25,45,60))};
 readonly TextBlock loadingStatus=new(){Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Chargement de la carte du monde…"),Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,MaxWidth=540};
 readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
 readonly TextBox name=new(),guid=new(),seed=new();readonly ComboBox regionSizes=new(){DisplayMemberPath="Name"};readonly Slider rotation=new(){Minimum=-180,Maximum=180,TickFrequency=15};
 string? routeKey;SessionWorldMap.Route[] cachedRoutes=[];readonly Dictionary<int,string> routeErrors=new();int endpointToPlace;Rect departureHit,arrivalHit;bool editingRoute;int draggedWaypoint=-1,selectedWaypoint=-1;
 readonly Button removeWaypointButton=new(){Margin=new Thickness(4),IsEnabled=false};
 readonly TextBlock selectedWaypointLabel=new(){Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap};
 readonly Button editRouteButton=new(){Margin=new Thickness(4),Padding=new Thickness(8)};
 readonly ComboBox routeChoice=new(){DisplayMemberPath="Name"};
 sealed record RouteChoice(int Id,string Name);
 readonly TextBlock coordinates=new(),times=new(){TextWrapping=TextWrapping.Wrap};readonly Button accept=new(){Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Utiliser cette région"),IsEnabled=false,Margin=new Thickness(4),Padding=new Thickness(12,6,12,6)};
 readonly PerspectiveCamera camera=new(){FieldOfView=50,NearPlaneDistance=.01,FarPlaneDistance=1000};
 Point3D cameraTarget=new(4,0,5);double cameraDistance=48,cameraYaw=0,cameraPitch=1.05;bool draggingKontor;
 readonly CancellationTokenSource cancel=new();SessionWorldMap? world;Model3DGroup? kontor;Model3DGroup? mapSurface;readonly ModelVisual3D selected=new();bool loading=true;Point? pan;
 readonly List<RegionFixedIsland> availableIslands=new();readonly string currentIslandPath,currentIslandName;
 readonly int activeSize,terrainSize;readonly string? existingMod;
 public CustomSessionWindow(string biome,int island,CustomSessionSettings? previous,string? mod,int activeSize=768,int terrainSize=768,string currentIslandPath="",string currentIslandName="Île en cours")
 {
  this.currentIslandPath=currentIslandPath;this.currentIslandName=currentIslandName;this.activeSize=activeSize;this.terrainSize=terrainSize;existingMod=mod;
  region=biome;islandGuid=island;settings=previous?.Copy()??new(){Guid=island>0&&island<int.MaxValue-256?island+1:0,LayoutSeed=Random.Shared.Next(1,int.MaxValue)};
  settings.Biome=region;settings.EnableShipPoint=true;
  Title=Anno1800IslandTool.Core.Localization.TextCatalog.T("Créer une région — carte du monde");Width=1280;Height=850;MinWidth=980;MinHeight=650;WindowStartupLocation=WindowStartupLocation.CenterOwner;
  var layout=new Grid();layout.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});layout.ColumnDefinitions.Add(new(){Width=new GridLength(290)});Content=layout;
  UpdateCamera();viewport.Camera=camera;viewport.RenderTransformOrigin=new Point(.5,.5);viewport.RenderTransform=new ScaleTransform(-1,1);view.Children.Add(viewport);view.Children.Add(overlay);layout.Children.Add(view);
  var panel=new StackPanel{Margin=new Thickness(14)};var scroll=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};Grid.SetColumn(scroll,1);layout.Children.Add(scroll);
  void Label(string text)=>panel.Children.Add(new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,5)});
  Label(Anno1800IslandTool.Core.Localization.TextCatalog.T("Région enregistrée dans ce mod"));var saved=new ComboBox{DisplayMemberPath="Name"};panel.Children.Add(saved);
  var known=ReadSessions(mod).Where(s=>s.Biome==region).ToList();if(previous is not null&&!known.Any(s=>s.Guid==previous.Guid))known.Add(previous);saved.ItemsSource=known;
  saved.SelectionChanged+=(_,_)=>{if(saved.SelectedItem is CustomSessionSettings s){routeUndo.Clear();routeRedo.Clear();waypointGestureRecorded=false;settings=s.Copy();LoadFields();Refresh();}};
  Label(Anno1800IslandTool.Core.Localization.TextCatalog.T("Nom de la région"));panel.Children.Add(name);Label(Anno1800IslandTool.Core.Localization.TextCatalog.T("Premier des deux GUID réservés à la région"));panel.Children.Add(guid);
  Label(Anno1800IslandTool.Core.Localization.TextCatalog.T("Taille de la région"));regionSizes.ItemsSource=new[]{new SizeChoice(2048,"Petite — 2048 × 2048"),new SizeChoice(2304,"Moyenne — 2304 × 2304"),new SizeChoice(2560,"Grande — 2560 × 2560"),new SizeChoice(2816,Anno1800IslandTool.Core.Localization.TextCatalog.T("Très grande — 2816 × 2816")),new SizeChoice(CustomSessionSettings.MaximumRegionSize,"Maximale — 3072 × 3072")};panel.Children.Add(regionSizes);Label(Anno1800IslandTool.Core.Localization.TextCatalog.T("Graine du placement des îles"));panel.Children.Add(seed);
  Label(Anno1800IslandTool.Core.Localization.TextCatalog.T("Rotation du comptoir"));panel.Children.Add(rotation);panel.Children.Add(coordinates);
  Label(Anno1800IslandTool.Core.Localization.TextCatalog.T("Clic gauche / glisser : placer ou déplacer le comptoir.\nClic droit glissé : tourner la vue 3D. Bouton central glissé : déplacer la vue. Molette : zoom.\nLes routes cherchent le plus court passage en mer et contournent les continents."));
  Label(Anno1800IslandTool.Core.Localization.TextCatalog.T("Route à mettre en évidence"));panel.Children.Add(routeChoice);routeChoice.SelectionChanged+=(_,_)=>{endpointToPlace=0;selectedWaypoint=draggedWaypoint=-1;DrawOverlay();if(editingRoute&&!restoringRouteHistory)MakeAutomaticRouteEditable();};
  editRouteButton.Content=T("Modifier la route sélectionnée");panel.Children.Add(editRouteButton);
  editRouteButton.Click+=(_,_)=>{if(routeChoice.SelectedItem is not RouteChoice choice||choice.Id==0){status.Text=T("Sélectionnez une destination pour modifier son trajet.");return;}endpointToPlace=0;editingRoute=!editingRoute;if(editingRoute)MakeAutomaticRouteEditable();editRouteButton.Background=editingRoute?Brushes.LightGreen:SystemColors.ControlBrush;view.Cursor=editingRoute?Cursors.Cross:Cursors.Arrow;};
  foreach(var item in new[]{(Text:"Placer le départ",Mode:1),(Text:"Placer l’arrivée",Mode:2)}){
   var place=new Button{Content=T(item.Text),Margin=new Thickness(4)};panel.Children.Add(place);
   place.Click+=(_,_)=>{
    if(routeChoice.SelectedItem is not RouteChoice choice||choice.Id==0){status.Text=T("Sélectionnez une destination pour modifier son trajet.");return;}
    editingRoute=true;MakeAutomaticRouteEditable();endpointToPlace=item.Mode;
    editRouteButton.Background=Brushes.LightGreen;view.Cursor=Cursors.Cross;
    status.Text=T("Cliquez sur la carte, y compris en mer, pour placer l’extrémité. Échap annule.");
   };
  }
  removeWaypointButton.Content=T("Supprimer le point sélectionné");panel.Children.Add(removeWaypointButton);panel.Children.Add(selectedWaypointLabel);removeWaypointButton.Click+=(_,_)=>RemoveSelectedWaypoint();
  var undoPoint=new Button{Content=T("Retirer le dernier point"),Margin=new Thickness(4)};panel.Children.Add(undoPoint);undoPoint.Click+=(_,_)=>{if(routeChoice.SelectedItem is RouteChoice choice&&settings.RouteWaypoints.TryGetValue(choice.Id,out var points)&&points.Count>0){RecordRouteEdit();points.RemoveAt(points.Count-1);selectedWaypoint=draggedWaypoint=-1;routeKey=null;DrawOverlay();}};
  var autoRoute=new Button{Content=T("Rétablir le trajet automatique"),Margin=new Thickness(4)};panel.Children.Add(autoRoute);autoRoute.Click+=(_,_)=>{endpointToPlace=0;if(routeChoice.SelectedItem is RouteChoice choice){RecordRouteEdit();settings.RouteWaypoints.Remove(choice.Id);settings.RouteArrivals.Remove(choice.Id);settings.RouteDepartures.Remove(choice.Id);selectedWaypoint=draggedWaypoint=-1;routeKey=null;DrawOverlay();if(editingRoute)MakeAutomaticRouteEditable();}};
  Label(T("Ctrl+Z : annuler une modification de route. Ctrl+Y : la rétablir. Un glissement complet compte comme une seule modification."));
  Label(T("En mode modification, cliquez sur un segment pour insérer un point entre ses voisins. Un clic en dehors du tracé ajoute un point à la fin."));
  Label(T("Glissez les repères Départ et Arrivée pour déplacer les extrémités de la route sélectionnée sans déplacer les comptoirs. Ces positions sont propres à chaque route. Ctrl+Z et Ctrl+Y fonctionnent aussi pour ces points."));
  Label(T("Routes valides ou en erreur : sélectionnez une destination puis Modifier. Cliquez sur un point numéroté pour le sélectionner (orange), glissez-le pour le déplacer ou utilisez Supprimer le point sélectionné / Suppr. Un clic en mer ajoute un point de passage."));
  Label(T("Rouge : trajet en erreur, non exportable. Ajoutez les points dans l’ordre du départ vers l’arrivée. Les terres et les autres comptoirs restent interdits. Échap quitte la modification."));
  PreviewKeyDown+=(_,e)=>{if(editingRoute&&(Keyboard.Modifiers&ModifierKeys.Control)!=0&&Keyboard.FocusedElement is not System.Windows.Controls.Primitives.TextBoxBase&&(e.Key==Key.Z||e.Key==Key.Y)){RestoreRouteEdit(e.Key==Key.Y);e.Handled=true;return;}if(e.Key==Key.Delete&&editingRoute&&view.IsKeyboardFocusWithin){RemoveSelectedWaypoint();e.Handled=true;return;}if(e.Key==Key.Escape&&editingRoute){endpointToPlace=0;editingRoute=false;draggedWaypoint=-1;view.Cursor=Cursors.Arrow;editRouteButton.Background=SystemColors.ControlBrush;e.Handled=true;}};
   Label(Anno1800IslandTool.Core.Localization.TextCatalog.T("Voyages vers les régions principales"));panel.Children.Add(times);Label(Anno1800IslandTool.Core.Localization.TextCatalog.T("Les durées sont calibrées sur les routes vanilla. La vitesse du navire peut modifier le temps réel. Une nouvelle partie est nécessaire."));
  panel.Children.Add(status);panel.Children.Add(accept);var back=new Button{Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Annuler"),IsCancel=true,Margin=new Thickness(4)};panel.Children.Add(back);
  LoadFields();rotation.ValueChanged+=(_,_)=>Refresh();name.TextChanged+=(_,_)=>{};
  regionSizes.SelectionChanged+=(_,_)=>{if(!loading&&regionSizes.SelectedItem is SizeChoice choice)settings.RegionSize=choice.Side;};
  var preview=new Button{Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Voir les îles en 2D"),Margin=new Thickness(4),Padding=new Thickness(8)};panel.Children.Insert(panel.Children.IndexOf(rotation)-1,preview);
  preview.Click+=async(_,_)=>{preview.IsEnabled=false;try{if(!int.TryParse(seed.Text,out int layoutSeed))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("La graine doit être un nombre entier."));settings.LayoutSeed=layoutSeed;await LayoutAsync();var editor=new RegionLayoutWindow(settings,LayoutAsync,world?.Ports.Keys.Where(k=>k!=settings.Guid&&world.Assets[k].Element("Values")?.Element("Session") is not null).Select(k=>new RegionTravelDestination(k,world.Name(k),SessionWorldMap.TravelDirection(new System.Numerics.Vector3((float)settings.X,0,(float)settings.Z),world.Ports[k]))).ToArray(),availableIslands.ToArray()){Owner=this};if(editor.ShowDialog()==true){settings=editor.Result!;LoadFields();}}catch(Exception ex){status.Text=ex.Message;}finally{preview.IsEnabled=true;}};
  var reset=new Button{Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Recentrer la vue 3D"),Margin=new Thickness(4)};panel.Children.Insert(0,reset);reset.Click+=(_,_)=>{cameraTarget=new(4,0,5);cameraDistance=48;cameraYaw=0;cameraPitch=1.05;UpdateCamera();DrawOverlay();};
  view.Focusable=true;
  view.MouseLeftButtonDown+=(_,e)=>{if(world is null)return;view.Focus();if(!editingRoute&&SelectRoute(e.GetPosition(view))){e.Handled=true;return;}if(editingRoute){EditWaypoint(e.GetPosition(view),true);view.CaptureMouse();e.Handled=true;return;}draggingKontor=true;view.CaptureMouse();MoveKontor(e.GetPosition(view));};
  view.MouseLeftButtonUp+=(_,_)=>{waypointGestureRecorded=false;draggedWaypoint=-1;draggingKontor=false;view.ReleaseMouseCapture();};
  view.MouseWheel+=(_,e)=>{cameraDistance=Math.Clamp(cameraDistance*(e.Delta>0?.85:1.18),5,160);UpdateCamera();DrawOverlay();};
  view.MouseDown+=(_,e)=>{if(e.ChangedButton is MouseButton.Right or MouseButton.Middle){pan=e.GetPosition(view);view.CaptureMouse();e.Handled=true;}};view.MouseUp+=(_,e)=>{if(e.ChangedButton is MouseButton.Right or MouseButton.Middle){pan=null;view.ReleaseMouseCapture();e.Handled=true;}};
  view.LostMouseCapture+=(_,_)=>{pan=null;draggingKontor=false;draggedWaypoint=-1;waypointGestureRecorded=false;};
  view.MouseMove+=(_,e)=>{
   var p=e.GetPosition(view);if(editingRoute&&draggedWaypoint>=0&&e.LeftButton==MouseButtonState.Pressed){EditWaypoint(p,false);return;}if(draggingKontor&&e.LeftButton==MouseButtonState.Pressed){MoveKontor(p);return;}if(pan is not Point old)return;
   if(e.MiddleButton==MouseButtonState.Pressed)
   {var right=new Vector3D(Math.Cos(cameraYaw),0,-Math.Sin(cameraYaw));var forward=new Vector3D(Math.Sin(cameraYaw),0,Math.Cos(cameraYaw));double scale=cameraDistance/Math.Max(1,view.ActualWidth);cameraTarget+=right*((p.X-old.X)*scale)+forward*((old.Y-p.Y)*scale);}
   else if(e.RightButton==MouseButtonState.Pressed){cameraYaw+=(p.X-old.X)*.008;cameraPitch=Math.Clamp(cameraPitch+(p.Y-old.Y)*.008,.15,1.52);}
   pan=p;UpdateCamera();DrawOverlay();
  };
  view.SizeChanged+=(_,_)=>DrawOverlay();Closed+=(_,_)=>cancel.Cancel();
  accept.Click+=async(_,_)=>{settings.Name=name.Text.Trim();int.TryParse(guid.Text,out int id);settings.Guid=id;int.TryParse(seed.Text,out int number);settings.LayoutSeed=number;var error=settings.Validate(islandGuid);if(error is not null){status.Text=error;return;}if((world!.AssetIds.Contains(id)||world.AssetIds.Contains(id+1))&&!(world.ModOrigins.ContainsKey(id)&&world.Assets[id].Element("Values")?.Element("Standard")?.Element("Name")?.Value=="IslandTool.Session."+id)){status.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Ces GUID sont déjà utilisés par le jeu ou un mod.");return;}if(world.Ports.Where(p=>p.Key!=id).Select(p=>p.Value).Any(p=>Vector2.Distance(new(p.X,p.Z),new((float)settings.X,(float)settings.Z))<.7f)){status.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Éloignez le comptoir des entrées existantes.");return;}try{accept.IsEnabled=false;await LayoutAsync();Result=settings.Copy();DialogResult=true;}catch(Exception ex){status.Text=ex.Message;}finally{accept.IsEnabled=true;}};
  var loadingContent=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,Width=540};
  loadingContent.Children.Add(new TextBlock{Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Travail en cours"),Foreground=Brushes.White,FontSize=24,Margin=new Thickness(0,0,0,16)});
  loadingContent.Children.Add(loadingStatus);
  loadingContent.Children.Add(new ProgressBar{IsIndeterminate=true,Height=10,Margin=new Thickness(0,20,0,12)});
  var cancelLoading=new Button{Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Annuler"),HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(16,6,16,6)};
  cancelLoading.Click+=(_,_)=>Close();loadingContent.Children.Add(cancelLoading);
  loadingPanel.Children.Add(loadingContent);Grid.SetColumnSpan(loadingPanel,2);Panel.SetZIndex(loadingPanel,100);layout.Children.Add(loadingPanel);
  Loaded+=async(_,_)=>{scroll.IsEnabled=false;try{await LoadAsync();}finally{scroll.IsEnabled=true;}};
 }
 sealed record SizeChoice(int Side,string Name);
 void LoadFields(){routeKey=null;loading=true;settings.RegionSize=Math.Min(settings.RegionSize,CustomSessionSettings.MaximumRegionSize);name.Text=settings.Name;guid.Text=settings.Guid>0?settings.Guid.ToString():"";seed.Text=settings.LayoutSeed.ToString();rotation.Value=settings.Rotation;regionSizes.SelectedItem=regionSizes.Items.Cast<SizeChoice>().FirstOrDefault(m=>m.Side==settings.RegionSize);loading=false;}
 async Task LoadAsync()
 {
  try
  {
   await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle);
   var game=RdaGameResources.SavedGameFolder();if(string.IsNullOrWhiteSpace(game))throw new InvalidOperationException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Configurez le dossier du jeu avant de créer une région."));
   var progress=new Progress<string>(s=>{status.Text=s;loadingStatus.Text=s;});var tools=await new IslandToolInstaller().EnsureAsync(Path.Combine(AppContext.BaseDirectory,"tools"),progress,cancel.Token);
   string root=await CustomSessionExport.PrepareAsync(new IslandToolProcess(tools,Environment.ProcessPath),game,Path.Combine(RdaGameResources.WorkspaceFolder,"session-worldmap"),progress,cancel.Token);
   world=await Task.Run(()=>new SessionWorldMap(GameIslandCatalog.SafePath(root,RandomIslandIntegration.AssetsPath),GameIslandCatalog.SafePath(root,SessionWorldMap.WorldFile)),cancel.Token);
   await Task.Run(()=>SessionModDiscovery.Apply(world,SessionModDiscovery.Roots(game)),cancel.Token);
   routeChoice.ItemsSource=new[]{new RouteChoice(0,Anno1800IslandTool.Core.Localization.TextCatalog.T("Toutes les régions"))}.Concat(world.Ports.Keys.Where(id=>world.Assets[id].Element("Values")?.Element("Session") is not null).Select(id=>new RouteChoice(id,world.Name(id)))).ToArray();routeChoice.SelectedIndex=0;

   loadingStatus.Text=status.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Construction de la vue du monde…");
   await CustomSessionExport.PreparePreviewAsync(new IslandToolProcess(tools,Environment.ProcessPath),game,root,progress,cancel.Token);
   var dataRoot=Path.Combine(root,"data");
   world.Navigation=await Task.Run(()=>WorldSeaNavigation.Load(dataRoot,cancel.Token),cancel.Token);
   var scene=await Task.Run(()=>ReadModels(dataRoot,"data/graphics/ui/3d_objects/world_map/world_map_01.cfg",cancel.Token),cancel.Token);
   mapSurface=scene;viewport.Children.Add(new ModelVisual3D{Content=scene});viewport.Children.Add(new ModelVisual3D{Content=new AmbientLight(Colors.White)});
   foreach(int id in world.Ports.Keys.Where(id=>world.Assets[id].Element("Values")?.Element("Session") is not null))
   {
    try{
    string file=world.Model(id);var roots=world.ModOrigins.TryGetValue(id,out var modRoot)?new[]{Path.Combine(modRoot,"data")}:Array.Empty<string>();
    var model=await Task.Run(()=>ReadModels(dataRoot,file,cancel.Token,roots),cancel.Token);
    var p=world.Ports[id];var q=world.Orientations[id];
    var group=new Model3DGroup();group.Children.Add(model);var transform=new Transform3DGroup();transform.Children.Add(new RotateTransform3D(new QuaternionRotation3D(new System.Windows.Media.Media3D.Quaternion(q.X,q.Y,q.Z,q.W))));transform.Children.Add(new TranslateTransform3D(p.X,p.Y,p.Z));group.Transform=transform;viewport.Children.Add(new ModelVisual3D{Content=group});
    }catch(Exception ex) when(ex is IOException or InvalidDataException){world.Diagnostics.Add(Anno1800IslandTool.Core.Localization.TextCatalog.F($"Aperçu du comptoir {id} indisponible : {ex.Message}"));}

   }
   kontor=await Task.Run(()=>ReadModels(dataRoot,world.Model(CustomSessionExport.BaseSession(region)),cancel.Token),cancel.Token);viewport.Children.Add(selected);accept.IsEnabled=true;status.Text=Anno1800IslandTool.Core.Localization.TextCatalog.F($"Carte prête : {world.ModOrigins.Count} sessions de mods détectées.\n")+string.Join("\n",world.Diagnostics);Refresh();
  }
  catch(OperationCanceledException){}
  catch(Exception ex){status.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Impossible de charger la carte : ")+ex.Message;accept.IsEnabled=false;}
  finally
  {
   // Keep the loading panel until WPF has laid out and rendered the scene.
   await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle);
   loadingPanel.Visibility=Visibility.Collapsed;
  }
 }
 async Task<IReadOnlyList<CustomRegionLayout.Slot>> LayoutAsync(CustomSessionSettings? edited=null)
 {
  if(!int.TryParse(seed.Text,out int number))throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("La graine doit être un nombre entier."));
  if(!int.TryParse(guid.Text,out int id)||id<=0)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Saisissez un GUID de région valide."));
  var layoutSettings=edited??settings;layoutSettings.Guid=id;if(edited is null){layoutSettings.LayoutSeed=number;layoutSettings.Name=name.Text.Trim();}
  world?.SetMaritimeFace(layoutSettings);
  availableIslands.Clear();
  var records=new Dictionary<string,(string Label,int Width)>();
  if(!string.IsNullOrEmpty(existingMod))
  {
   var tools=await new IslandToolInstaller().EnsureAsync(Path.Combine(AppContext.BaseDirectory,"tools"),null,cancel.Token);
   var process=new IslandToolProcess(tools,Environment.ProcessPath);
   string scratch=Path.Combine(Path.GetTempPath(),"islandtool-region-preview-"+System.Guid.NewGuid().ToString("N"));Directory.CreateDirectory(scratch);
   try
   {
    using var zip=File.Exists(existingMod)?ZipFile.OpenRead(existingMod):null;
    var assetEntry=zip?.Entries.FirstOrDefault(e=>e.FullName.Replace('\\','/').EndsWith(RandomIslandIntegration.AssetsPath,StringComparison.OrdinalIgnoreCase));
    string? prefix=assetEntry is null?null:assetEntry.FullName[..^RandomIslandIntegration.AssetsPath.Length];
    XDocument? assets=null;
    if(assetEntry is not null){using var stream=assetEntry.Open();assets=XDocument.Load(stream);}
    else if(zip is null){string file=GameIslandCatalog.SafePath(existingMod,RandomIslandIntegration.AssetsPath);if(File.Exists(file))assets=XDocument.Load(file);}
    foreach(var island in assets?.Descendants("RandomIsland")??[])
    {
     string label=island.Element("AllowedIslandTemplateLabel")?.Value??"";
     if(island.Element("IslandRegion")?.Value!=region)continue;
     string key=island.Parent?.Element("Standard")?.Element("GUID")?.Value??"";if(key==islandGuid.ToString())continue;
     string relative=Path.ChangeExtension(island.Element("FilePath")?.Value??throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Île du mod sans fichier.")),"a7minfo").Replace('\\','/');
     string info=Path.Combine(scratch,"island.a7minfo");
     if(zip is not null){var entry=zip.Entries.FirstOrDefault(e=>e.FullName.Replace('\\','/').Equals(prefix+relative,StringComparison.OrdinalIgnoreCase))??throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Dimensions de l’île absentes du mod : ")+relative);entry.ExtractToFile(info,true);}
     else File.Copy(GameIslandCatalog.SafePath(existingMod,relative),info,true);
     await process.FileDbAsync(scratch,["decompress","-f",info,"-i",Path.Combine(tools.Formats,"a7minfo.xml"),"-y"],cancel.Token);
     int width=new Anno1800IslandTool.Formats.Readers.IslandRootReader().Read(File.ReadAllText(Path.ChangeExtension(info,"xml"))).MapSize;
     if(int.TryParse(key,out var candidateGuid))availableIslands.Add(new(candidateGuid,island.Parent?.Element("Standard")?.Element("Name")?.Value??key,island.Element("FilePath")!.Value.Replace('\\','/'),width));
     if(IslandTemplatePools.LayoutLabelForAsset(label,layoutSettings) is string pool && !layoutSettings.FixedIslands.Any(i=>i.Guid.ToString()==key))records[key]=(pool,width);
    }
   }
   finally{Directory.Delete(scratch,true);}
  }
  if(currentIslandPath.Length>0)availableIslands.Add(new(islandGuid,currentIslandName,currentIslandPath,terrainSize));
  var currentPool = IslandTemplatePools.LayoutLabel(terrainSize,activeSize,layoutSettings);
  if(currentIslandPath.Length>0)CustomRegionLayout.PrepareExportedIsland(layoutSettings,new(islandGuid,currentIslandName,currentIslandPath,terrainSize),currentPool);
  foreach(var chosen in layoutSettings.FixedIslands.ToArray()){var candidate=availableIslands.LastOrDefault(i=>i.Guid==chosen.Guid)??throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Île fixe absente du mod sélectionné : ")+chosen.Name);layoutSettings.FixedIslands[layoutSettings.FixedIslands.IndexOf(chosen)]=candidate;}
  if(!layoutSettings.FixedIslands.Any(i=>i.Guid==islandGuid))records[islandGuid.ToString()]=(currentPool,terrainSize);
  var groups=records.Values.GroupBy(r=>r.Label).ToArray();
  var footprints=groups.ToDictionary(g=>g.Key,g=>g.Max(r=>r.Width));var counts=groups.ToDictionary(g=>g.Key,g=>g.Count());
  return await Task.Run(()=>{var plan=CustomRegionLayout.Plan(layoutSettings,footprints,counts);if(layoutSettings.EnableShipPoint)RegionNavigation.Spawn(layoutSettings,plan);return plan;},cancel.Token);
 }
 static string Kontor(int id)=>"data/graphics/ui/3d_objects/world_map/"+(id switch{180025=>"world_map_kontor_colony.cfg",110934=>"world_map_kontor_moderate_2.cfg",180045=>"world_map_kontor_colony_03.cfg",112132=>"world_map_kontor_colony_02.cfg",_=>"world_map_kontor_moderate.cfg"});
 static Model3DGroup ReadModels(string root,string file,CancellationToken token,IReadOnlyList<string>? resourceRoots=null)
 {
  var group=new Model3DGroup();using var decoder=new GamePreviewDdsReader();var meshes=new Dictionary<string,PreviewRdmMesh>();var textures=new Dictionary<string,Brush>();
  foreach(var part in PreviewSceneReader.Model(root,file,token,resourceRoots:resourceRoots))
  {
   if(Path.GetFileName(part.Mesh) is "world_water.rdm" or "world_cloud.rdm")continue;
   token.ThrowIfCancellationRequested();if(!meshes.TryGetValue(part.Mesh,out var raw))meshes[part.Mesh]=raw=part.GeneratedMesh??PreviewRdmReader.ReadAll(File.ReadAllBytes(part.Mesh));
   Brush brush=new SolidColorBrush(Color.FromRgb((byte)(Math.Clamp(part.Color.X,0,1)*210),(byte)(Math.Clamp(part.Color.Y,0,1)*200),(byte)(Math.Clamp(part.Color.Z,0,1)*170)));
   if(part.Diffuse is string texture){if(!textures.TryGetValue(texture,out brush!)){var pixels=decoder.Read(texture,1,1024);for(int i=0;i<pixels.Rgba.Length;i+=4)(pixels.Rgba[i],pixels.Rgba[i+2])=(pixels.Rgba[i+2],pixels.Rgba[i]);var bitmap=BitmapSource.Create(pixels.Width,pixels.Height,96,96,PixelFormats.Bgra32,null,pixels.Rgba,pixels.Width*4);bitmap.Freeze();brush=new ImageBrush(bitmap);brush.Freeze();textures[texture]=brush;}}
   var mesh=new MeshGeometry3D();foreach(var v in raw.Positions){var p=Vector3.Transform(v,part.Transform);mesh.Positions.Add(new(p.X,p.Y,p.Z));}foreach(var uv in raw.Uvs)mesh.TextureCoordinates.Add(new(uv.X,uv.Y));
   foreach(var range in raw.Parts.Where(p=>p.Material==part.Material))for(int i=range.Start;i<range.Start+range.Count;i++)mesh.TriangleIndices.Add(raw.Indices[i]);
   var material=new DiffuseMaterial(brush);group.Children.Add(new GeometryModel3D(mesh,material){BackMaterial=material});
  }
  if(group.Children.Count==0)throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Modèle absent : ")+file);group.Freeze();return group;
 }
 void Refresh()
 {
  if(loading||world is null)return;settings.Rotation=rotation.Value;
  if(kontor is not null){var group=new Model3DGroup();group.Children.Add(kontor);var transform=new Transform3DGroup();transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new(0,1,0),settings.Rotation)));transform.Children.Add(new TranslateTransform3D(settings.X,-.18,settings.Z));group.Transform=transform;selected.Content=group;}
  coordinates.Text=$"X {settings.X:F2} · Z {settings.Z:F2} · {settings.Rotation:F0}°";DrawOverlay();
 }
 void DrawOverlay()
 {
  if(world is null||loading||view.ActualWidth<=0)return;overlay.Children.Clear();departureHit=arrivalHit=Rect.Empty;
  SessionWorldMap.Route[] routes;try{var key=$"{settings.Guid}|{settings.X:R}|{settings.Z:R}|{settings.Rotation:R}|{world.Navigation is not null}";if(routeKey!=key){routeErrors.Clear();cachedRoutes=world.Routes(settings,(id,error)=>routeErrors[id]=error);routeKey=key;}routes=cachedRoutes;accept.IsEnabled=routeErrors.Count==0;status.Text=routeErrors.Count>0?string.Join("\n",routeErrors.Values):Anno1800IslandTool.Core.Localization.TextCatalog.T("Toutes les routes maritimes sont accessibles.");}catch(InvalidDataException ex){status.Text=ex.Message;accept.IsEnabled=false;return;}var main=routes.Where(r=>world.Assets[r.Destination].Element("Values")?.Element("Session") is not null).ToArray();
  foreach(var route in main)foreach(var lane in new[]{route.Points,route.ReturnPoints}){var line=new Polyline{Stroke=routeChoice.SelectedItem is RouteChoice chosen&&chosen.Id==route.Destination?Brushes.Cyan:Brushes.Gold,StrokeThickness=routeChoice.SelectedItem is RouteChoice selectedRoute&&selectedRoute.Id==route.Destination?4:2.5,StrokeDashArray=new DoubleCollection{4,3},Opacity=.85};foreach(var p in lane)line.Points.Add(Screen(p));overlay.Children.Add(line);var endpoint=Screen(route.Points[^1]);var dot=new Ellipse{Width=6,Height=6,Fill=line.Stroke};Canvas.SetLeft(dot,endpoint.X-3);Canvas.SetTop(dot,endpoint.Y-3);overlay.Children.Add(dot);}
  foreach(var failure in routeErrors){if(!world.Ports.ContainsKey(failure.Key))continue;
   var line=new Polyline{Stroke=Brushes.Red,StrokeThickness=routeChoice.SelectedItem is RouteChoice choice&&choice.Id==failure.Key?5:3,StrokeDashArray=new DoubleCollection{2,2}};
   var points=new[]{DeparturePoint(failure.Key)}.Concat((settings.RouteWaypoints.GetValueOrDefault(failure.Key)??new()).Select(p=>new Vector3((float)p.X,-.18f,(float)p.Z))).Append(ArrivalPoint(failure.Key));foreach(var p in points)line.Points.Add(Screen(p));overlay.Children.Add(line);
  }
  if(routeChoice.SelectedItem is RouteChoice active&&settings.RouteWaypoints.TryGetValue(active.Id,out var waypoints))for(int i=0;i<waypoints.Count;i++){var p=Screen(new((float)waypoints[i].X,-.18f,(float)waypoints[i].Z));var dot=new Border{Background=i==selectedWaypoint?Brushes.Orange:Brushes.White,BorderBrush=Brushes.DarkBlue,BorderThickness=new Thickness(2),Padding=new Thickness(3),Child=new TextBlock{Text=(i+1).ToString(),Foreground=Brushes.Black}};Canvas.SetLeft(dot,p.X-8);Canvas.SetTop(dot,p.Y-8);overlay.Children.Add(dot);}
  if(editingRoute&&routeChoice.SelectedItem is RouteChoice arrivalChoice&&arrivalChoice.Id!=0&&world.Ports.ContainsKey(arrivalChoice.Id))
  {
   var ap=Screen(ArrivalPoint(arrivalChoice.Id));int count=settings.RouteWaypoints.GetValueOrDefault(arrivalChoice.Id)?.Count??0;
   var marker=new Border{Background=selectedWaypoint==count?Brushes.Orange:Brushes.LightGreen,BorderBrush=Brushes.DarkBlue,BorderThickness=new Thickness(2),Padding=new Thickness(4),Child=new TextBlock{Text=T("Arrivée"),Foreground=Brushes.Black}};Canvas.SetLeft(marker,ap.X-8);Canvas.SetTop(marker,ap.Y-8);overlay.Children.Add(marker);marker.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));arrivalHit=new Rect(ap.X-12,ap.Y-12,Math.Max(28,marker.DesiredSize.Width+8),Math.Max(28,marker.DesiredSize.Height+8));
   var dp=Screen(DeparturePoint(arrivalChoice.Id));var departureMarker=new Border{Background=selectedWaypoint==count+1?Brushes.Orange:Brushes.LightGreen,BorderBrush=Brushes.DarkBlue,BorderThickness=new Thickness(2),Padding=new Thickness(4),Child=new TextBlock{Text=T("Départ"),Foreground=Brushes.Black}};Canvas.SetLeft(departureMarker,dp.X-8);Canvas.SetTop(departureMarker,dp.Y-8);overlay.Children.Add(departureMarker);departureMarker.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));departureHit=new Rect(dp.X-12,dp.Y-12,Math.Max(28,departureMarker.DesiredSize.Width+8),Math.Max(28,departureMarker.DesiredSize.Height+8));
  }
  foreach(var id in world.Ports.Keys.Where(id=>world.Assets[id].Element("Values")?.Element("Session") is not null)){var p=Screen(world.Ports[id]);var label=new TextBlock{Text=world.Name(id),Foreground=Brushes.White,Background=new SolidColorBrush(Color.FromArgb(160,15,30,35)),Padding=new Thickness(3)};Canvas.SetLeft(label,p.X+8);Canvas.SetTop(label,p.Y+8);overlay.Children.Add(label);}
  var mark=Screen(new((float)settings.X,(float)SurfaceHeight(settings.X,settings.Z),(float)settings.Z));var circle=new Ellipse{Width=18,Height=18,Stroke=Brushes.Gold,StrokeThickness=3};Canvas.SetLeft(circle,mark.X-9);Canvas.SetTop(circle,mark.Y-9);overlay.Children.Add(circle);
  removeWaypointButton.IsEnabled=routeChoice.SelectedItem is RouteChoice selected&&settings.RouteWaypoints.TryGetValue(selected.Id,out var editable)&&selectedWaypoint>=0&&selectedWaypoint<editable.Count;
  selectedWaypointLabel.Text=editingRoute&&routeChoice.SelectedItem is RouteChoice dc&&selectedWaypoint==(settings.RouteWaypoints.GetValueOrDefault(dc.Id)?.Count??0)+1?T("Départ"):editingRoute&&routeChoice.SelectedItem is RouteChoice ac&&selectedWaypoint>=0&&selectedWaypoint==(settings.RouteWaypoints.GetValueOrDefault(ac.Id)?.Count??0)?T("Arrivée"):removeWaypointButton.IsEnabled?Anno1800IslandTool.Core.Localization.TextCatalog.F($"Point sélectionné : {selectedWaypoint+1}"):T("Cliquez sur un point numéroté pour le sélectionner.");
  times.Text=string.Join("\n",main.Select(r=>$"{world.Name(r.Destination)} : {r.Duration/60000}:{r.Duration/1000%60:00}"));
 }
 static string T(string text)=>Anno1800IslandTool.Core.Localization.TextCatalog.T(text);
 sealed record RouteEditState(Dictionary<int,List<RegionRoutePoint>> Points,Dictionary<int,RegionRoutePoint> Arrivals,Dictionary<int,RegionRoutePoint> Departures,int Destination,int Selected);
 readonly List<RouteEditState> routeUndo=new(),routeRedo=new();
 bool waypointGestureRecorded,restoringRouteHistory;
 RouteEditState CaptureRouteState()=>new(settings.RouteWaypoints.ToDictionary(p=>p.Key,p=>p.Value.ToList()),new(settings.RouteArrivals),new(settings.RouteDepartures),(routeChoice.SelectedItem as RouteChoice)?.Id??0,selectedWaypoint);
 void RecordRouteEdit()
 {
  routeUndo.Add(CaptureRouteState());if(routeUndo.Count>100)routeUndo.RemoveAt(0);routeRedo.Clear();
 }
 void RestoreRouteEdit(bool redo)
 {
  endpointToPlace=0;
  var source=redo?routeRedo:routeUndo;var target=redo?routeUndo:routeRedo;if(source.Count==0)return;
  var state=source[^1];source.RemoveAt(source.Count-1);target.Add(CaptureRouteState());
  settings.RouteArrivals=new(state.Arrivals);settings.RouteDepartures=new(state.Departures);
  settings.RouteWaypoints=state.Points.ToDictionary(p=>p.Key,p=>p.Value.ToList());
  restoringRouteHistory=true;
  try{routeChoice.SelectedItem=routeChoice.Items.Cast<RouteChoice>().FirstOrDefault(c=>c.Id==state.Destination);}
  finally{restoringRouteHistory=false;}
  selectedWaypoint=state.Selected;draggedWaypoint=-1;waypointGestureRecorded=false;view.ReleaseMouseCapture();routeKey=null;DrawOverlay();
 }
 Vector3 DeparturePoint(int destination)
 {
  if(settings.RouteDepartures.TryGetValue(destination,out var p))return new((float)p.X,-.18f,(float)p.Z);
  return cachedRoutes.FirstOrDefault(r=>r.Destination==destination)?.Points.FirstOrDefault()??world!.Dock(settings);
 }
 Vector3 ArrivalPoint(int destination)
 {
  if(settings.RouteArrivals.TryGetValue(destination,out var p))return new((float)p.X,-.18f,(float)p.Z);
  return cachedRoutes.FirstOrDefault(r=>r.Destination==destination)?.Points.LastOrDefault()??world!.Dock(destination);
 }
 void MakeAutomaticRouteEditable()
 {
  if(routeChoice.SelectedItem is not RouteChoice choice||choice.Id==0||settings.RouteWaypoints.ContainsKey(choice.Id))return;
  var route=cachedRoutes.FirstOrDefault(r=>r.Destination==choice.Id);if(route is null)return;
  // Edit the center path, not the densely sampled, offset traffic lanes.
  // Only the actual departure and arrival quays remain fixed endpoints.
  settings.RouteWaypoints[choice.Id]=route.CenterPoints.Skip(1).SkipLast(1).Select(p=>new RegionRoutePoint(p.X,p.Z)).ToList();
  selectedWaypoint=draggedWaypoint=-1;routeKey=null;DrawOverlay();
 }
 void RemoveSelectedWaypoint()
 {
  if(routeChoice.SelectedItem is not RouteChoice choice||!settings.RouteWaypoints.TryGetValue(choice.Id,out var points)||selectedWaypoint<0||selectedWaypoint>=points.Count)return;
  RecordRouteEdit();points.RemoveAt(selectedWaypoint);selectedWaypoint=draggedWaypoint=-1;routeKey=null;DrawOverlay();
 }
 bool SelectRoute(Point pointer)
 {
  if(world is null)return false;double nearest=7;int? target=null;
  var paths=cachedRoutes.Select(r=>(r.Destination,Points:r.Points.AsEnumerable())).Concat(routeErrors.Keys.Where(world.Ports.ContainsKey).Select(id=>(id,Points:new[]{DeparturePoint(id)}.Concat((settings.RouteWaypoints.GetValueOrDefault(id)??new()).Select(p=>new Vector3((float)p.X,-.18f,(float)p.Z))).Append(ArrivalPoint(id)))));
  foreach(var (id,path) in paths){var points=path.Select(Screen).ToArray();for(int i=1;i<points.Length;i++){var delta=points[i]-points[i-1];double t=delta.LengthSquared>0?Math.Clamp(System.Windows.Vector.Multiply(pointer-points[i-1],delta)/delta.LengthSquared,0,1):0;double distance=(pointer-(points[i-1]+delta*t)).Length;if(distance>nearest)continue;nearest=distance;target=id;}}
  if(target is null)return false;routeChoice.SelectedItem=routeChoice.Items.Cast<RouteChoice>().FirstOrDefault(c=>c.Id==target);return true;
 }
 int WaypointInsertionIndex(Point pointer,int destination,List<RegionRoutePoint> points)
 {
  if(world is null)return points.Count;
  var segments=cachedRoutes.FirstOrDefault(r=>r.Destination==destination)?.WaypointSegments;
  if(segments is null||segments.Length!=points.Count+1)
  {
   var anchors=new[]{DeparturePoint(destination)}.Concat(points.Select(p=>new Vector3((float)p.X,-.18f,(float)p.Z))).Append(ArrivalPoint(destination)).ToArray();
   segments=Enumerable.Range(0,anchors.Length-1).Select(i=>new[]{anchors[i],anchors[i+1]}).ToArray();
  }
  double nearest=12;int insertion=points.Count;
  for(int index=0;index<segments.Length;index++)for(int j=1;j<segments[index].Length;j++)
  {
   var a=Screen(segments[index][j-1]);var b=Screen(segments[index][j]);var delta=b-a;
   if(delta.LengthSquared<.0001)continue;
   double t=Math.Clamp(System.Windows.Vector.Multiply(pointer-a,delta)/delta.LengthSquared,0,1);
   double distance=(pointer-(a+delta*t)).Length;
   if(distance>=nearest)continue;nearest=distance;insertion=index;
  }
  return insertion;
 }
 void EditWaypoint(Point pointer,bool pick)
 {
  if(world is null||routeChoice.SelectedItem is not RouteChoice choice||choice.Id==0)return;
  if(!settings.RouteWaypoints.TryGetValue(choice.Id,out var points))settings.RouteWaypoints[choice.Id]=points=new();
  if(pick&&endpointToPlace!=0){waypointGestureRecorded=false;draggedWaypoint=selectedWaypoint=points.Count+(endpointToPlace==1?1:0);endpointToPlace=0;}
  else if(pick){waypointGestureRecorded=false;if(departureHit.Contains(pointer)){draggedWaypoint=selectedWaypoint=points.Count+1;DrawOverlay();return;}if(arrivalHit.Contains(pointer)){draggedWaypoint=selectedWaypoint=points.Count;DrawOverlay();return;}draggedWaypoint=points.FindIndex(p=>(Screen(new((float)p.X,-.18f,(float)p.Z))-pointer).Length<16);if(draggedWaypoint>=0){selectedWaypoint=draggedWaypoint;DrawOverlay();return;}}
  var basis=Basis();double tangent=Math.Tan(camera.FieldOfView*Math.PI/360);
  var ray=basis.Forward+basis.Right*((1-2*pointer.X/view.ActualWidth)*tangent)+basis.Up*((view.ActualHeight-2*pointer.Y)/view.ActualWidth*tangent);
  if(ray.Y>=-.0001)return;var position=camera.Position+ray*((-.18-camera.Position.Y)/ray.Y);var point=new RegionRoutePoint(position.X,position.Z);
  if(draggedWaypoint==points.Count+1){if(!waypointGestureRecorded){RecordRouteEdit();waypointGestureRecorded=true;}settings.RouteDepartures[choice.Id]=point;selectedWaypoint=draggedWaypoint;routeKey=null;DrawOverlay();return;}
  if(draggedWaypoint==points.Count){if(!waypointGestureRecorded){RecordRouteEdit();waypointGestureRecorded=true;}settings.RouteArrivals[choice.Id]=point;selectedWaypoint=draggedWaypoint;routeKey=null;DrawOverlay();return;}
  if(draggedWaypoint<0){if(!pick||points.Count>=4096)return;RecordRouteEdit();waypointGestureRecorded=true;draggedWaypoint=WaypointInsertionIndex(pointer,choice.Id,points);points.Insert(draggedWaypoint,point);}else {if(points[draggedWaypoint]==point)return;if(!waypointGestureRecorded){RecordRouteEdit();waypointGestureRecorded=true;}points[draggedWaypoint]=point;}
  selectedWaypoint=draggedWaypoint;routeKey=null;DrawOverlay();
 }
 double SurfaceHeight(double x,double z)
 {
  double height=0;if(mapSurface is null)return height;
  foreach(var model in mapSurface.Children.OfType<GeometryModel3D>())if(model.Geometry is MeshGeometry3D mesh)
   for(int i=0;i+2<mesh.TriangleIndices.Count;i+=3)
   {
    var a=mesh.Positions[mesh.TriangleIndices[i]];var b=mesh.Positions[mesh.TriangleIndices[i+1]];var c=mesh.Positions[mesh.TriangleIndices[i+2]];
    if(x<Math.Min(a.X,Math.Min(b.X,c.X))||x>Math.Max(a.X,Math.Max(b.X,c.X))||z<Math.Min(a.Z,Math.Min(b.Z,c.Z))||z>Math.Max(a.Z,Math.Max(b.Z,c.Z)))continue;
    double det=(b.Z-c.Z)*(a.X-c.X)+(c.X-b.X)*(a.Z-c.Z);if(Math.Abs(det)<.000001)continue;
    double u=((b.Z-c.Z)*(x-c.X)+(c.X-b.X)*(z-c.Z))/det;double v=((c.Z-a.Z)*(x-c.X)+(a.X-c.X)*(z-c.Z))/det;
    if(u>=0&&v>=0&&u+v<=1)height=Math.Max(height,u*a.Y+v*b.Y+(1-u-v)*c.Y);
   }
  return height;
 }
 void UpdateCamera()
 {
  var offset=new Vector3D(Math.Sin(cameraYaw)*Math.Cos(cameraPitch),Math.Sin(cameraPitch),Math.Cos(cameraYaw)*Math.Cos(cameraPitch))*cameraDistance;
  camera.Position=cameraTarget+offset;camera.LookDirection=-offset;camera.UpDirection=new(0,1,0);
 }
 (Vector3D Forward,Vector3D Right,Vector3D Up) Basis()
 {
  var forward=camera.LookDirection;forward.Normalize();var right=Vector3D.CrossProduct(forward,camera.UpDirection);right.Normalize();var up=Vector3D.CrossProduct(right,forward);return(forward,right,up);
 }
 Point Screen(Vector3 p)
 {
  var basis=Basis();var v=new Point3D(p.X,p.Y,p.Z)-camera.Position;double depth=Vector3D.DotProduct(v,basis.Forward);if(depth<.01)return new(-10000,-10000);
  double scale=view.ActualWidth/(2*Math.Tan(camera.FieldOfView*Math.PI/360)*depth);
  return new(view.ActualWidth/2-Vector3D.DotProduct(v,basis.Right)*scale,view.ActualHeight/2-Vector3D.DotProduct(v,basis.Up)*scale);
 }
 void MoveKontor(Point p)
 {
  if(view.ActualWidth<=0||view.ActualHeight<=0)return;var basis=Basis();double tangent=Math.Tan(camera.FieldOfView*Math.PI/360);
  var ray=basis.Forward+basis.Right*((1-2*p.X/view.ActualWidth)*tangent)+basis.Up*((view.ActualHeight-2*p.Y)/view.ActualWidth*tangent);
  if(ray.Y>=-.0001)return;double t=(-.18-camera.Position.Y)/ray.Y;var position=camera.Position+ray*t;
  for(int i=0;i<2;i++){t=(SurfaceHeight(position.X,position.Z)-camera.Position.Y)/ray.Y;position=camera.Position+ray*t;}
  settings.X=Math.Clamp(position.X,-40,40);settings.Z=Math.Clamp(position.Z,-40,40);Refresh();
 }
 static IEnumerable<CustomSessionSettings> ReadSessions(string? mod)
 {
  if(mod is null)return [];try
  {
   if(Directory.Exists(mod)){var current=GameModPayload.Sessions(File.ReadAllText(Path.Combine(mod,"modinfo.json")));if(current.Length>0)return current;string dir=Path.Combine(mod,"_anno1800islandtool","sessions");return Directory.Exists(dir)?Directory.GetFiles(dir,"*.json").Select(p=>JsonSerializer.Deserialize<CustomSessionSettings>(File.ReadAllText(p))!).ToArray():[];}
   using var zip=ZipFile.OpenRead(mod);var info=zip.Entries.SingleOrDefault(e=>e.FullName.EndsWith("modinfo.json"));if(info is not null){using var reader=new StreamReader(info.Open());var current=GameModPayload.Sessions(reader.ReadToEnd());if(current.Length>0)return current;}return zip.Entries.Where(e=>e.FullName.Replace('\\','/').Contains("_anno1800islandtool/sessions/")&&e.FullName.EndsWith(".json")).Select(e=>{using var stream=e.Open();return JsonSerializer.Deserialize<CustomSessionSettings>(stream)!;}).ToArray();
  }
  catch(Exception ex)when(ex is IOException or JsonException){return [];}
 }
}
