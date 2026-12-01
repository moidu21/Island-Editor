using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
namespace Anno1800IslandTool.UI;

/// <summary>Modal, animated progress for CPU work that does not access WPF controls.</summary>
internal static class BusyWork
{
    public static bool IsBusy { get; private set; }

    private static readonly AsyncLocal<object?> OperationContext = new();
    private static object? _operationToken;
    public static bool OwnsOperation => IsBusy && ReferenceEquals(OperationContext.Value, _operationToken) && !_workerRunning;
    private static bool _workerRunning;

    public static T Run<T>(Window owner, Func<T> calculate, [CallerMemberName] string caller = "") => RunCore(owner, calculate, false, caller: caller);
    public static void Run(Window owner, Action calculate, [CallerMemberName] string caller = "") => Run(owner, () => { calculate(); return true; }, caller);

    // Legacy controller callbacks also read WPF settings. Keep these on their
    // dispatcher; their nested CPU jobs reuse the same modal progress window.
    public static T RunOnUi<T>(Window owner, Func<T> apply, [CallerMemberName] string caller = "") => RunCore(owner, apply, true, caller: caller);
    public static void RunOnUi(Window owner, Action apply, [CallerMemberName] string caller = "") => RunOnUi(owner, () => { apply(); return true; }, caller);

    // Completes only after the complete async chain (writes, uploads, refreshes).
    // The modal loop pumps the dispatcher while the editor remains disabled.
    public static void RunOperation(Window owner, Func<Task> apply, [CallerMemberName] string caller = "")
        => RunCore(owner, () => true, true, async () => { await apply(); return true; }, caller);

    private static T WaitForWorker<T>(Func<T> calculate)
    {
        _workerRunning = true;
        try { return WaitForTask(Task.Run(calculate)); }
        finally { _workerRunning = false; }
    }

    private static T WaitForTask<T>(Task<T> task)
    {
        if (!task.IsCompleted)
        {
            var frame = new DispatcherFrame();
            var dispatcher = Dispatcher.CurrentDispatcher;
            _ = task.ContinueWith(_ => dispatcher.BeginInvoke(new Action(() => frame.Continue = false)), TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
        }
        return task.GetAwaiter().GetResult();
    }

    private static T RunCore<T>(Window owner, Func<T> calculate, bool onUi, Func<Task<T>>? completeAsync = null, string caller = "")
    {
        owner.Dispatcher.VerifyAccess();
        if (IsBusy)
        {
            if (!OwnsOperation)
                throw new InvalidOperationException(UiLocalizationManager.T("Un travail est déjà en cours."));
            return completeAsync is not null ? WaitForTask(completeAsync()) : onUi ? calculate() : WaitForWorker(calculate);
        }
        var operation = (completeAsync as Delegate ?? calculate).Method;
        var operationName = caller + " [" + operation.DeclaringType?.FullName + "." + operation.Name + "]";
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        Anno1800IslandTool.Core.Diagnostics.CrashSession.Current?.Record("BusyWork started: " + operationName);
        IsBusy = true;
        _operationToken = new object();
        var windows = Application.Current.Windows.Cast<Window>().ToArray();
        var states = windows.Select(w => (Window: w, Enabled: w.IsEnabled)).ToArray();
        if(Application.Current.MainWindow is MainWindow main && main.IsVisible)
        {
            CancelEventHandler prevent = (_, e) => e.Cancel = true;
            var previousContext=OperationContext.Value;
            try
            {
                main.SetWorkspaceBusy(true, caller == "SaveRecovery");
                foreach(var w in windows) { w.Closing+=prevent; w.IsEnabled=false; }
                main.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
                OperationContext.Value=_operationToken;
                return completeAsync is not null ? WaitForTask(completeAsync()) : onUi ? calculate() : WaitForWorker(calculate);
            }
            finally
            {
                // Drain pending input while the workspace is still disabled.
                main.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                OperationContext.Value=previousContext;
                foreach(var state in states) { state.Window.Closing-=prevent; state.Window.IsEnabled=state.Enabled; }
                main.SetWorkspaceBusy(false);
                IsBusy=false;
                _operationToken=null;
                Anno1800IslandTool.Core.Diagnostics.CrashSession.Current?.Record($"BusyWork ended: {operationName} ({elapsed.ElapsedMilliseconds} ms)");
            }
        }
        var popup = new Window {
            Title = UiLocalizationManager.T("Travail en cours"), Width = 420,
            SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false
        };
        // Hidden GPU controllers are not suitable owners; use the visible active window.
        var visibleOwner = owner.IsVisible ? owner : windows.FirstOrDefault(w => w.IsActive && w.IsVisible)
            ?? windows.LastOrDefault(w => w.IsVisible);
        if (visibleOwner is not null) popup.Owner = visibleOwner;
        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(new TextBlock { Text = UiLocalizationManager.T("Travail en cours"), FontSize = 20, Margin = new Thickness(0,0,0,12) });
        panel.Children.Add(new TextBlock { Text = UiLocalizationManager.T("Veuillez patienter. Les commandes seront disponibles à la fin du calcul."), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 8, Margin = new Thickness(0,20,0,4) });
        popup.Content = panel;
        bool finished = false, started = false;
        T result = default!;
        ExceptionDispatchInfo? error = null;
        CancelEventHandler preventClose = (_, e) => e.Cancel = true;
        popup.Closing += (_, e) => { if (!finished) e.Cancel = true; };
        popup.ContentRendered += async (_, _) => {
            if (started) return;
            started = true;
            try
            {
                if (onUi)
                {
                    var previousContext = OperationContext.Value;
                    OperationContext.Value = _operationToken;
                    try { result = completeAsync is not null ? await completeAsync() : calculate(); }
                    finally { OperationContext.Value = previousContext; }
                }
                else result = await Task.Run(calculate);
            }
            catch (Exception ex) { error = ExceptionDispatchInfo.Capture(ex); }
            finally
            {
                // Drain clicks/keys queued during synchronous UI work while the
                // editor is still disabled, instead of replaying them afterwards.
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                finished = true; popup.Close();
            }
        };
        try
        {
            foreach (var w in windows) { w.Closing += preventClose; w.IsEnabled = false; }
            popup.ShowDialog();
        }
        finally
        {
            foreach (var state in states) { state.Window.Closing -= preventClose; state.Window.IsEnabled = state.Enabled; }
            IsBusy = false;
            _operationToken = null;
            Anno1800IslandTool.Core.Diagnostics.CrashSession.Current?.Record($"BusyWork ended: {operationName} ({elapsed.ElapsedMilliseconds} ms)");
        }
        error?.Throw();
        return result;
    }
}
