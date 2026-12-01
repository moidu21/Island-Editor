using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Core.Performance;

namespace Anno1800IslandTool.Core.Terrain;

public static partial class TerrainTopologyMaterialPainter
{
    private static void OffsetForSeed(ref double x, ref double y, int value)
    {
        uint seed = unchecked((uint)value + 0x9e3779b9u);
        seed = unchecked((seed ^ (seed >> 16)) * 0x85ebca6bu);
        seed = unchecked((seed ^ (seed >> 13)) * 0xc2b2ae35u);
        seed ^= seed >> 16;
        x += (seed & 65535) * 1.731;
        y += (seed >> 16) * 1.917;
    }

    private static void FindShore(TerrainMaterialMap map, CoarseHeightMap heights, RectI bounds,
        TerrainTopologyMaterialOptions options, float[]? shoreline, HashSet<int> protectedBlocks)
    {
        int width = map.Width, height = map.Height, stride = width + 1;
        var waterCount = new int[checked(stride * (height + 1))];
        for (int y = 0; y < height; y++)
        {
            int row = 0;
            for (int x = 0; x < width; x++)
            {
                float h = TerrainHeightEncoding.SampleCoarseHeightMapWorld(heights,
                    (x + .5) / width * (heights.Width - 1), (y + .5) / height * (heights.Height - 1));
                // The legacy/manual and protected-beach modes retain their shallow buffer.
                if (h <= (shoreline is null ? 1.25f : 0f)) row++;
                waterCount[(y + 1) * stride + x + 1] = waterCount[y * stride + x + 1] + row;
                if (shoreline is not null) shoreline[y * width + x] = h;
            }
        }

        int rx = (int)Math.Ceiling(8 * width / (options.WorldWidth > 0 ? options.WorldWidth : width));
        int ry = (int)Math.Ceiling(8 * height / (options.WorldHeight > 0 ? options.WorldHeight : height));
        for (int y = bounds.Top; y < bounds.Bottom; y++)
        for (int x = bounds.Left; x < bounds.Right; x++)
        {
            int l = Math.Max(0, x-rx), r = Math.Min(width, x+rx+1);
            int t = Math.Max(0, y-ry), b = Math.Min(height, y+ry+1);
            int water = waterCount[b*stride+r] - waterCount[t*stride+r] - waterCount[b*stride+l] + waterCount[t*stride+l];
            int index = y*width+x;
            if (shoreline is null ? water > 0 : shoreline[index] <= 0)
                protectedBlocks.Add(map.GetMaterialIdBlockIndex(x,y));
            if (shoreline is not null)
            {
                // Proximity to actual water prevents painting inland low plateaus as beaches.
                float wet = (float)water / ((r-l)*(b-t));
                shoreline[index] = Smooth(0,.21f,wet) * (1 - Smooth(.85f,2.8f,shoreline[index]));
            }
        }
    }

    private static void PaintBeaches(TerrainMaterialMap map, RectI bounds, TerrainTopologyMaterialOptions options,
        SeededBiomeSurface surface, float[] shoreline, TopologyDecision[] decisions, HashSet<int> protectedBlocks)
    {
        int size = map.MaterialIdBlockSize;
        double scaleX = options.WorldWidth > 0 ? options.WorldWidth / map.Width : 1;
        double scaleY = options.WorldHeight > 0 ? options.WorldHeight / map.Height : 1;
        double offsetX = 0, offsetY = 0;
        OffsetForSeed(ref offsetX, ref offsetY, options.SurfaceSeed);
        TerrainComputeScheduler.For(bounds.Top/size, (bounds.Bottom+size-1)/size, 32, by =>
        {
            var weights = new float[checked(Math.Min(size,map.Width)*Math.Min(size,map.Height)*32)];
            for (int bx = bounds.Left/size; bx < (bounds.Right+size-1)/size; bx++)
            {
                int block = by*map.BlockWidth + bx;
                if (protectedBlocks.Contains(block)) continue;
                int left=bx*size, top=by*size, right=Math.Min(left+size,map.Width), bottom=Math.Min(top+size,map.Height);
                bool hasBeach = false;
                for (int y=top; y<bottom; y++)
                for (int x=left; x<right; x++)
                {
                    int i=y*map.Width+x;
                    shoreline[i] *= 1-Smooth(.25f,.95f,decisions[i].Slope);
                    hasBeach |= shoreline[i] > 0;
                }
                if (hasBeach) BlendBeachBlock(map, surface, shoreline, block, left, top, right, bottom,
                    scaleX, scaleY, offsetX, offsetY, weights);
            }
        });
    }

    private static void BlendBeachBlock(TerrainMaterialMap map, SeededBiomeSurface surface, float[] shoreline,
        int block, int left, int top, int right, int bottom, double scaleX, double scaleY,
        double offsetX, double offsetY, float[] weights)
    {
        // The exposed shore can need different materials than the adjacent inland block.
        // Keep the most visible layers across all texels, in the game's actual draw order.
        Span<float> visible = stackalloc float[32];
        visible.Clear();
        uint ids = map.PackedMaterialIds[block];
        int cell = 0;
        for (int y=top; y<bottom; y++)
        for (int x=left; x<right; x++,cell++)
        {
            int i=y*map.Width+x;
            double wx=(x+.5)*scaleX+offsetX, wy=(y+.5)*scaleY+offsetY;
            float cove=(float)SurfaceVariation(wx/31+17,wy/31-29);
            float shore = Math.Clamp(shoreline[i]*(.88f+.24f*cove),0,1);
            Span<float> layers=weights.AsSpan(cell*32,32);
            layers.Clear();
            uint alphas=map.PackedMaterialAlphas[i];
            for (int slot=0; slot<6; slot++)
            {
                int id=(int)(ids>>(slot*5)&31);
                layers[id]=Math.Max(layers[id],(alphas>>(slot*5)&31)*(1-shore));
            }
            float grain=(float)SurfaceVariation(wx/8+cove*2,wy/8-cove*2);
            layers[surface.Beach]=31;
            layers[surface.BeachAccent]+=shore*(2+26*Smooth(.23f,.77f,.72f*cove+.28f*grain));
            float transmission=1;
            for (int j=surface.DrawOrder.Length-1; j>=0; j--)
            {
                int id=surface.DrawOrder[j];
                float alpha=layers[id]/31;
                visible[id]=Math.Max(visible[id],alpha*transmission);
                transmission*=1-alpha;
            }
        }

        Span<int> palette=stackalloc int[6];
        palette.Fill(surface.Beach);
        visible[surface.Beach]=0;
        int slots=1;
        while (slots<6)
        {
            int best=0;
            for (int id=1; id<32; id++) if (visible[id]>visible[best]) best=id;
            if (visible[best]<=0) break;
            palette[slots++]=best;
            visible[best]=0;
        }
        // Fill unused slots as the editor does when committing a material map.
        // Their alphas stay zero even when an occluded layer has a nonzero raw weight.
        int used=slots;
        foreach (int id in surface.DrawOrder)
        {
            if (slots==6) break;
            if (!palette[..slots].Contains(id)) palette[slots++]=id;
        }
        uint packed=0;
        for (int slot=0; slot<6; slot++) packed|=(uint)palette[slot]<<(slot*5);
        map.PackedMaterialIds[block]=packed;
        cell=0;
        for (int y=top; y<bottom; y++)
        for (int x=left; x<right; x++,cell++)
        {
            uint alpha=0;
            for (int slot=0; slot<used; slot++)
                alpha|=(uint)Math.Clamp((int)Math.Round(weights[cell*32+palette[slot]]),0,31)<<(slot*5);
            map.PackedMaterialAlphas[y*map.Width+x]=alpha;
        }
    }
}
