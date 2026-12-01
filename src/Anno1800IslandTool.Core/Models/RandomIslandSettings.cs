namespace Anno1800IslandTool.Core.Models;
public sealed class RandomIslandSettings
{
 // Opening a game mod retains its identity without reconstructing or replacing its maps.
 public string? SourceModArchive { get; set; }
 public string? SourceIslandPath { get; set; }
 public string? SourceIslandAsset { get; set; }
 public List<string> SourceModRegions { get; set; } = new();
 public CustomSessionSettings? CustomSession { get; set; }
 public bool Configured { get; set; }
 public bool Enabled { get; set; }
 public int Guid { get; set; }
 public string Region { get; set; } = "";
}
