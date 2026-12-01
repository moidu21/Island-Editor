using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using Anno1800IslandTool.UI;
class Program
{
 [STAThread] static void Main()
 {
  var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
  var window=new MainWindow();app.MainWindow=window;
  const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
  var method=typeof(MainWindow).GetMethod("CloseWorkspaceWithoutSaving",flags)!;
  var views=(List<WorkspaceView>)typeof(MainWindow).GetField("workspaceViews",flags)!.GetValue(window)!;
  var order=new List<int>();var first=new Probe(1,order);var second=new Probe(2,order);views.Add(first);views.Add(second);
  var recovery=new DispatcherTimer();var pending=new DispatcherTimer();recovery.Start();pending.Start();
  typeof(MainWindow).GetField("recoveryTimer",flags)!.SetValue(window,recovery);typeof(MainWindow).GetField("pendingRecovery",flags)!.SetValue(window,pending);
  bool cancel=true;second.Closing+=(_,e)=>e.Cancel=cancel;
  if((bool)method.Invoke(window,null)!)throw new Exception("Cancelled close accepted");
  if((bool)typeof(MainWindow).GetProperty("IsExitingWithoutSaving",flags)!.GetValue(window)!)throw new Exception("Exit flag stuck after cancellation");
  if(first.IsClosed || second.IsClosed)throw new Exception("View lost on cancellation");
  cancel=false;
  if(!(bool)method.Invoke(window,null)!)throw new Exception("Close failed");
  if(!order.SequenceEqual(new[]{2,1}))throw new Exception("Cleanup not in reverse order");
  if(recovery.IsEnabled || pending.IsEnabled)throw new Exception("Recovery still scheduled");
  if(first.Commits!=0 || second.Commits!=0)throw new Exception("Committed discarded work");
  Console.WriteLine("PASS discard closes views in reverse order, releases resources, skips commits, stops recovery; cancellation preserves views and clears exit state.");
 }
 sealed class Probe(int id,List<int> order):WorkspaceView
 {
  public int Commits;
  public override Task<bool> CommitForNavigationAsync(){Commits++;throw new Exception("Unexpected validation/export");}
  protected override void OnClosed(EventArgs e){order.Add(id);base.OnClosed(e);}
 }
}
