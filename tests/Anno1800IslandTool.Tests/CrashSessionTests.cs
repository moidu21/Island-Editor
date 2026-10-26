using Anno1800IslandTool.Core.Diagnostics;
using Xunit;

namespace Anno1800IslandTool.Tests;

public class CrashSessionTests
{
    private static string Folder()=>Path.Combine(Path.GetTempPath(),"IslandCrashTests",Guid.NewGuid().ToString("N"));
    [Fact]
    public void ReportPreservesExceptionChainVersionAndRecentOperations()
    {
        var folder=Folder();
        using(var s=new CrashSession(folder,"46.186"))
        {
            for(int i=0;i<130;i++)s.Record("operation-"+i);
            Exception error;
            try { throw new InvalidOperationException("outer",new IOException("inner")); } catch(Exception ex) { error=ex; }
            var report=s.WriteReport(error,"test",true);
            Assert.NotNull(report);
            var text=File.ReadAllText(report!);
            Assert.Contains("46.186",text); Assert.Contains("outer",text); Assert.Contains("inner",text);
            Assert.Contains(nameof(ReportPreservesExceptionChainVersionAndRecentOperations),text);
            Assert.Contains("operation-129",text); Assert.DoesNotContain("operation-0\n",text);
            Assert.Contains("Private bytes",text);
        }
        Assert.Empty(Directory.GetFiles(folder,"*.running"));
        Assert.Single(Directory.GetFiles(folder,"report-*.txt"));
    }
    [Fact]
    public void InterruptedJournalIsRecoveredButLiveSessionIsUntouched()
    {
        var folder=Folder(); Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder,"session-old.running"),"last operation: export");
        using var live=new CrashSession(folder,"test");
        Assert.Single(live.RecoveredReports);
        Assert.Contains("Cause unknown",File.ReadAllText(live.RecoveredReports[0]));
        using var second=new CrashSession(folder,"test");
        Assert.Empty(second.RecoveredReports);
        Assert.Equal(2,Directory.GetFiles(folder,"*.running").Length);
        live.Record("still alive");
    }
    [Fact]
    public void UnwritableDestinationFallsBackWithoutThrowing()
    {
        var folder=Folder();Directory.CreateDirectory(folder);
        var blocked=Path.Combine(folder,"file");File.WriteAllText(blocked,"not a directory");
        using var s=new CrashSession(blocked,"test");
        s.Record("operation");
        var report=s.WriteReport(new Exception("failure"),"test",true);
        Assert.NotNull(report);Assert.True(File.Exists(report));
        File.Delete(report!);
    }
    [Fact]
    public void ConcurrentRecordingAndReportsRemainReadable()
    {
        var folder=Folder();using var s=new CrashSession(folder,"test");
        Parallel.For(0,20,i=> { s.Record("step "+i);Assert.NotNull(s.WriteReport(new Exception("problem "+i),"worker",false)); });
        var files=Directory.GetFiles(folder,"report-*.txt");Assert.Equal(20,files.Length);
        Assert.All(files,p=>Assert.Contains("Exception (including inner exceptions)",File.ReadAllText(p)));
    }
}
