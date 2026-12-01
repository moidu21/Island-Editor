using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Core.Terrain;
namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>Apply biome materials only after source geometry and gameplay heights are rebuilt.</summary>
public static class WorldMachineNaturalGround
{
    public static TerrainMaterialPaintResult Generate(IslandProject project,TerrainMaterialMap map,int seed,bool[]? footprint=null)
    {
        var heights=project.GameData.TerrainHeightMap;
        var options=TerrainTopologyProfile.Create(project.MaterialSet).Options;
        options.NaturalGroundEnabled=true;options.SurfaceSeed=seed;
        options.WorldWidth=options.WorldHeight=project.Root.MapSize;
        options.OnlyEmergedLand=true;
        options.OpaqueBaseMaterialId=TerrainSurfaceUnderlay.FindBaseId(project.MaterialSet);
        bool InFootprint(int x,int y) => ActiveMapGridMaskCodec.IsRootPointActive(footprint!,
            project.Root.ActiveMapGrid,(x+.5)/map.Width*project.Root.MapSize,(y+.5)/map.Height*project.Root.MapSize);
        return TerrainTopologyMaterialPainter.Apply(map,heights,options,out _,
            activeMaterialCellPredicate:footprint is null ? null : InFootprint);
    }
}
