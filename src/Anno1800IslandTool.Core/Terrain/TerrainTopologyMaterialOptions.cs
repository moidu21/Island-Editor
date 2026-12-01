namespace Anno1800IslandTool.Core.Terrain;

/// <summary>
/// Règles de peinture basées uniquement sur les variations locales du relief.
/// Aucune altitude absolue n'intervient dans la classification.
/// </summary>
public sealed class TerrainTopologyMaterialOptions
{
    internal SeededBiomeSurface? SeededSurface { get; set; }
    public void UseSurfaceFrom(TerrainTopologyMaterialOptions profile)
    {
        SeededSurface = profile.SeededSurface;
        GroundOnlyPlains = profile.GroundOnlyPlains;
        BareSoilMaterialId = profile.BareSoilMaterialId;
        MudMaterialId = profile.MudMaterialId;
        SnowPatchMaterialId = profile.SnowPatchMaterialId;
        BlendClearingsIntoPlain = profile.BlendClearingsIntoPlain;
        FlatTilingMaterialId = profile.FlatTilingMaterialId;
        FlatTileContrast = profile.FlatTileContrast;
        CellRecipes.Clear();
        foreach (var pair in profile.CellRecipes) CellRecipes.Add(pair.Key, pair.Value);
    }
    public bool NaturalGroundEnabled { get; set; }
    public bool GroundOnlyPlains { get; set; }
    public int SurfaceSeed { get; set; } = 1;
    // Resolved by texture name, never assumed to be slot/ID 8 in custom sets.
    public int? BareSoilMaterialId { get; set; }
    public int? MudMaterialId { get; set; }
    public int? SnowPatchMaterialId { get; set; }
    public bool BlendClearingsIntoPlain { get; set; }
    public float WorldWidth { get; set; }
    public float WorldHeight { get; set; }
    public bool OnlyEmergedLand { get; set; }
    public bool UseNativeCells { get; set; } = true;
    public Dictionary<TerrainTopologyRole, TopologyCellRecipe> CellRecipes { get; } = new();
    public bool RockDetailEnabled { get; set; }
    public int RockDetailMaterialId { get; set; } = 16;
    public int RockDetailStrength { get; set; } = 24;
    public int FlatMaterialId { get; set; } = 2;
    public bool FlatTilingEnabled { get; set; }
    public int FlatTilingMaterialId { get; set; } = 2;
    public int FlatTileSize { get; set; } = 8;
    public int FlatTileContrast { get; set; } = 12;
    public bool FlatTilingOverlayAboveBase { get; set; } = true;
    public int GentleSlopeMaterialId { get; set; } = 2;
    public int SteepSlopeMaterialId { get; set; } = 16;
    public int RidgeMaterialId { get; set; } = 16;
    public int HollowMaterialId { get; set; } = 2;

    public float FlatSlopeMaximum { get; set; } = 0.18f;
    public float SteepSlopeMinimum { get; set; } = 1.15f;
    public float CurvatureSensitivity { get; set; } = 0.35f;
    public int AnalysisRadius { get; set; } = 2;
    public int Strength { get; set; } = TerrainMaterialPackEncoding.MaxPackedSlotValue;
    public bool UseBlend { get; set; }
    public bool PreserveExistingWaterAndBeach { get; set; } = false;
    public int? OpaqueBaseMaterialId { get; set; }
    public HashSet<int> PreservedMaterialIds { get; } = new();

    public int ClampedStrength => TerrainMaterialPackEncoding.ClampSlot(Strength);

    public void Normalize()
    {
        RockDetailStrength = Math.Clamp(RockDetailStrength, 0, 31);
        RockDetailMaterialId = TerrainMaterialPackEncoding.ClampSlot(RockDetailMaterialId);
        FlatTileSize = Math.Clamp(FlatTileSize, 2, 128);
        FlatTileContrast = Math.Clamp(FlatTileContrast, 0, 31);
        FlatTilingMaterialId = TerrainMaterialPackEncoding.ClampSlot(FlatTilingMaterialId);
        FlatSlopeMaximum = Math.Max(0f, float.IsFinite(FlatSlopeMaximum) ? FlatSlopeMaximum : 0.18f);
        SteepSlopeMinimum = Math.Max(FlatSlopeMaximum, float.IsFinite(SteepSlopeMinimum) ? SteepSlopeMinimum : 1.15f);
        CurvatureSensitivity = Math.Max(0.001f, float.IsFinite(CurvatureSensitivity) ? CurvatureSensitivity : 0.35f);
        AnalysisRadius = Math.Clamp(AnalysisRadius, 1, 16);
        Strength = ClampedStrength;
    }
}
