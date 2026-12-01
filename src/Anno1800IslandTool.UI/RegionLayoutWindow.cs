using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
namespace Anno1800IslandTool.UI;
internal sealed class RegionLayoutWindow:Window
{
 public CustomSessionSettings? Result {get;private set;}
 CustomSessionSettings settings;readonly Func<CustomSessionSettings,Task<IReadOnlyList<CustomRegionLayout.Slot>>> generate;
 readonly Canvas canvas=new(){Background=new SolidColorBrush(Color.FromRgb(19,49,65)),ClipToBounds=true};
 readonly ScrollViewer mapScroll=new(){HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
 readonly Viewbox mapView=new(){Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top};
 double mapZoom=1;Point? mapPan;double panX,panY;
 readonly TextBlock zoomLabel=new(){VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,8,0)};
 readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,8)};
 readonly ComboBox merchants=new(){Width=300};readonly CheckBox pirates=new(){Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Île pirate"),Margin=new Thickness(18,0,0,0)};
 readonly ComboBox destination=new(){Width=240,DisplayMemberPath="Name"},exitDirection=new(){Width=150};
 readonly IReadOnlyList<RegionTravelDestination> destinations;bool placingShip;
 readonly ComboBox modIslands=new(){Width=300};readonly Button addIsland=new(){Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Ajouter en fixe"),Margin=new Thickness(8,0,0,0)};
 readonly Button addMerchant=new(){Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Ajouter"),Margin=new Thickness(8,0,0,0)};
 readonly Button apply=new(){Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Appliquer la disposition"),Padding=new Thickness(12,6,12,6),IsEnabled=false};
 readonly Button remove=new(){Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Retirer l’emplacement sélectionné"),IsEnabled=false,Margin=new Thickness(12,0,0,0)};string? selection;
 List<CustomRegionLayout.Slot> slots=new();bool updating=true,busy;Border? dragged;CustomRegionLayout.Slot? original;Point grab;
 public RegionLayoutWindow(CustomSessionSettings source,Func<CustomSessionSettings,Task<IReadOnlyList<CustomRegionLayout.Slot>>> plan,IReadOnlyList<RegionTravelDestination>? travel=null,IReadOnlyList<RegionFixedIsland>? islands=null)
 {
  settings=source.Copy();settings.EnableShipPoint=true;destinations=travel??Array.Empty<RegionTravelDestination>();
  if(settings.MerchantCount>0){var legacy=settings.Biome=="Colony01"?new[]{"isabel"}:new[]{"blake","eli","kahina"};for(int i=0;i<Math.Min(settings.MerchantCount,legacy.Length);i++){if(!settings.Merchants.Contains(legacy[i]))settings.Merchants.Add(legacy[i]);var old=settings.IslandPositions.FindIndex(p=>p.Id=="ThirdParty:"+i);if(old>=0)settings.IslandPositions[old]=settings.IslandPositions[old] with{Id="merchant:"+legacy[i]+":0"};}settings.MerchantCount=0;}
  generate=plan;Title=Anno1800IslandTool.Core.Localization.TextCatalog.T("Disposition des îles — vue 2D");Width=1000;Height=900;MinWidth=700;MinHeight=650;WindowStartupLocation=WindowStartupLocation.CenterOwner;
  var root=new DockPanel{Margin=new Thickness(16)};Content=root;
  var header=new StackPanel();DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
  header.Children.Add(new TextBlock{Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Glissez les îles pour les déplacer. Les positions sont alignées sur la grille du jeu.\nLes carrés représentent l’emprise maximale du terrain, pas les côtes. Une marge de navigation doit rester libre entre les îles."),TextWrapping=TextWrapping.Wrap});
  var islandOptions=new WrapPanel{Margin=new Thickness(0,12,0,8)};header.Children.Add(islandOptions);islandOptions.Children.Add(new TextBlock{Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Îles du mod (fixes) : "),VerticalAlignment=VerticalAlignment.Center});modIslands.ItemsSource=islands??Array.Empty<RegionFixedIsland>();modIslands.SelectedIndex=0;islandOptions.Children.Add(modIslands);islandOptions.Children.Add(addIsland);
  header.Children.Add(new TextBlock{Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Modèle et position fixes ; fertilités et emplacements de ressources tirés par le jeu. Les ressources déjà imposées dans le fichier de l’île restent imposées. Seules les îles du même biome sont proposées."),TextWrapping=TextWrapping.Wrap});
  addIsland.Click+=async(_,_)=>{if(busy||modIslands.SelectedItem is not RegionFixedIsland island)return;if(settings.FixedIslands.Any(i=>i.Guid==island.Guid)){status.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Cette île est déjà présente en fixe.");return;}var previous=settings.Copy();
   if(island.Width==768){
    SavePositions();
    CustomRegionLayout.EnsureExportedIslandFixed(settings,island,IslandTemplatePools.SharedLabel);
   }else settings.FixedIslands.Add(island);if(!await Rebuild()){settings=previous;apply.IsEnabled=slots.Count>0;}};
  var options=new WrapPanel{Margin=new Thickness(0,12,0,8)};header.Children.Add(options);options.Children.Add(new TextBlock{Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Îles de marchands : "),VerticalAlignment=VerticalAlignment.Center});
  merchants.ItemsSource=RegionMerchants.All;merchants.SelectedIndex=0;options.Children.Add(merchants);options.Children.Add(addMerchant);options.Children.Add(pirates);pirates.IsEnabled=CustomRegionLayout.SupportsPirates(settings.Biome);
  header.Children.Add(new TextBlock{Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Choisissez plusieurs marchands, un par un, dans tous les biomes. Les îles DLC nécessitent le DLC correspondant. La présence des personnages hors de leur région habituelle reste à vérifier en jeu."),TextWrapping=TextWrapping.Wrap});
  addMerchant.Click+=async(_,_)=>{if(busy||merchants.SelectedItem is not RegionMerchants.Merchant merchant)return;if(settings.Merchants.Contains(merchant.Id)){status.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Ce marchand est déjà présent.");return;}var previous=settings.Copy();settings.Merchants.Add(merchant.Id);if(!await Rebuild()){settings=previous;apply.IsEnabled=slots.Count>0;}};
  var reset=new Button{Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Réinitialiser les positions"),Margin=new Thickness(12,0,0,0)};options.Children.Add(reset);options.Children.Add(remove);
  remove.Click+=async(_,_)=>{if(busy||selection is null)return;var fixedIsland=settings.FixedIslands.FirstOrDefault(i=>i.SlotId==selection);
   var previous=settings.Copy();
   bool wasFixed=fixedIsland!=null && settings.FixedIslands.Remove(fixedIsland);var merchant=RegionMerchants.FromSlot(selection);if(merchant is not null)settings.Merchants.Remove(merchant.Id);var removed=slots.First(s=>s.Id==selection);slots.Remove(removed);SavePositions();
   if(wasFixed){
    if(fixedIsland!.Width==768 && !settings.FixedIslands.Any(i=>i.Width==768))
     settings.IslandPositions.Add(new(IslandTemplatePools.SharedLabel+":0",removed.X,removed.Y));
    if(!await Rebuild()){settings=previous;await Rebuild();}return;
   }Draw();status.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Emplacement retiré. Vous pouvez maintenant ajouter ou déplacer une île.");};
  reset.Click+=async(_,_)=>{if(busy)return;settings.IslandPositions.Clear();settings.PreserveLayout=false;await Rebuild();};
  pirates.Click+=async(_,_)=>await ChangeNpcs();
  var navigation=new WrapPanel{Margin=new Thickness(0,6,0,6)};header.Children.Add(navigation);
  var spawnButton=new Button{Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Placer le point de départ des bateaux"),Margin=new Thickness(0,0,8,0)};navigation.Children.Add(spawnButton);
  spawnButton.Click+=(_,_)=>{placingShip=true;canvas.Cursor=Cursors.Cross;status.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Cliquez en mer pour choisir le point de départ des bateaux du gabarit. Échap annule le placement.");};
  var autoSpawn=new Button{Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Choisir automatiquement le point de départ"),Margin=new Thickness(0,0,8,0)};navigation.Children.Add(autoSpawn);autoSpawn.Click+=(_,_)=>{settings.ShipSpawn=null;placingShip=false;canvas.Cursor=Cursors.Arrow;Draw();};
  header.Children.Add(new TextBlock{Text=T("Le repère bleu indique le point de départ des bateaux défini dans la carte. Le placement manuel permet de le choisir en mer ; le choix automatique trouve une position libre. Cela ne crée pas de navire et ne fixe pas l’arrivée de tous les bateaux entre régions."),TextWrapping=TextWrapping.Wrap});
  navigation.Children.Add(new TextBlock{Text=T("Destination : "),VerticalAlignment=VerticalAlignment.Center});
  destination.ItemsSource=destinations;navigation.Children.Add(destination);
  navigation.Children.Add(new TextBlock{Text=T("Sortie : "),VerticalAlignment=VerticalAlignment.Center});
  exitDirection.ItemsSource=RegionNavigation.Directions.ToDictionary(d=>d,d=>DirectionName(d));exitDirection.DisplayMemberPath="Value";exitDirection.SelectedValuePath="Key";navigation.Children.Add(exitDirection);
  destination.SelectionChanged+=(_,_)=>{if(destination.SelectedItem is RegionTravelDestination d){updating=true;exitDirection.SelectedValue=RegionNavigation.Exit(settings,d.Id,d.Direction);updating=false;Draw();}};
  exitDirection.SelectionChanged+=(_,_)=>{if(updating||destination.SelectedItem is not RegionTravelDestination d||exitDirection.SelectedValue is not string direction)return;settings.ExitDirections[d.Id]=direction;Draw();};
  var autoRoutes=new Button{Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Sorties automatiques"),Margin=new Thickness(8,0,0,0)};navigation.Children.Add(autoRoutes);autoRoutes.Click+=(_,_)=>{settings.ExitDirections.Clear();if(destination.SelectedItem is RegionTravelDestination d){updating=true;exitDirection.SelectedValue=d.Direction;updating=false;}Draw();};
  header.Children.Add(new TextBlock{Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Sortie par destination : direction native du jeu (Nord-Ouest, Nord-Est, Sud-Ouest ou Sud-Est). Cliquez sur un repère de bord pour changer la direction sélectionnée. Le point bateau du gabarit ne force pas l’arrivée de tous les transferts ni la création de navires."),TextWrapping=TextWrapping.Wrap});
  canvas.PreviewMouseLeftButtonDown+=(_,e)=>{if(!placingShip||busy)return;e.Handled=true;var p=e.GetPosition(canvas);var point=new Anno1800IslandTool.Core.Models.RegionShipPoint((int)Math.Round(p.X/8)*8,(int)Math.Round(p.Y/8)*8);if(!RegionNavigation.Safe(point,slots,settings.RegionSize)||!RegionNavigation.NearEdge(point,settings.RegionSize)){status.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Point bateau invalide : choisissez la mer près d’un bord, à distance des îles.");return;}settings.ShipSpawn=point;placingShip=false;canvas.Cursor=Cursors.Arrow;Draw();status.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Point de départ enregistré.");};
  var footer=new StackPanel();DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);footer.Children.Add(status);
  footer.Children.Add(new TextBlock{Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Bleu : small · Vert : medium · Orange : large · Violet : 768 · Doré : marchand · Rouge : pirate\nBord blanc : pool de vos îles. Les îles exactes des pools sont choisies par la graine de la partie."),TextWrapping=TextWrapping.Wrap});
  var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,10,0,0)};footer.Children.Add(buttons);buttons.Children.Add(new Button{Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Annuler"),IsCancel=true,Margin=new Thickness(8,0,8,0),Padding=new Thickness(12,6,12,6)});buttons.Children.Add(apply);
  apply.Click+=(_,_)=>{try{RegionNavigation.Spawn(settings,slots);SavePositions();Result=settings.Copy();DialogResult=true;}catch(Exception ex){status.Text=ex.Message;}};
  var zoomBar=new WrapPanel{Margin=new Thickness(0,6,0,6)};header.Children.Add(zoomBar);
  void ZoomButton(string title,Action action){var button=new Button{Content=title,Padding=new Thickness(10,3,10,3),Margin=new Thickness(0,0,6,0)};button.Click+=(_,_)=>action();zoomBar.Children.Add(button);}
  ZoomButton("−",()=>ZoomMap(mapZoom/1.25));zoomBar.Children.Add(zoomLabel);ZoomButton("+",()=>ZoomMap(mapZoom*1.25));ZoomButton(T("Voir toute la carte"),()=>{mapZoom=1;ResizeMap();mapScroll.ScrollToHorizontalOffset(0);mapScroll.ScrollToVerticalOffset(0);});
  zoomBar.Children.Add(new TextBlock{Text=T("Molette : zoom · Bouton central glissé : déplacer la carte · Glisser une île : la déplacer"),VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});
  canvas.Width=canvas.Height=settings.RegionSize;mapView.Child=canvas;mapScroll.Content=mapView;root.Children.Add(mapScroll);
  mapScroll.SizeChanged+=(_,_)=>ResizeMap();
  mapScroll.PreviewMouseWheel+=(_,e)=>{ZoomMap(mapZoom*(e.Delta>0?1.25:.8),e.GetPosition(mapScroll));e.Handled=true;};
  mapScroll.PreviewMouseDown+=(_,e)=>{if(e.ChangedButton!=MouseButton.Middle)return;mapPan=e.GetPosition(mapScroll);panX=mapScroll.HorizontalOffset;panY=mapScroll.VerticalOffset;mapScroll.CaptureMouse();e.Handled=true;};
  mapScroll.PreviewMouseMove+=(_,e)=>{if(mapPan is not Point origin)return;var p=e.GetPosition(mapScroll);mapScroll.ScrollToHorizontalOffset(panX+origin.X-p.X);mapScroll.ScrollToVerticalOffset(panY+origin.Y-p.Y);e.Handled=true;};
  mapScroll.PreviewMouseUp+=(_,e)=>{if(e.ChangedButton!=MouseButton.Middle)return;mapPan=null;mapScroll.ReleaseMouseCapture();e.Handled=true;};mapScroll.LostMouseCapture+=(_,_)=>mapPan=null;
  PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape&&placingShip){placingShip=false;canvas.Cursor=Cursors.Arrow;status.Text=T("Placement du point de départ annulé.");e.Handled=true;}};

  Loaded+=async(_,_)=>{SyncOptions();await Rebuild();if(destinations.Count>0)destination.SelectedIndex=0;};
 }
 static string T(string text)=>Anno1800IslandTool.Core.Localization.TextCatalog.T(text);
 void ResizeMap(){double side=Math.Max(1,Math.Min(mapScroll.ActualWidth-20,mapScroll.ActualHeight-20));mapView.Width=mapView.Height=side*mapZoom;zoomLabel.Text=$"{mapZoom*100:0}%";}
 void ZoomMap(double value,Point? anchor=null){var point=anchor??new Point(mapScroll.ViewportWidth/2,mapScroll.ViewportHeight/2);double before=mapZoom;mapZoom=Math.Clamp(value,1,8);double ratio=mapZoom/before;double x=(mapScroll.HorizontalOffset+point.X)*ratio-point.X,y=(mapScroll.VerticalOffset+point.Y)*ratio-point.Y;ResizeMap();mapScroll.UpdateLayout();mapScroll.ScrollToHorizontalOffset(x);mapScroll.ScrollToVerticalOffset(y);}
 void SyncOptions(){updating=true;pirates.IsChecked=settings.IncludePirates;updating=false;}
 void SavePositions(){settings.PreserveLayout=true;settings.IslandPositions=slots.Select(s=>new RegionIslandPosition(s.Id,s.X,s.Y)).ToList();}
 async Task ChangeNpcs()
 {
  if(updating||busy)return;var previous=settings.Copy();settings.IncludePirates=pirates.IsChecked==true;
  if(!await Rebuild()){settings=previous;SyncOptions();apply.IsEnabled=slots.Count>0;}
 }
 async Task<bool> Rebuild()
 {
  busy=true;modIslands.IsEnabled=addIsland.IsEnabled=false;apply.IsEnabled=false;merchants.IsEnabled=false;addMerchant.IsEnabled=false;pirates.IsEnabled=false;
  try{var result=await generate(settings.Copy());slots=result.ToList();Draw();apply.IsEnabled=true;status.Text=Anno1800IslandTool.Core.Localization.TextCatalog.F($"{settings.RegionSize} × {settings.RegionSize} · Graine {settings.LayoutSeed} · {slots.Count} emplacements");return true;}
  catch(Exception ex){status.Text=ex.Message;return false;}
  finally{busy=false;modIslands.IsEnabled=addIsland.IsEnabled=true;merchants.IsEnabled=true;addMerchant.IsEnabled=true;pirates.IsEnabled=CustomRegionLayout.SupportsPirates(settings.Biome);}
 }
 static string DirectionName(string d)=>d switch{"NorthWest"=>T("Nord-Ouest"),"NorthEast"=>T("Nord-Est"),"SouthWest"=>T("Sud-Ouest"),_=>T("Sud-Est")};
 bool SafeIsland(CustomRegionLayout.Slot moved)=>CustomRegionLayout.CanPlace(moved,slots,settings.RegionSize)&&(settings.ShipSpawn is null||RegionNavigation.Safe(settings.ShipSpawn,slots.Where(s=>s.Id!=moved.Id).Append(moved).ToArray(),settings.RegionSize));
 void Draw()
 {
  canvas.Children.Clear();selection=null;remove.IsEnabled=false;remove.Content=T("Retirer l’emplacement sélectionné");
  foreach(var slot in slots)
  {
   var brush=slot.Category switch{"Small"=>Brushes.SkyBlue,"Medium"=>Brushes.MediumSeaGreen,"768"=>Brushes.MediumPurple,"ThirdParty"=>Brushes.Gold,"Pirate"=>Brushes.IndianRed,_=>Brushes.SandyBrown};
   string label = settings.FixedIslands.FirstOrDefault(i => i.SlotId == slot.Id)?.Name
       ?? RegionMerchants.FromSlot(slot.Id)?.Name
       ?? (slot.Label == IslandTemplatePools.SharedLabel ? T("Île de 768 au hasard") : slot.Category switch
       {
           "ThirdParty" => T("Marchand"),
           "Pirate" => T("Pirate"),
           "Small" => T("Petit emplacement"),
           "Medium" => T("Emplacement moyen"),
           "Large" => T("Grand emplacement"),
           _ => slot.Category
       });
   var block=new Border{Width=slot.Width,Height=slot.Width,Background=brush,BorderBrush=slot.Label.Length>0?Brushes.White:Brushes.DarkSlateGray,BorderThickness=new Thickness(5),Tag=slot.Id,Cursor=Cursors.SizeAll,ToolTip=$"{label} · {slot.Width} × {slot.Width}"};
   block.Child=new TextBlock{Text=label+(slot.Label.StartsWith("fixed:")?"\n"+T("Fixe"):"")+(slot.Label.StartsWith("islandtool_")?"\nMod":""),TextWrapping=TextWrapping.Wrap,FontSize=slot.Category=="ThirdParty"?24:36,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
   Canvas.SetLeft(block,slot.X);Canvas.SetTop(block,slot.Y);canvas.Children.Add(block);
   block.MouseLeftButtonDown+=(_,e)=>{if(busy)return;original=slots.Single(s=>s.Id==(string)block.Tag);selection=original.Id;remove.Content=settings.FixedIslands.Any(i=>i.Width==768 && i.SlotId==original.Id) && settings.FixedIslands.Count(i=>i.Width==768)==1 ? T("Rétablir le tirage 768") : T("Retirer l’emplacement sélectionné");remove.IsEnabled=(settings.FixedIslands.Any(i=>i.SlotId==original.Id) || RegionMerchants.FromSlot(original.Id) is not null || original.Label.Length==0&&original.Category is not ("ThirdParty" or "Pirate"));grab=e.GetPosition(canvas)-new Vector(original.X,original.Y);dragged=block;Panel.SetZIndex(block,1);block.CaptureMouse();e.Handled=true;};
   block.MouseMove+=(_,e)=>{if(dragged!=block||original is null)return;var point=e.GetPosition(canvas);int x=(int)Math.Round((point.X-grab.X)/8)*8,y=(int)Math.Round((point.Y-grab.Y)/8)*8;Canvas.SetLeft(block,x);Canvas.SetTop(block,y);bool valid=SafeIsland(original with{X=x,Y=y});block.Opacity=valid?1:.5;status.Text=valid?$"{label} : {x}, {y}":Anno1800IslandTool.Core.Localization.TextCatalog.T("Position invalide : chevauchement, marge de navigation ou limites de région.");};
   block.MouseLeftButtonUp+=(_,e)=>{if(dragged!=block||original is null)return;var moved=original with{X=(int)Canvas.GetLeft(block),Y=(int)Canvas.GetTop(block)};if(SafeIsland(moved)){slots[slots.FindIndex(s=>s.Id==moved.Id)]=moved;SavePositions();status.Text=Anno1800IslandTool.Core.Localization.TextCatalog.F($"Position enregistrée : {moved.X}, {moved.Y}");}else{Canvas.SetLeft(block,original.X);Canvas.SetTop(block,original.Y);status.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Déplacement refusé : l’île revient à sa position précédente.");}block.Opacity=1;Panel.SetZIndex(block,0);dragged=null;original=null;block.ReleaseMouseCapture();e.Handled=true;};
  }
  try{var spawn=RegionNavigation.Spawn(settings,slots);var marker=new Border{Width=64,Height=64,Background=Brushes.Cyan,Child=new TextBlock{Text="B",FontSize=42,TextAlignment=TextAlignment.Center},ToolTip=Anno1800IslandTool.Core.Localization.TextCatalog.T("Point de départ des bateaux du gabarit — utilisez le bouton de placement pour le déplacer")};Canvas.SetLeft(marker,spawn.X);Canvas.SetTop(marker,spawn.Y);canvas.Children.Add(marker);}catch(Exception ex){status.Text=ex.Message;}
  foreach(var direction in RegionNavigation.Directions){bool east=direction.EndsWith("East"),north=direction.StartsWith("North");var button=new Button{Content=DirectionName(direction),FontSize=34,Width=300,Height=70,Background=destination.SelectedItem is RegionTravelDestination d&&RegionNavigation.Exit(settings,d.Id,d.Direction)==direction?Brushes.LimeGreen:Brushes.LightSlateGray};Canvas.SetLeft(button,east?settings.RegionSize-300:0);Canvas.SetTop(button,north?0:settings.RegionSize-70);button.Click+=(_,_)=>{if(destination.SelectedItem is not RegionTravelDestination selectedDestination)return;settings.ExitDirections[selectedDestination.Id]=direction;updating=true;exitDirection.SelectedValue=direction;updating=false;Draw();};canvas.Children.Add(button);}
 }
}

