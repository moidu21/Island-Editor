namespace Anno1800IslandTool.Core.Models;
public sealed class WorldMachineReliefState
{
 public string SourcePath {get;set;}="_anno1800islandtool/world-machine/island_relief.png";
 public int Width {get;set;} public int Height {get;set;}
 public double ScaleMetres {get;set;}=460.8;
 public double SeaOffsetMetres {get;set;}=-20;
 public string Orientation {get;set;}="rows:+Z;columns:+X;endpoints;bilinear";
 public ushort[] Samples {get;set;}=[];
}
