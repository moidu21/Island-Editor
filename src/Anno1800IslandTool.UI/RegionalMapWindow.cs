using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
namespace Anno1800IslandTool.UI;
internal sealed class RegionalMapWindow:Window
{
 readonly RegionalMapEdit edit;readonly Canvas canvas=new(){Background=new SolidColorBrush(Color.FromRgb(19,49,65)),ClipToBounds=true};readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap};readonly Button remove=new(){Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Supprimer la sélection"),IsEnabled=false,Margin=new Thickness(8)};XElement? selected;Border? dragging;Point grab;int oldX,oldY;
 readonly Button randomize=new(){Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Rétablir le tirage 768"),IsEnabled=false,Margin=new Thickness(8)};
 public RegionalMapWindow(RegionalMapEdit edit)
 {
  this.edit=edit;Title=Anno1800IslandTool.Core.Localization.TextCatalog.T("Région adaptée — ")+System.IO.Path.GetFileNameWithoutExtension(edit.Path);Width=1100;Height=850;MinWidth=800;MinHeight=650;WindowStartupLocation=WindowStartupLocation.CenterOwner;
  var root=new DockPanel{Margin=new Thickness(14)};Content=root;var header=new StackPanel();DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
  header.Children.Add(new TextBlock{Text=edit.Path+"\n"+edit.Width+" × "+edit.Height+Anno1800IslandTool.Core.Localization.TextCatalog.T(" — Glissez une île ou un emplacement pour le déplacer. Les zones grises scénarisées sont protégées."),TextWrapping=TextWrapping.Wrap});
  var options=new WrapPanel{Margin=new Thickness(0,10,0,10)};header.Children.Add(options);options.Children.Add(new TextBlock{Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Îles du mod : "),VerticalAlignment=VerticalAlignment.Center});var choices=new ComboBox{Width=350,ItemsSource=edit.Islands,SelectedIndex=0};options.Children.Add(choices);var add=new Button{Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Ajouter en fixe"),Margin=new Thickness(8)};options.Children.Add(add);options.Children.Add(randomize);options.Children.Add(remove);
  add.Click+=(_,_)=>{if(choices.SelectedItem is not RegionFixedIsland island)return;try{edit.Add(island);Draw();status.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Île ajoutée : déplacez-la au besoin. Fertilités et ressources non imposées restent aléatoires.");}catch(Exception ex){status.Text=ex.Message;}};
  randomize.Click+=(_,_)=>{if(selected is null)return;try{edit.UseSharedPool(selected);Draw();status.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Île de 768 au hasard");}catch(Exception ex){status.Text=ex.Message;}};
  remove.Click+=(_,_)=>{if(selected is null)return;try{edit.Remove(selected);Draw();status.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Emplacement supprimé de cette variante.");}catch(Exception ex){status.Text=ex.Message;}};
  var footer=new StackPanel();DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);footer.Children.Add(status);footer.Children.Add(new TextBlock{Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Bleu : pool aléatoire · Vert : île fixe du mod · Orange : île ordinaire fixe · Gris : élément protégé. Les carrés représentent l’emprise complète du terrain."),TextWrapping=TextWrapping.Wrap});
  var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};footer.Children.Add(actions);actions.Children.Add(new Button{Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Annuler l’export"),IsCancel=true,Margin=new Thickness(8),Padding=new Thickness(12,6,12,6)});var apply=new Button{Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Appliquer et continuer"),Margin=new Thickness(8),Padding=new Thickness(12,6,12,6)};actions.Children.Add(apply);apply.Click+=(_,_)=>{try{edit.Validate();DialogResult=true;}catch(Exception ex){status.Text=ex.Message;}};
  canvas.Width=edit.Width;canvas.Height=edit.Height;root.Children.Add(new Viewbox{Child=canvas,Stretch=Stretch.Uniform});Draw();
 }
 void Draw()
 {
  canvas.Children.Clear();selected=null;remove.IsEnabled=randomize.IsEnabled=false;
  foreach(var n in edit.Elements)
  {
   var xy=MapPlacement.Numbers(n.Element("Element")!.Element("Position")!.Value);int size=edit.Size(n);bool movable=edit.Editable(n);var block=new Border{Width=size,Height=size,Background=!movable?Brushes.Gray:RegionalPlacement.Random(n)?Brushes.SkyBlue:edit.Islands.Any(i=>i.Path==n.Element("Element")?.Element("MapFilePath")?.Value)?Brushes.MediumSeaGreen:Brushes.SandyBrown,BorderBrush=Brushes.White,BorderThickness=new Thickness(3),Cursor=movable?Cursors.SizeAll:Cursors.Arrow,ToolTip=edit.Name(n)+" · "+size+" × "+size};block.Child=new TextBlock{Text=edit.Name(n)+(movable?"":Anno1800IslandTool.Core.Localization.TextCatalog.T("\nVerrouillé")),TextWrapping=TextWrapping.Wrap,FontSize=Math.Clamp(size/9,18,40),TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};Canvas.SetLeft(block,xy[0]);Canvas.SetTop(block,xy[1]);canvas.Children.Add(block);
   block.MouseLeftButtonDown+=(_,e)=>{selected=n;remove.IsEnabled=movable;randomize.IsEnabled=edit.CanUseSharedPool(n);status.Text=edit.Name(n)+(movable?"":Anno1800IslandTool.Core.Localization.TextCatalog.T(" — élément scénarisé protégé"));if(!movable)return;oldX=(int)Canvas.GetLeft(block);oldY=(int)Canvas.GetTop(block);grab=e.GetPosition(canvas)-new Vector(oldX,oldY);dragging=block;block.CaptureMouse();Panel.SetZIndex(block,1);e.Handled=true;};
   block.MouseMove+=(_,e)=>{if(dragging!=block)return;var p=e.GetPosition(canvas);int x=(int)Math.Round((p.X-grab.X)/8)*8,y=(int)Math.Round((p.Y-grab.Y)/8)*8;Canvas.SetLeft(block,x);Canvas.SetTop(block,y);block.Opacity=edit.CanMove(n,x,y)?1:.4;};
   block.MouseLeftButtonUp+=(_,e)=>{if(dragging!=block)return;try{edit.Move(n,(int)Canvas.GetLeft(block),(int)Canvas.GetTop(block));status.Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Position enregistrée pour cette variante.");}catch(Exception ex){Canvas.SetLeft(block,oldX);Canvas.SetTop(block,oldY);status.Text=ex.Message;}dragging=null;block.Opacity=1;Panel.SetZIndex(block,0);block.ReleaseMouseCapture();e.Handled=true;};
  }
 }
 public static IReadOnlySet<string> SelectMaps(Window owner,IReadOnlyList<string> paths)
 {
  var window=new Window{Owner=owner,Title=Anno1800IslandTool.Core.Localization.TextCatalog.T("Cartes régionales à visualiser en 2D"),Width=950,Height=600,WindowStartupLocation=WindowStartupLocation.CenterOwner};var root=new DockPanel{Margin=new Thickness(16)};window.Content=root;var label=new TextBlock{Text=Anno1800IslandTool.Core.Localization.TextCatalog.T("Choisissez une ou plusieurs variantes (Ctrl / Maj). Chacune s’ouvrira après sa préparation. Les variantes non sélectionnées conservent leur disposition automatique ou déjà enregistrée."),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};DockPanel.SetDock(label,Dock.Top);root.Children.Add(label);var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};DockPanel.SetDock(actions,Dock.Bottom);root.Children.Add(actions);actions.Children.Add(new Button{Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Annuler l’export"),IsCancel=true,Margin=new Thickness(8)});var ok=new Button{Content=Anno1800IslandTool.Core.Localization.TextCatalog.T("Ouvrir les variantes sélectionnées"),Margin=new Thickness(8)};actions.Children.Add(ok);var list=new ListBox{ItemsSource=paths,SelectionMode=SelectionMode.Extended,SelectedIndex=0};root.Children.Add(list);ok.Click+=(_,_)=>{if(list.SelectedItems.Count>0)window.DialogResult=true;};if(window.ShowDialog()!=true)throw new OperationCanceledException();return list.SelectedItems.Cast<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
 }
}
