using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Core.Performance;

namespace Anno1800IslandTool.Core.Terrain;

public static partial class TerrainTopologyMaterialPainter
{
    private static float TemperateCrestSlope(CoarseHeightMap heights, TerrainMaterialMap map, int x, int y,
        float slope, TerrainTopologyMaterialOptions options)
    {
        double hx=(x+.5)*(heights.Width-1)/map.Width, hz=(y+.5)*(heights.Height-1)/map.Height;
        float Sample(double px,double pz) => TerrainHeightEncoding.SampleCoarseHeightMapWorld(heights,px,pz);
        float h=Sample(hx,hz);
        if (h<=14) return slope;
        double rx=8*(heights.Width-1)/Math.Max(1f,options.WorldWidth>0?options.WorldWidth:map.Width);
        double rz=8*(heights.Height-1)/Math.Max(1f,options.WorldHeight>0?options.WorldHeight:map.Height);
        float low=Math.Min(Math.Min(Sample(hx-rx,hz),Sample(hx+rx,hz)),Math.Min(Sample(hx,hz-rz),Sample(hx,hz+rz)));
        // A high, flat settlement plateau keeps its grasses. A rounded crest
        // exposes bedrock where the neighbouring terrain drops away.
        return Math.Max(slope,options.SteepSlopeMinimum*Smooth(14,25,h)*Smooth(1.2f,5,h-low-8*slope));
    }

    // Over the upper slopes of moderate_l_09, m_mountain_05 gradually replaces
    // m_mountain_01. Reserve only an unused slot in each shared native palette.
    public static void PaintTemperateSummits(TerrainMaterialMap map, CoarseHeightMap heights,
        TerrainTopologyMaterialOptions options, RectI bounds, IReadOnlySet<int>? protectedBlocks = null)
    {
        if (options.SeededSurface?.Temperate?.SummitRock is not int summit ||
            heights.Width < 2 || heights.Height < 2 || !map.HasAnyData) return;
        var encoding = TerrainHeightEncoding.ResolveCoarseHeightMapEncoding(heights);
        float peak = heights.Samples.Max(sample => TerrainHeightEncoding.SampleToWorldHeight(sample, encoding));
        if (peak < 18) return;
        float start = Math.Max(16, peak * .50f), end = Math.Max(start + 10, peak * .92f);
        int blockSize = map.MaterialIdBlockSize;
        TerrainComputeScheduler.For(bounds.Top/blockSize, (bounds.Bottom+blockSize-1)/blockSize, 24, by =>
        {
            for (int bx=bounds.Left/blockSize; bx<(bounds.Right+blockSize-1)/blockSize; bx++)
            {
                int block = by * map.BlockWidth + bx;
                if (protectedBlocks?.Contains(block) == true) continue;
                int left = bx*blockSize, top = by*blockSize;
                int right = Math.Min(left+blockSize,map.Width), bottom = Math.Min(top+blockSize,map.Height);
                if (left<bounds.Left || top<bounds.Top || right>bounds.Right || bottom>bounds.Bottom) continue;
                uint ids = map.PackedMaterialIds[block], used = 0;
                for (int y=top; y<bottom; y++)
                for (int x=left; x<right; x++) used |= map.PackedMaterialAlphas[y*map.Width+x];
                int slot = -1, rockSlot = -1;
                for (int i=0; i<6; i++)
                {
                    int id = (int)(ids >> (5*i) & 31);
                    if (id==options.SteepSlopeMaterialId && (used >> (5*i) & 31)!=0) rockSlot=i;
                    if (slot<0 && (used >> (5*i) & 31)==0 && id!=options.OpaqueBaseMaterialId) slot=i;
                }
                if (slot<0 || rockSlot<0) continue;
                for (int y=top; y<bottom; y++)
                for (int x=left; x<right; x++)
                {
                    int index = y*map.Width+x;
                    if ((map.PackedMaterialAlphas[index] >> (5*rockSlot) & 31)==0) continue;
                    float h = TerrainHeightEncoding.SampleCoarseHeightMapWorld(heights,
                        (x+.5)*(heights.Width-1)/map.Width, (y+.5)*(heights.Height-1)/map.Height);
                    if (h<=start-2) continue;
                    double wx=(x+.5)*options.WorldWidth/map.Width, wy=(y+.5)*options.WorldHeight/map.Height;
                    float seams=(float)SurfaceVariation(wx/8,wy/11);
                    float bedrock=(map.PackedMaterialAlphas[index] >> (5*rockSlot) & 31)/31f;
                    int alpha=(int)MathF.Round(29*bedrock*Smooth(start,end,h+3*(seams-.5f)));
                    if (alpha==0) continue;
                    map.PackedMaterialIds[block]=TerrainMaterialPackEncoding.SetSlotValue(ids,slot,summit);
                    map.PackedMaterialAlphas[index] |= (uint)alpha << (5*slot);
                }
            }
        });
    }

    // The two meadow grasses are laid over brown m_mud_01. The grey b_mud_03 is
    // scree. Native grass and rock alphas have very different diffuse-alpha cutoffs.
    private static void PaintTemperateCell(TerrainMaterialMap map, int x, int y, double wx, double wy,
        TopologyDecision cell, TerrainTopologyMaterialOptions options, SeededBiomeSurface surface,
        TemperateMaterials materials)
    {
        float broad = (float)SurfaceVariation(wx / 34, wy / 34);
        float drift = (float)SurfaceVariation(wx / 21 + 13, wy / 21 - 19);
        double u = wx + 9 * drift, v = wy + 7 * broad;
        float grain = (float)SurfaceVariation(u / 3, v / 3);
        float meadow = (float)(.52 * SurfaceVariation(u / 13, v / 13) + .30 * broad + .18 * grain);
        float grassAccent = (float)(.60 * SurfaceVariation(u / 17 - 43, v / 17 + 17) + .40 * drift);
        float face = (float)(.62 * SurfaceVariation(u / 12 + 19, v / 19 - 51) + .27 * broad + .11 * grain);
        float ledges = (float)(.66 * SurfaceVariation(u / 11 - 29, v / 7 + 73) + .34 * drift);
        float slope = Math.Max(0, cell.Slope - options.FlatSlopeMaximum) /
            Math.Max(.001f, options.SteepSlopeMinimum - options.FlatSlopeMaximum);
        float rock = Smooth(0, 1, slope + (broad - .5f) * .38f);
        float foot = Smooth(0, .36f, slope);
        float hillside = Smooth(.36f, .82f, slope);
        float earth = 1 - Smooth(.19f, .55f, meadow);
        uint palette = map.PackedMaterialIds[map.GetMaterialIdBlockIndex(x,y)];
        Span<float> weights = stackalloc float[32];
        weights.Clear();
        if (options.OpaqueBaseMaterialId is int beach) weights[beach] = 31;
        weights[options.SteepSlopeMaterialId] = 31 * foot;
        weights[materials.MeadowEarth] = 31 * (1 - foot);
        weights[options.FlatMaterialId] = (31 - 15 * earth) * Smooth(.13f,.27f,meadow) * (1 - rock);
        weights[options.FlatTilingMaterialId] = 21 * Smooth(.32f,.69f,grassAccent) * (1 - .82f * earth) * (1 - foot);
        weights[materials.RockFace] = 24 * Smooth(.28f,.76f,face) * hillside;
        weights[surface.Outcrop] = (20 - 7 * hillside) * Smooth(.35f,.77f,ledges) * foot;
        weights[options.HollowMaterialId] = 16 * Smooth(.52f,.76f,drift) * hillside * (1 - rock);
        BalanceExposedRock(weights, palette, cell.Slope, ledges, options, surface);
        uint alphas = 0, used = 0;
        for (int slot=0; slot<6; slot++)
        {
            int id = (int)(palette >> (5*slot) & 31);
            if ((used & (1u << id)) != 0) continue;
            used |= 1u << id;
            alphas |= (uint)Math.Clamp((int)MathF.Round(weights[id]),0,31) << (5*slot);
        }
        map.PackedMaterialAlphas[map.GetAlphaIndex(x,y)] = alphas;
    }
}
