using System.Windows;
using System.Windows.Controls;
namespace Anno1800IslandTool.UI;

internal sealed class QuitConfirmationWindow : Window
{
    public QuitConfirmationWindow()
    {
        Title = UiLocalizationManager.T("Quitter le programme");
        Width = 510; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = UserProfile.L("Quitter sans sauvegarder les modifications en cours ? Le dernier ZIP enregistré sera conservé.", "Quit without saving current changes? The last saved ZIP will be kept.", "Ohne Speichern der aktuellen Änderungen beenden? Das zuletzt gespeicherte ZIP bleibt erhalten."), TextWrapping = TextWrapping.Wrap });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,20,0,0) };
        var yes = new Button { Content = UserProfile.L("Quitter sans sauvegarder", "Quit without saving", "Ohne Speichern beenden"), MinWidth = 85, Padding = new Thickness(10,5,10,5), Margin = new Thickness(0,0,10,0) };
        var no = new Button { Content = UserProfile.L("Annuler", "Cancel", "Abbrechen"), MinWidth = 85, Padding = new Thickness(10,5,10,5), IsCancel = true, IsDefault = true };
        yes.Click += (_, _) => DialogResult = true;
        no.Click += (_, _) => DialogResult = false;
        buttons.Children.Add(yes); buttons.Children.Add(no); panel.Children.Add(buttons); Content = panel;
        Loaded += (_, _) => no.Focus();
    }
}
