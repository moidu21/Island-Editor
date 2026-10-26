using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Anno1800IslandTool.UI;

/// <summary>An editor surface owned by the workspace, with explicit lifetime.</summary>
public class WorkspaceView : UserControl
{
    public event EventHandler? Activated;
    public event EventHandler? Deactivated;
    public event EventHandler? StateChanged;
    public bool IsActive => IsVisible && (Window.GetWindow(this)?.IsActive ?? false);
    public WindowState WindowState => Window.GetWindow(this)?.WindowState ?? WindowState.Normal;
    private Window? eventOwner;
    public WorkspaceView()
    {
        Loaded+=(_,_)=>
        {
            if(eventOwner is not null)return;
            eventOwner=Window.GetWindow(this);
            if(eventOwner is null)return;
            eventOwner.Activated+=OwnerActivated;
            eventOwner.Deactivated+=OwnerDeactivated;
            eventOwner.StateChanged+=OwnerStateChanged;
            OwnerActivated(this,EventArgs.Empty);
        };
        IsVisibleChanged+=(_,_)=> { if(IsVisible)OwnerActivated(this,EventArgs.Empty);else OwnerDeactivated(this,EventArgs.Empty); };
    }
    private void OwnerActivated(object? s,EventArgs e) { if(IsVisible)Activated?.Invoke(this,e); }
    private void OwnerDeactivated(object? s,EventArgs e) => Deactivated?.Invoke(this,e);
    private void OwnerStateChanged(object? s,EventArgs e) => StateChanged?.Invoke(this,e);
    public Window? Owner { get; set; }
    public string Title { get; set; } = "Édition";
    public bool IsClosed { get; private set; }
    public event EventHandler? Closed;
    public event CancelEventHandler? Closing;
    public bool RequiresExplicitApply { get; protected set; }
    private bool settingsChanged;
    protected void TrackSettingsChanges()
    {
        RequiresExplicitApply=true;
        AddHandler(System.Windows.Controls.Primitives.ToggleButton.CheckedEvent, new RoutedEventHandler(SettingsChanged));
        AddHandler(System.Windows.Controls.Primitives.ToggleButton.UncheckedEvent, new RoutedEventHandler(SettingsChanged));
        AddHandler(System.Windows.Controls.Primitives.RangeBase.ValueChangedEvent, new RoutedPropertyChangedEventHandler<double>((s,e)=>SettingsChanged(s,e)));
        AddHandler(TextBox.TextChangedEvent, new TextChangedEventHandler((s,e)=>SettingsChanged(s,e)));
    }
    private void SettingsChanged(object sender, RoutedEventArgs e) { if(IsLoaded)settingsChanged=true; }
    public virtual Task<bool> CommitForNavigationAsync()
    {
        if(RequiresExplicitApply && settingsChanged)
        {
            MessageBox.Show(this,Anno1800IslandTool.Core.Localization.TextCatalog.T("Appliquez vos réglages au projet, ou utilisez Fermer pour les abandonner avant de changer d’outil."),Anno1800IslandTool.Core.Localization.TextCatalog.T("Réglages en cours"),MessageBoxButton.OK,MessageBoxImage.Information);
            return Task.FromResult(false);
        }
        return Task.FromResult(true);
    }
    private bool? result;
    public bool? DialogResult { get=>result; set { result=value; Close(); } }
    public static implicit operator Window(WorkspaceView view) => Window.GetWindow(view) ?? view.Owner ?? Application.Current.MainWindow;
    public void Show() => ((MainWindow)Application.Current.MainWindow).ShowWorkspaceView(this);
    public bool? ShowDialog() { Show(); return null; }
    public void Activate() => Focus();
    public void Close()
    {
        if(IsClosed)return;
        var args=new CancelEventArgs(); OnClosing(args); if(args.Cancel)return;
        IsClosed=true; OnClosed(EventArgs.Empty);
    }
    protected virtual void OnClosing(CancelEventArgs e) => Closing?.Invoke(this,e);
    protected virtual void OnClosed(EventArgs e)
    {
        if(eventOwner is not null)
        {
            eventOwner.Activated-=OwnerActivated;eventOwner.Deactivated-=OwnerDeactivated;eventOwner.StateChanged-=OwnerStateChanged;
            eventOwner=null;
        }
        Closed?.Invoke(this,e);
    }
}
