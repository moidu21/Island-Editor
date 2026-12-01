using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Anno1800IslandTool.Core.Diagnostics;

namespace Anno1800IslandTool.UI;

public partial class App
{
    private int reportingFatal;
    private readonly bool helperMode=Environment.GetCommandLineArgs().Contains("--filedb-host");
    public App()
    {
        var folder=Path.Combine(AppContext.BaseDirectory,"CrashReports");
        CrashSession.Current=new CrashSession(folder,Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown",helperMode?"FileDB helper":"Editor");
        DispatcherUnhandledException+=(_,e)=>
        {
            e.Handled=true;
            Fatal(e.Exception,"WPF dispatcher");
        };
        AppDomain.CurrentDomain.UnhandledException+=(_,e)=>
            CrashSession.Current?.WriteReport(e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString()),"Unhandled worker exception",e.IsTerminating);
        TaskScheduler.UnobservedTaskException+=(_,e)=>CrashSession.Current?.WriteReport(e.Exception,"Unobserved task",false);
        if(!helperMode)
            EventManager.RegisterClassHandler(typeof(ButtonBase),ButtonBase.ClickEvent,new RoutedEventHandler((sender,_)=>
            {
                if(sender is ButtonBase b)
                {
                    string label=(b as ContentControl)?.Content as string ?? b.Name;
                    CrashSession.Current?.Record("Button: "+label);
                }
            }),true);
    }
    private void Fatal(Exception ex,string source)
    {
        if(Interlocked.Exchange(ref reportingFatal,1)!=0) { Shutdown(1); return; }
        var path=CrashSession.Current?.WriteReport(ex,source,true);
        if(!helperMode)
            MessageBox.Show(Anno1800IslandTool.Core.Localization.TextCatalog.T("Le programme doit se fermer après une erreur.\nLes modifications non enregistrées peuvent être perdues.\n\n")+
                (path is null?Anno1800IslandTool.Core.Localization.TextCatalog.T("Le rapport n’a pas pu être enregistré."):Anno1800IslandTool.Core.Localization.TextCatalog.T("Rapport enregistré ici :\n")+path+Anno1800IslandTool.Core.Localization.TextCatalog.T("\n\nTu peux joindre ce fichier pour demander un diagnostic.")),Anno1800IslandTool.Core.Localization.TextCatalog.T("Rapport de crash"),MessageBoxButton.OK,MessageBoxImage.Error);
        Shutdown(1);
    }
    protected override void OnExit(ExitEventArgs e)
    {
        CrashSession.Current?.Dispose();
        base.OnExit(e);
    }
}
