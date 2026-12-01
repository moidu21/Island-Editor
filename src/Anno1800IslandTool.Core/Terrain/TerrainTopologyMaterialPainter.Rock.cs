namespace Anno1800IslandTool.Core.Terrain;

public static partial class TerrainTopologyMaterialPainter
{
    private static void PaintTropicalScree(Span<float> weights, uint palette, int scree, int earth, int grass,
        float slope, float exposure, float curvature)
    {
        bool available = false;
        for (int slot=0; slot<6; slot++) available |= (int)(palette >> (5*slot) & 31) == scree;
        if (!available) return;
        float gate = Smooth(.34f,.78f,slope);
        float mud = Math.Clamp(weights[earth]/31,0,1);
        // Same total cover over the cliff. Grasses sit above damp earth, and scree below it.
        float shelf = gate * (.07f + .38f*Smooth(.28f,.83f,1-exposure-curvature));
        float grassShare = mud * shelf;
        weights[grass] += (31 - weights[grass]) * grassShare;
        mud = (mud-grassShare)/Math.Max(.0001f,1-grassShare);
        float keep = mud * (1 - gate*(.45f+.35f*exposure));
        weights[earth] = 31*keep;
        weights[scree] = 31*(mud-keep)/Math.Max(.0001f,1-keep);
    }

    private static void VaryRegionalLowland(Span<float> weights, int detail, double x, double z,
        float slope, float clearing, TerrainTopologyMaterialOptions options)
    {
        float plain = 1 - Smooth(.02f, options.FlatSlopeMaximum * .65f, slope);
        if (plain <= 0) return;
        float broad = (float)SurfaceVariation(x/41 + 13, z/41 - 17);
        float patch = (float)SurfaceVariation(x/12 + broad*2, z/12 - broad*2);
        float field = Smooth(.26f,.74f,.60f*broad + .40f*patch);
        float bare = Smooth(.55f,.85f,clearing);
        if (options.SnowPatchMaterialId.HasValue)
        {
            // Pale snow banks remain opaque where the broad snow patch takes over.
            weights[detail] += plain * (1-bare) * (1 + 8*field);
            return;
        }
        int grass = options.FlatMaterialId, accent = options.FlatTilingMaterialId;
        if (options.MudMaterialId.HasValue)
        {
            // Tropical forest earth lies below the grasses in native draw order.
            // Retain distinct damp and sandy clearings from the moisture field.
            weights[detail] = 31 * plain * (1-Smooth(.10f,.45f,clearing));
            weights[grass] += plain * ((30-8*field)*(1-bare) - weights[grass]);
            weights[accent] += plain * ((2+9*(1-field))*(1-bare) - weights[accent]);
        }
        else
        {
            // Savanna's third dry grass is painted above the two main grasses.
            weights[detail] = plain * ((1+7*field)*(1-bare) + 19*Smooth(.12f,.65f,clearing)*(1-Smooth(.75f,1,clearing)));
            // The authored clearings already have opaque earth below fading grass.
            // Reclaim their fringes with dry grass, keeping the brown centres.
            weights[accent] += plain * ((2+7*(1-field))*(1-.65f*bare) - weights[accent]);
        }
    }

    // Centres of the seven measured native slope classes (rise / run).
    private static readonly float[] ReferenceSlopes = [.09f,.30f,.535f,.785f,1.085f,1.65f,2.40f];

    private static void BalanceExposedRock(Span<float> weights, uint palette, float slope, float outcrop,
        TerrainTopologyMaterialOptions options, SeededBiomeSurface surface)
    {
        if (surface.RockBySlope is not { } curve || slope<=options.FlatSlopeMaximum) return;
        float referenceSlope=.18f+(slope-options.FlatSlopeMaximum)*
            (surface.ReferenceSteepSlope-.18f)/Math.Max(.001f,options.SteepSlopeMinimum-options.FlatSlopeMaximum);
        float gate=Smooth(.18f,.31f,referenceSlope);
        float target=curve[^1];
        for (int i=1; i<curve.Length; i++)
        {
            if (referenceSlope>ReferenceSlopes[i]) continue;
            float t=Math.Clamp((referenceSlope-ReferenceSlopes[i-1])/(ReferenceSlopes[i]-ReferenceSlopes[i-1]),0,1);
            target=curve[i-1]+(curve[i]-curve[i-1])*t;
            break;
        }
        float variation = .12f + (surface.ExposureVariation-.12f)*Smooth(.54f,.85f,referenceSlope);
        target=Math.Clamp(target+(2*outcrop-1)*variation*Math.Min(target,1-target),.01f,.99f);

        uint available=0;
        for (int slot=0; slot<6; slot++) available|=1u<<(int)(palette>>(slot*5)&31);
        int rock=options.SteepSlopeMaterialId;
        int cover=options.SnowPatchMaterialId ?? options.FlatMaterialId;
        int hollow=options.SnowPatchMaterialId ?? options.HollowMaterialId;
        if ((available&(1u<<hollow))==0 || (surface.RockMask&(1u<<hollow))!=0) hollow=cover;
        if ((available&(1u<<rock))==0 || (available&(1u<<cover))==0 || (surface.RockMask&(1u<<cover))!=0) return;

        // Measure the visible shares in shader order. Summing raw alphas would
        // count the entire opaque foundation even where the grass conceals it.
        Span<float> shares=stackalloc float[32];
        shares.Clear();
        float remaining=1, stone=0, land=0;
        int[] order=surface.DrawOrder;
        for (int j=order.Length-1; j>=0; j--)
        {
            int id=order[j];
            if ((available&(1u<<id))==0) continue;
            float alpha=options.OpaqueBaseMaterialId==id ? 1 : Math.Clamp(weights[id]/31,0,1);
            float share=remaining*alpha;
            remaining-=share;
            if (id==surface.Beach) continue;
            shares[id]=share;
            if ((surface.RockMask&(1u<<id))!=0) stone+=share; else land+=share;
        }
        // Keep a small amount of local cover available even where a native
        // recipe has hidden it completely. This also makes the transition continuous.
        float hollowCover=Smooth(.48f,.83f,referenceSlope);
        shares[cover]+=.035f*(1-hollowCover);
        shares[hollow]+=.035f*hollowCover;
        land+=.035f;
        float detail=(available&(1u<<surface.Outcrop))!=0 ? outcrop*.55f : 0;
        shares[rock]+=.035f*(1-detail);
        shares[surface.Outcrop]+=.035f*detail;
        stone+=.035f;

        remaining=1;
        for (int j=order.Length-1; j>=0; j--)
        {
            int id=order[j];
            if ((available&(1u<<id))==0 || id==surface.Beach) continue;
            float share=shares[id]*((surface.RockMask&(1u<<id))!=0 ? target/stone : (1-target)/land);
            if (remaining>.00001f)
            {
                float desired=31*Math.Clamp(share/remaining,0,1);
                weights[id]+=(desired-weights[id])*gate;
            }
            remaining-=share;
        }
        // Snow and dunes are drawn above the Arctic rock. The foundation must
        // stay opaque while two partly transparent overlays trade coverage.
        if (options.SnowPatchMaterialId.HasValue) weights[rock]=31;
    }
}
