using Anno1800IslandTool.Core.Terrain;
namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>Conservative local palette lookup without allocating a cell per sample.</summary>
public sealed class TerrainMaterialMaskIndex
{
    private const int Tile=8;
    private readonly uint[] masks;
    private readonly int width,height;
    private readonly uint? uniformMask;
    public TerrainMaterialMaskIndex(TerrainMaterialMap map)
    {
        width=(map.Width+Tile-1)/Tile;height=(map.Height+Tile-1)/Tile; 
        if (map.Width > 0 && map.Height > 0 &&
            map.PackedMaterialAlphas.Length == (long)map.Width * map.Height &&
            map.PackedMaterialIds.Length == (long)map.BlockWidth * map.BlockHeight &&
            map.PackedMaterialIds.Length > 0 &&
            map.PackedMaterialIds.AsSpan().IndexOfAnyExcept(map.PackedMaterialIds[0]) < 0 &&
            map.PackedMaterialAlphas.AsSpan().IndexOfAnyExcept(map.PackedMaterialAlphas[0]) < 0)
        {
            uniformMask = ActiveBits(map.PackedMaterialIds[0], map.PackedMaterialAlphas[0]);
            masks = Array.Empty<uint>();
            return;
        }
        masks=new uint[width*height];
        for(int y=0;y<map.Height;y++)for(int x=0;x<map.Width;x++){
            uint bits = ActiveBits(map.PackedMaterialIds[map.GetMaterialIdBlockIndex(x,y)], map.PackedMaterialAlphas[y*map.Width+x]);

            masks[(y/Tile)*width+x/Tile]|=bits;
        }
    }
    private static uint ActiveBits(uint ids, uint alphas)
    {
        uint bits = 0;
        for (int shift = 0; shift < 30; shift += 5)
            if (((alphas >> shift) & 31) != 0) bits |= 1u << (int)((ids >> shift) & 31);
        return bits;
    }

    public uint Query(int left,int top,int right,int bottom)
    {
        uint result=0;if(width==0||height==0)return result;
        int x0 = Math.Clamp(left / Tile, 0, width - 1), x1 = Math.Clamp(right / Tile, 0, width - 1);
        int y0 = Math.Clamp(top / Tile, 0, height - 1), y1 = Math.Clamp(bottom / Tile, 0, height - 1);
        if (uniformMask.HasValue) return x0 <= x1 && y0 <= y1 ? uniformMask.Value : 0;
        for(int y=y0;y<=y1;y++)
        for(int x=x0;x<=x1;x++)result|=masks[y*width+x];
        return result;
    }
}
