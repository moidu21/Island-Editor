using Anno1800IslandTool.Core.Terrain;

using System.Runtime.InteropServices;

namespace Anno1800IslandTool.Pipeline.Services;

public sealed record PreviewTintPage(TerrainPageKey Key, byte[] Dds);

/// <summary>Preview-only tint modulation. Project pages and material weights remain untouched.</summary>
public static class GamePreviewTint
{
    public static (byte[] Pixels, int Size) BuildGpuTexture(int size, IReadOnlyList<PreviewTintPage> pages,
        float rawWidth, float rawHeight, CancellationToken cancellation)
    {
        if (size <= 0 || !(rawWidth > 0) || !(rawHeight > 0) || !float.IsFinite(rawWidth) || !float.IsFinite(rawHeight))
            throw new ArgumentOutOfRangeException();
        cancellation.ThrowIfCancellationRequested();
        if (pages.Count == 0) return ([128,128,128,128], 1);
        if (TryUniformTexture(pages, rawWidth, rawHeight, cancellation, out var uniform))
            return (uniform, 1);

        var pixels = new byte[checked(size * size * 4)];
        Array.Fill(pixels, (byte)128);
        Apply(pixels, size, pages, rawWidth, rawHeight, cancellation);
        return (pixels, size);
    }

    private static bool TryUniformTexture(IReadOnlyList<PreviewTintPage> pages, float rawWidth, float rawHeight,
        CancellationToken cancellation, out byte[] pixel)
    {
        pixel = [];
        var first = pages[0].Dds;
        if (!TerrainTintPreviewDecoder.TryDecode(first, out _, out _, out var decoded)) return false;
        var colors = MemoryMarshal.Cast<byte, uint>(decoded);
        if (colors.ContainsAnyExcept(colors[0])) return false;

        var keys = new HashSet<TerrainPageKey>();
        foreach (var page in pages)
        {
            cancellation.ThrowIfCancellationRequested();
            var key = page.Key;
            if (key.Lod is < 0 or > 20 || key.X < 0 || key.Y < 0) continue;
            double span = TerrainPageCoverage.ResolvePageWorldSize(TerrainPageCoverage.TintMapFamily, key.Lod);
            if (key.X * span >= rawWidth || key.Y * span >= rawHeight) continue;
            if (!ReferenceEquals(page.Dds, first) && !first.AsSpan().SequenceEqual(page.Dds)) return false;
            keys.Add(key);
        }

        pixel = [Modulate(128, decoded[0]), Modulate(128, decoded[1]), Modulate(128, decoded[2]), 128];
        if (pixel[0] == 128 && pixel[1] == 128 && pixel[2] == 128) return true;
        // A non-neutral constant can stand in for the whole texture only if the pages cover the island.
        return keys.GroupBy(k => k.Lod).Any(level =>
        {
            double span = TerrainPageCoverage.ResolvePageWorldSize(TerrainPageCoverage.TintMapFamily, level.Key);
            return level.Count() == Math.Ceiling(rawWidth / span) * Math.Ceiling(rawHeight / span);
        });
    }

    public static int Apply(byte[] bgra, int size, IEnumerable<PreviewTintPage> pages,
        float rawWidth, float rawHeight, CancellationToken cancellation)
    {
        if (size <= 0 || bgra.LongLength != (long)size * size * 4
            || !float.IsFinite(rawWidth) || !float.IsFinite(rawHeight) || rawWidth <= 0 || rawHeight <= 0)
            throw new ArgumentException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Invalid preview tint dimensions."));
        // Finest available page wins; coarse pages fill holes, never multiply a tint twice.
        // Only one decoded page plus one bit per output texel is kept in memory.
        var covered = new System.Collections.BitArray(size * size);
        byte[]? previousDds = null;
        byte[] tint = [];
        int w = 0, h = 0;
        int count = 0;
        foreach (var page in pages.OrderBy(p => p.Key.Lod).ThenBy(p => p.Key.Y).ThenBy(p => p.Key.X))
        {
            cancellation.ThrowIfCancellationRequested();
            if (count == size * size) break;
            if (page.Key.Lod < 0 || page.Key.Lod > 20 || page.Key.X < 0 || page.Key.Y < 0 || page.Dds is null) continue;
            double span = TerrainPageCoverage.ResolvePageWorldSize(TerrainPageCoverage.TintMapFamily, page.Key.Lod);
            double left = page.Key.X * span, top = page.Key.Y * span;
            int x0 = Math.Clamp((int)Math.Ceiling(left / rawWidth * size - .5), 0, size);
            int y0 = Math.Clamp((int)Math.Ceiling(top / rawHeight * size - .5), 0, size);
            int x1 = Math.Clamp((int)Math.Ceiling((left + span) / rawWidth * size - .5), 0, size);
            int y1 = Math.Clamp((int)Math.Ceiling((top + span) / rawHeight * size - .5), 0, size);
            if (x0 >= x1 || y0 >= y1) continue;
            // World Machine commonly repeats the same BC1 page across the island.
            // Compare the payload as well as the header so painted variants stay distinct.
            if (!ReferenceEquals(previousDds, page.Dds) &&
                (previousDds is null || !page.Dds.AsSpan().SequenceEqual(previousDds)))
            {
                if (!TerrainTintPreviewDecoder.TryDecode(page.Dds, out var width, out var height, out var pixels)) continue;
                w = width;
                h = height;
                tint = pixels;
                previousDds = page.Dds;
            }
            for (int y = y0; y < y1; y++)
            {
                cancellation.ThrowIfCancellationRequested();
                float py = (float)(((y + .5) / size * rawHeight - top) / span * (h - 1));
                int ty = Math.Clamp((int)py, 0, h - 1), by = Math.Min(ty + 1, h - 1);
                float fy = Math.Clamp(py - ty, 0, 1);
                for (int x = x0; x < x1; x++)
                {
                    int pixel = y * size + x;
                    if (covered[pixel]) continue;
                    float px = (float)(((x + .5) / size * rawWidth - left) / span * (w - 1));
                    int tx = Math.Clamp((int)px, 0, w - 1), bx = Math.Min(tx + 1, w - 1);
                    float fx = Math.Clamp(px - tx, 0, 1);
                    for (int c = 0; c < 3; c++)
                    {
                        float value = tint[(ty*w+tx)*4+c]*(1-fx)*(1-fy) + tint[(ty*w+bx)*4+c]*fx*(1-fy)
                            + tint[(by*w+tx)*4+c]*(1-fx)*fy + tint[(by*w+bx)*4+c]*fx*fy;
                        // Native UncompressTintColor doubles decoded YCC/pow2 colour before
                        // linear multiplication. Here both colours remain in gamma space.
                        bgra[pixel*4+c] = Modulate(bgra[pixel*4+c], value);
                    }
                    covered[pixel] = true;
                    count++;
                }
            }
        }
        return count;
    }

    public static byte Modulate(byte diffuse, float decodedTint)
        => (byte)Math.Clamp((int)MathF.Round(diffuse * decodedTint * (2f / 255f)), 0, 255);
}
