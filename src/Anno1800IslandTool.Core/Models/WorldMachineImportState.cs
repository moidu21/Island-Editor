namespace Anno1800IslandTool.Core.Models;
public sealed class WorldMachineImportState
{
    public WorldMachineReliefState? Relief {get;set;}
    public int? ProceduralGroundSeed {get;set;}
    public bool NativeMaterialBlending {get;set;}
    public bool TemperateReliefTint {get;set;} // Version 46.266 Old World projects
    public bool RegionalReliefTint {get;set;}
    public bool CleanImport {get;set;}
    public string Key {get;set;} = Guid.NewGuid().ToString("N");
    public string SetName {get;set;} = "";
    public string SetText {get;set;} = "";
    public string? SetReference {get;set;}
    public int[] MaterialIds {get;set;} = [];
    public int Size {get;set;}
    public float SeaLevel {get;set;} = 20;
    public string Biome {get;set;} = "";
    public string SourceBiome {get;set;} = "";
    public int Width {get;set;}
    public int Height {get;set;}
    public byte[] BaseColorRgba {get;set;} = [];
    public string Report {get;set;} = "";
}

