#nullable enable
using Anno1800IslandTool.Core.Models;

namespace Anno1800IslandTool.UI;

// A checkpoint is acknowledged only after the recovery archive is installed.
internal sealed class RecoveryCheckpoint
{
    private IslandProject? project;
    private long revision;
    public bool NeedsSave(IslandProject? candidate) => candidate is not null && candidate.IsModified &&
        (!ReferenceEquals(project, candidate) || revision != candidate.ModificationRevision);
    public void Acknowledge(IslandProject saved)
    {
        project = saved;
        revision = saved.ModificationRevision;
    }
}
