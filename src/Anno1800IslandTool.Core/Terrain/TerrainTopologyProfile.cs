using Anno1800IslandTool.Core.Models;
namespace Anno1800IslandTool.Core.Terrain;

public sealed record TopologyCellLayer(int MaterialId, int Minimum, int Maximum, bool FadeOnSlope = false);
public sealed record TopologyCellRecipe(int PrimaryMaterialId, TopologyCellLayer[] Layers, int PrimaryMinimum = 31, int PrimaryMaximum = 31);
internal sealed record SeededBiomeSurface(int Beach, int BeachAccent, int Outcrop, int[] DrawOrder,
    uint RockMask, float[]? RockBySlope, float ReferenceSteepSlope, TemperateMaterials? Temperate = null, int? PlainDetail = null, float OutcropStrength = .80f, float ExposureVariation = .12f, int? Scree = null);
internal sealed record TemperateMaterials(int MeadowEarth, int RockFace, int? SummitRock);

/// <summary>Authored surface combinations by region and scenario. Procedural slopes use
/// the measured rock coverage of ordinary native islands. Texture names resolve local IDs.</summary>
public sealed class TerrainTopologyProfile
{
    public string Label { get; private init; } = Anno1800IslandTool.Core.Localization.TextCatalog.T("Adaptation au jeu de matériaux");
    public bool HasNativeReference { get; private init; }
    public TerrainTopologyMaterialOptions Options { get; private init; } = new();
    public static TerrainTopologyProfile Create(MaterialSetDefinition? set)
    {
        var materials=(set?.Materials ?? new()).Where(m=>m.Type=="0" && m.Id is >=0 and <=31 && !string.IsNullOrWhiteSpace(m.FileName)).ToArray();
        string File(MaterialDefinition m)=>(m.FileName??"").Replace('\\','/').Split('/').Last().ToLowerInvariant();
        int? Exact(string name)=>materials.FirstOrDefault(m=>File(m)==name)?.Id;
        int Pick(string[] words,int fallback)=>materials.FirstOrDefault(m=>words.Any(w=>File(m).Contains(w)))?.Id ?? fallback;
        int first=materials.FirstOrDefault()?.Id ?? 0;
        int flat=Pick(new[]{"grass","gras","snow"},first),rock=Pick(new[]{"mountain","rock","cliff","stone"},flat);
        int mud=Pick(new[]{"mud","earth","dirt","snow"},flat);
        var options=new TerrainTopologyMaterialOptions { NaturalGroundEnabled=true, FlatMaterialId=flat,GentleSlopeMaterialId=rock,SteepSlopeMaterialId=rock,RidgeMaterialId=rock,HollowMaterialId=mud,
            OpaqueBaseMaterialId=materials.FirstOrDefault(m=>File(m).Contains("beach") || File(m).Contains("sand"))?.Id,
            FlatTilingMaterialId=flat,AnalysisRadius=1,FlatSlopeMaximum=.18f,SteepSlopeMinimum=1.15f,CurvatureSensitivity=.35f };
        SeededBiomeSurface? Surface(int beach, string accentName, int outcrop, float[]? rockBySlope=null)
        {
            if (Exact(accentName) is not int accent || accent==beach) return null;
            string[] rockNames={"mountain","hill","rock","stone","cliff"};
            uint mask=0;
            foreach(var m in materials)
                if(rockNames.Any(part=>File(m).Contains(part)))mask|=1u<<m.Id;
            return new(beach,accent,outcrop,materials.Select(m=>m.Id).Distinct().ToArray(),mask,
                rockBySlope,options.SteepSlopeMinimum);
        }
        TerrainTopologyProfile Fallback()=>new(){Label=materials.Any(m=>File(m).StartsWith("p_"))?Anno1800IslandTool.Core.Localization.TextCatalog.T("Arctique — adaptation prudente (sans île de référence)"):Anno1800IslandTool.Core.Localization.TextCatalog.T("Adaptation au jeu de matériaux (sans rÃ©fÃ©rence exacte)"),Options=options};
        // The shipped Arctic set has snow dunes; the old test_data set is not a native reference.
        if (Exact("a_snow_09.xml") is not null && Exact("p_snowdune_04.xml") is int dune4
            && Exact("p_snowdune_01.xml") is int dune1 && Exact("p_snowdune_02.xml") is int dune2
            && Exact("p_mountain_02.xml") is int arcticRock && Exact("p_snow_01.xml") is int snow
            && Exact("p_rocky_02.xml") is int rocky)
        {
            int[] order={arcticRock,snow,dune1,dune2,rocky,dune4};
            if (!order.Select(id=>Array.FindIndex(materials,m=>m.Id==id)).SequenceEqual(order.Select(id=>Array.FindIndex(materials,m=>m.Id==id)).Order())) return Fallback();
            options.OpaqueBaseMaterialId=null;
            options.SnowPatchMaterialId=snow;options.GroundOnlyPlains=true;
            if (Exact("a_beach_02.xml") is int arcticBeach)
                options.SeededSurface=Surface(arcticBeach,"a_beach_03.xml",rocky,[.044f,.305f,.346f,.484f,.657f,.828f,.856f]);
            if (options.SeededSurface is { } polar)
                options.SeededSurface = polar with { PlainDetail = dune4, OutcropStrength = .16f, ExposureVariation = .94f };
            options.FlatMaterialId=dune2;options.GentleSlopeMaterialId=dune1;options.SteepSlopeMaterialId=arcticRock;
            options.RidgeMaterialId=arcticRock;options.HollowMaterialId=dune2;
            options.SteepSlopeMinimum=1.15f;
            options.CellRecipes[TerrainTopologyRole.Flat]=new(dune2,new[]{new TopologyCellLayer(arcticRock,31,31),new(dune1,26,31),new(dune4,1,6)},10,19);
            options.CellRecipes[TerrainTopologyRole.GentleSlope]=new(dune1,new[]{new TopologyCellLayer(arcticRock,31,31),new(snow,8,20,true),new(dune2,3,12,true)},12,26);
            options.CellRecipes[TerrainTopologyRole.SteepSlope]=new(arcticRock,new[]{new TopologyCellLayer(snow,3,14),new(rocky,0,5)});
            options.CellRecipes[TerrainTopologyRole.Ridge]=new(arcticRock,new[]{new TopologyCellLayer(snow,8,24),new(rocky,0,5)});
            options.CellRecipes[TerrainTopologyRole.Hollow]=options.CellRecipes[TerrainTopologyRole.Flat];
            return new(){Label=Anno1800IslandTool.Core.Localization.TextCatalog.T("Arctique — référence colony03_a01_05"),HasNativeReference=true,Options=options};
        }
        // The scenario material set uses dry gray soils rather than regular Enbesa grassland.
        if (Exact("dlc10_scenario02_mud_05_grayish.xml") is int gray
            && Exact("dlc10_scenario02_beach_06_reddish.xml") is int sand
            && Exact("colony02_mountain_01.xml") is int cliff
            && Exact("dlc10_scenario02_mud_03_reddish.xml") is int red
            && Exact("dlc10_scenario02_rock_04_lighter.xml") is int light
            && Exact("colony02_rock_01.xml") is int stone)
        {
            int[] order={sand,gray,cliff,red,light,stone};
            if (!order.Select(id=>Array.FindIndex(materials,m=>m.Id==id)).SequenceEqual(order.Select(id=>Array.FindIndex(materials,m=>m.Id==id)).Order())) return Fallback();
            options.OpaqueBaseMaterialId=sand;options.FlatMaterialId=gray;options.GentleSlopeMaterialId=cliff;
            options.SteepSlopeMaterialId=cliff;options.RidgeMaterialId=cliff;options.HollowMaterialId=gray;
            options.SteepSlopeMinimum=.45f;
            options.SeededSurface=Surface(sand,"colony02_beach_12.xml",stone);
            options.CellRecipes[TerrainTopologyRole.Flat]=new(gray,new[]{new TopologyCellLayer(cliff,0,6),new(red,0,4),new(light,1,8)},24,31);
            options.CellRecipes[TerrainTopologyRole.GentleSlope]=new(cliff,new[]{new TopologyCellLayer(red,8,16),new(stone,3,9)});
            options.CellRecipes[TerrainTopologyRole.SteepSlope]=new(cliff,new[]{new TopologyCellLayer(red,8,16),new(stone,3,9)});
            options.CellRecipes[TerrainTopologyRole.Ridge]=new(cliff,new[]{new TopologyCellLayer(red,5,13),new(stone,3,9)});
            options.CellRecipes[TerrainTopologyRole.Hollow]=options.CellRecipes[TerrainTopologyRole.Flat];
            return new(){Label=Anno1800IslandTool.Core.Localization.TextCatalog.T("Scénario Enbesa — scenario02_l_01"),HasNativeReference=true,Options=options};
        }
        string label;string[] names;int foundation=31;
        if(Exact("m_mountain_01.xml") is not null) {label=Anno1800IslandTool.Core.Localization.TextCatalog.T("Tempéré / Cap Trelawney — références vanilla"); names=new[]{"m_beach_01.xml","m_mountain_01.xml","b_mud_03.xml","m_gras_02.xml","d_grass_03.xml","a_hill_12.xml"};}
        else if(Exact("tropical_mountain_04.xml") is not null) {label=Anno1800IslandTool.Core.Localization.TextCatalog.T("Nouveau Monde — références vanilla");names=new[]{"s_beach_06.xml","tropical_mountain_04.xml","b_mud_05.xml","d_grass_07.xml","d_grass_08.xml","tropical_mountain_02.xml"};}
        else if(Exact("colony02_mountain_01.xml") is not null) {label=Anno1800IslandTool.Core.Localization.TextCatalog.T("Enbesa — références vanilla");names=new[]{"colony02_beach_06.xml","colony02_mountain_01.xml","colony02_mud_03.xml","colony02_grass_07.xml","colony02_grass_08.xml","colony02_rock_01.xml"};foundation=20;}
        else return Fallback();
        var resolved=names.Select(Exact).ToArray();
        if(resolved.Any(id=>id is null))return Fallback();
        int beach=resolved[0]!.Value,mountain=resolved[1]!.Value,soil=resolved[2]!.Value,grass=resolved[3]!.Value,accent=resolved[4]!.Value,detail=resolved[5]!.Value;
        // These recipes depend on native layer order. Do not apply them to an incompatible custom shader order.
        int Rank(int id)=>Array.FindIndex(materials,m=>m.Id==id);
        if(Rank(beach)>Rank(mountain)||Rank(mountain)>Rank(soil)||(Exact("tropical_mountain_04.xml") is null && Rank(soil)>Rank(grass))||Rank(grass)>Rank(accent))return Fallback();
        if (foundation==20 && Exact("colony02_grass_07_novegetation.xml") is null)
            options.BareSoilMaterialId=Exact("colony02_mud_05.xml");
        if(foundation!=20){options.GroundOnlyPlains=true;options.BareSoilMaterialId=soil;options.BlendClearingsIntoPlain=true;}
        options.FlatMaterialId=grass;options.GentleSlopeMaterialId=mountain;options.SteepSlopeMaterialId=mountain;options.RidgeMaterialId=mountain;options.HollowMaterialId=soil;
        options.SteepSlopeMinimum=foundation==20 ? .45f : Anno1800IslandTool.Core.Localization.TextCatalog.SourceOf(label).StartsWith("Nouveau", StringComparison.Ordinal) ? .42f : .65f;
        options.FlatTilingMaterialId=accent;options.FlatTileContrast=13;options.OpaqueBaseMaterialId=beach;
        bool tropical=Anno1800IslandTool.Core.Localization.TextCatalog.SourceOf(label).StartsWith("Nouveau", StringComparison.Ordinal);
        // Median exposed rock per slope class across 58 temperate, 43 tropical,
        // 12 Arctic and 12 Enbesa references. Story Enbesa keeps its authored mix.
        float[]? rockBySlope=tropical ? [.035f,.423f,.603f,.760f,.834f,.900f,.932f] :
            foundation!=20 ? [.026f,.485f,.718f,.857f,.925f,.968f,.978f] :
            Exact("colony02_grass_07_novegetation.xml") is null ? [.060f,.583f,.609f,.618f,.678f,.766f,.823f] : null;
        options.SeededSurface=Surface(beach,tropical?"s_beach_02.xml":foundation==20?"colony02_beach_12.xml":"m_beach_02.xml",detail,rockBySlope);
        // Ordered layer ranges calibrated against emerged native cells; retain six IDs per shared palette.
        options.CellRecipes[TerrainTopologyRole.Flat]=new(grass,foundation==20
            ?new[]{new TopologyCellLayer(mountain,16,20),new(soil,10,20),new(accent,3,15)}
            :new[]{new TopologyCellLayer(mountain,26,31),new(soil,tropical?22:24,31),new(accent,0,tropical?10:15)},tropical?18:foundation==20?20:26,tropical?30:31);
        options.CellRecipes[TerrainTopologyRole.GentleSlope]=new(mountain,new[]{new TopologyCellLayer(soil,foundation==20?10:0,foundation==20?18:4),new(grass,tropical?18:foundation==20?20:24,tropical?18:foundation==20?20:28,true),new(detail,0,foundation==20?6:0)});
        options.CellRecipes[TerrainTopologyRole.SteepSlope]=new(mountain,foundation==20
            ?new[]{new TopologyCellLayer(soil,7,13),new(detail,3,7)}:new[]{new TopologyCellLayer(detail,0,tropical?14:18)});
        options.CellRecipes[TerrainTopologyRole.Ridge]=new(mountain,new[]{new TopologyCellLayer(detail,0,foundation==20?6:16),new(grass,6,18,true)});
        options.CellRecipes[TerrainTopologyRole.Hollow]=new(soil,new[]{new TopologyCellLayer(mountain,31,31),new(grass,12,24,true)});
        // 46.182: four supplied native references. Keep six IDs per shared palette.
        if(Exact("m_mountain_01.xml") is not null)
        {
            if (options.SeededSurface is { } surface && Exact("m_mud_01.xml") is int meadowEarth && Exact("a_hill_01.xml") is int rockFace)
            {
                options.BareSoilMaterialId = meadowEarth;
                options.SeededSurface = surface with { Temperate = new(meadowEarth, rockFace, Exact("m_mountain_05.xml")) };
            }
            options.GentleSlopeMaterialId=detail;options.RidgeMaterialId=detail;
            options.CellRecipes[TerrainTopologyRole.GentleSlope]=new(detail,new[]{new TopologyCellLayer(mountain,31,31),new(grass,10,21,true),new(soil,0,5)},9,20);
            options.CellRecipes[TerrainTopologyRole.Ridge]=new(detail,new[]{new TopologyCellLayer(mountain,31,31),new(grass,0,6,true)},12,26);
            options.CellRecipes[TerrainTopologyRole.Hollow]=new(soil,new[]{new TopologyCellLayer(mountain,31,31),new(detail,2,10),new(grass,6,16,true)},14,26);
        }
        if(tropical)
        {
            if (options.SeededSurface is { } jungle && Exact("b_mud_07.xml") is int forestFloor)
                options.SeededSurface = jungle with { PlainDetail = forestFloor, Scree = Exact("b_mud_09.xml"), OutcropStrength = .38f, ExposureVariation = .66f };
            options.FlatTileContrast=6;
            // Separate sand and brown mud patches. Reuse the beach underlay for
            // sand so the shared native palette still contains at most six IDs.
            if (Exact("b_mud_04.xml") is int brownMud)
            {
                soil=brownMud;
                options.BareSoilMaterialId=beach;
                options.MudMaterialId=brownMud;
                options.HollowMaterialId=brownMud;
            }
            // Fine earth replaces the coarse rocky b_mud_08 layer.
            options.CellRecipes[TerrainTopologyRole.Flat]=new(grass,new[]{new TopologyCellLayer(mountain,26,31),new(soil,0,7),new(accent,1,6)},26,31);
            options.CellRecipes[TerrainTopologyRole.GentleSlope]=new(mountain,new[]{new TopologyCellLayer(soil,4,12),new(grass,8,18,true),new(detail,0,8)});
            options.CellRecipes[TerrainTopologyRole.SteepSlope]=new(mountain,new[]{new TopologyCellLayer(soil,1,6),new(detail,4,13)});
            options.CellRecipes[TerrainTopologyRole.Hollow]=new(soil,new[]{new TopologyCellLayer(mountain,31,31),new(grass,4,12,true)},14,24);
        }
        if (foundation==20 && Exact("colony02_grass_07_novegetation.xml") is null &&
            options.SeededSurface is { } savanna && Exact("colony02_grass_06.xml") is int dryGrass)
            options.SeededSurface = savanna with { PlainDetail = dryGrass, OutcropStrength = .34f, ExposureVariation = .54f };
        if (foundation==20 && Exact("colony02_grass_07_novegetation.xml") is not null)
        {
            label=Anno1800IslandTool.Core.Localization.TextCatalog.T("Enbesa histoire — colony02_storyisland_03");
            options.CellRecipes[TerrainTopologyRole.Flat]=new(grass,new[]{new TopologyCellLayer(mountain,24,31),new(soil,20,31),new(accent,0,8)},6,18);
        }
        return new(){Label=label,HasNativeReference=true,Options=options};
    }
}
