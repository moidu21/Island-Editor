using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.UI;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class RecoveryCheckpointTests
{
    [Fact] public void RepeatedTimerAndNavigationDoNotResaveUnchangedDirtyProject()
    {
        var checkpoint = new RecoveryCheckpoint();
        var project = new IslandProject();
        Assert.False(checkpoint.NeedsSave(project));
        project.IsModified = true;
        Assert.True(checkpoint.NeedsSave(project));
        checkpoint.Acknowledge(project);
        for (int i = 0; i < 10; i++) Assert.False(checkpoint.NeedsSave(project));
        Assert.True(project.IsModified);
        project.IsModified = true;
        Assert.True(checkpoint.NeedsSave(project));
    }
    [Fact] public void FailedSaveRemainsEligibleAndNewProjectCannotReuseCheckpoint()
    {
        var checkpoint = new RecoveryCheckpoint();
        var project = new IslandProject { IsModified = true };
        Assert.True(checkpoint.NeedsSave(project));
        Assert.True(checkpoint.NeedsSave(project)); // No acknowledgement after failure.
        checkpoint.Acknowledge(project);
        Assert.True(checkpoint.NeedsSave(new IslandProject { IsModified = true }));
        Assert.False(checkpoint.NeedsSave(null));
    }
    [Fact] public void ExportRegenerationAndUndoDoNotLoseDirtyState()
    {
        var checkpoint = new RecoveryCheckpoint();
        var project = new IslandProject { IsModified = true };
        project.IsModified = true; // Derived data regenerated during export.
        checkpoint.Acknowledge(project);
        Assert.False(checkpoint.NeedsSave(project));
        project.IsModified = false;
        Assert.False(checkpoint.NeedsSave(project));
        project.IsModified = true; // Restore an edited undo snapshot.
        Assert.True(checkpoint.NeedsSave(project));
    }
}
