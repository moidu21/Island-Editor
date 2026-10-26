using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Anno1800IslandTool.Core.Diagnostics;

/// <summary>Best-effort local diagnostics. Never lets diagnostic I/O break editing.</summary>
public sealed class CrashSession : IDisposable
{
    public static CrashSession? Current { get; set; }
    private readonly object gate = new();
    private readonly Queue<string> actions = new();
    private readonly string header;
    private readonly string sessionId = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N");
    private FileStream? journal;
    private string? journalPath;
    private bool disposed;
    private byte[]? reserve = new byte[256 * 1024];
    public string Folder { get; }
    public List<string> RecoveredReports { get; } = new();

    public CrashSession(string folder, string version, string mode = "Editor")
    {
        Folder = folder;
        header = $"Anno1800IslandTool diagnostic\nVersion: {version}\nSession: {sessionId}\nMode: {mode}\nStarted UTC: {DateTime.UtcNow:O}\nOS: {RuntimeInformation.OSDescription}\nRuntime: {RuntimeInformation.FrameworkDescription}\nArchitecture: {RuntimeInformation.ProcessArchitecture}\nProcessors: {Environment.ProcessorCount}\nPID: {Environment.ProcessId}\nLocal report only. May contain file paths; review before sharing.\n";
        try
        {
            Directory.CreateDirectory(Folder);
            // A live editor retains an exclusive write lock. Do not recover its journal.
            foreach (var path in Directory.EnumerateFiles(Folder,"session-*.running"))
            {
                try
                {
                    using (var old = new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
                    {
                        old.Seek(0,SeekOrigin.End);
                        var suffix=Encoding.UTF8.GetBytes("\nPrevious session interrupted. Cause unknown: crash, forced close or power loss. No exception stack was captured.\n");
                        old.Write(suffix); old.Flush(true);
                    }
                    var recovered=Path.ChangeExtension(path,"interrupted.txt");
                    File.Move(path,recovered); RecoveredReports.Add(recovered);
                }
                catch { /* Active process, or unavailable file. */ }
            }
            journalPath=Path.Combine(Folder,"session-"+sessionId+".running");
            journal=new FileStream(journalPath,FileMode.CreateNew,FileAccess.Write,FileShare.Read);
            Record("Session started");
        }
        catch { }
    }

    public void Record(string action)
    {
        try
        {
            lock(gate)
            {
                if(disposed)return;
                action=action ?? "";
                if(action.Length>1000)action=action[..1000];
                actions.Enqueue($"{DateTime.UtcNow:O} [thread {Environment.CurrentManagedThreadId}] {action}");
                while(actions.Count>100)actions.Dequeue();
                if(journal is not null)
                {
                    var bytes=Encoding.UTF8.GetBytes(header+"\nLast operations:\n"+string.Join("\n",actions));
                    journal.Position=0; journal.Write(bytes); journal.SetLength(bytes.Length); journal.Flush(true);
                }
            }
        }
        catch { }
    }

    public string? WriteReport(Exception exception, string source, bool fatal)
    {
        try
        {
            reserve=null; // Leave a small reserve for low-memory diagnostics.
            string history;
            lock(gate) history=string.Join("\n",actions);
            string memory;
            try { using var p=Process.GetCurrentProcess(); memory=$"Working set: {p.WorkingSet64}\nPrivate bytes: {p.PrivateMemorySize64}\nManaged bytes: {GC.GetTotalMemory(false)}"; }
            catch { memory="Memory counters unavailable"; }
            var text=header+$"\nReport UTC: {DateTime.UtcNow:O}\nSource: {source}\nFatal: {fatal}\nThread: {Environment.CurrentManagedThreadId}\n{memory}\n\nLast operations:\n{history}\n\nException (including inner exceptions):\n{exception}\n";
            var name=$"report-{sessionId}-{Guid.NewGuid():N}.txt";
            foreach(var folder in new[]{Folder,Path.Combine(Path.GetTempPath(),"Anno1800IslandTool","CrashReports")}.Distinct())
            {
                try { Directory.CreateDirectory(folder); var path=Path.Combine(folder,name); using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read); stream.Write(Encoding.UTF8.GetBytes(text)); stream.Flush(true); return path; }
                catch { }
            }
        }
        catch { }
        return null;
    }

    public void Dispose()
    {
        try { lock(gate) { if(disposed)return; disposed=true; journal?.Dispose(); journal=null; if(journalPath is not null)File.Delete(journalPath); } }
        catch { }
    }
}
