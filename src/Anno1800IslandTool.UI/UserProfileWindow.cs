using Anno1800IslandTool.Core;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Anno1800IslandTool.Pipeline.Services;
namespace Anno1800IslandTool.UI;
internal static class UserProfile
{
    public static string Name { get; private set; } = Load();
    public static bool RecoveryEnabled { get; private set; } = LoadRecoveryPreference();
    private static bool LoadRecoveryPreference()
    {
        try { return PortablePreferences.Default.Get("RecoveryEnabled", true); }
        catch { return true; }
    }
    public static void SaveRecoveryPreference(bool enabled)
    {
        PortablePreferences.Default.Set("RecoveryEnabled", enabled);
        RecoveryEnabled = enabled;
    }
    public static string L(string fr, string en, string de) => UiLocalizationManager.CurrentLanguage switch
    { UiLanguage.French => fr, UiLanguage.German => de, _ => en };
    private static string Load()
    {
        try { return IslandAuthor.Validate(PortablePreferences.Default.Get("UserName", "")); } catch { return ""; }
    }
    public static void Save(string name)
    {
        name = IslandAuthor.Validate(name);
        PortablePreferences.Default.Set("UserName", name);
        Name = name;
    }
}
internal sealed class UserProfileWindow : Window
{
    public UserProfileWindow()
    {
        Title = UserProfile.L("Nom d’utilisateur", "User name", "Benutzername");
        Width = 510; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var panel = new StackPanel { Margin = new Thickness(22) };
        panel.Children.Add(new TextBlock { Text = UserProfile.L(
            "Ce nom identifie vos îles dans le jeu. Il est mémorisé et reste modifiable dans la barre latérale.",
            "This name identifies your islands in the game. It is remembered and can be changed in the sidebar.",
            "Dieser Name kennzeichnet Ihre Inseln im Spiel. Er wird gespeichert und kann in der Seitenleiste geändert werden."), TextWrapping = TextWrapping.Wrap });
        var input = new TextBox { Text = UserProfile.Name, Margin = new Thickness(0,14,0,8), MaxLength = 64, MinHeight = 30 };
        panel.Children.Add(input);
        panel.Children.Add(new TextBlock { Text = UserProfile.L("1–64 lettres, chiffres, espaces, tirets ou _. Aucun / ni \\.", "1–64 letters, digits, spaces, hyphens or _. No / or \\.", "1–64 Buchstaben, Ziffern, Leerzeichen, Bindestriche oder _. Kein / oder \\."), TextWrapping = TextWrapping.Wrap });
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = System.Windows.Media.Brushes.Firebrick, Margin = new Thickness(0,8,0,8) };
        panel.Children.Add(error);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 90, Margin = new Thickness(4) };
        ok.Click += (_, _) => { try { UserProfile.Save(input.Text); DialogResult = true; } catch (Exception ex) { error.Text = ex.Message; } };
        buttons.Children.Add(ok);
        buttons.Children.Add(new Button { Content = UserProfile.L("Annuler", "Cancel", "Abbrechen"), IsCancel = true, MinWidth = 90, Margin = new Thickness(4) });
        panel.Children.Add(buttons); Content = panel;
        Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
    }
}
