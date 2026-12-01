using Anno1800IslandTool.Core.Localization;
using System.Xml.Linq;

namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>Texture page counts derive from the page span, never from rounded old counts.</summary>
public static class TerrainTexturePageLayout
{
    // World Machine exports a tint page for every surface tile, including terrain
    // outside the gameplay mask. A zero flag makes the game use another tint source.
    public static bool EnableWorldMachineTintPages(XDocument document)
    {
        bool changed = false;
        foreach (var flags in document.Root?.Element("Terrain")?.Element("TintMapLevels")?
                     .Element("Levels")?.Elements().Select(l => l.Element("Flags"))
                 ?? Enumerable.Empty<XElement?>())
        {
            if (flags is null) continue;
            int width = (int?)flags.Element("width") ?? 0;
            int height = (int?)flags.Element("height") ?? 0;
            var map = flags.Element("map");
            if (width <= 0 || height <= 0 || map is null)
                throw new InvalidDataException(TextCatalog.T("Invalid World Machine tint page flags."));
            var values = map.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (values.Length != checked(width * height))
                throw new InvalidDataException(TextCatalog.T("Invalid World Machine tint page flag dimensions."));
            if (values.All(v => v == "1")) continue;
            map.Value = string.Join(" ", Enumerable.Repeat("1", values.Length));
            changed = true;
        }
        return changed;
    }

    public static bool Normalize(XDocument document)
    {
        var terrain = document.Root?.Element("Terrain");
        if (terrain is null) return false;
        int width = (int?)terrain.Element("GridWidth") ?? 0;
        int height = (int?)terrain.Element("GridHeight") ?? 0;
        int pageSize = (int?)terrain.Element("PageSize") ?? 512;
        if (width <= 0 || height <= 0 || pageSize <= 0) return false;
        bool changed = false;
        foreach (string name in new[] { "AllNormalMapLevels", "TintMapLevels" })
        {
            int lod = 0;
            foreach (var level in terrain.Element(name)?.Element("Levels")?.Elements() ?? Enumerable.Empty<XElement>())
            {
                long span = (long)pageSize << lod++;
                var flags = level.Element("Flags");
                if (flags is null) continue;
                int oldWidth = (int?)flags.Element("width") ?? 0;
                int oldHeight = (int?)flags.Element("height") ?? 0;
                int newWidth = Math.Max(1, (int)((width + span - 1) / span));
                int newHeight = Math.Max(1, (int)((height + span - 1) / span));
                if (oldWidth == newWidth && oldHeight == newHeight) continue;
                var values = flags.Element("map")?.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (oldWidth <= 0 || oldHeight <= 0 || values?.Length != (long)oldWidth * oldHeight)
                    throw new InvalidDataException(TextCatalog.F($"{name}: invalid texture page flags at LOD {lod - 1}."));
                var result = Enumerable.Repeat("0", checked(newWidth * newHeight)).ToArray();
                for (int y = 0; y < Math.Min(oldHeight, newHeight); y++)
                    Array.Copy(values, y * oldWidth, result, y * newWidth, Math.Min(oldWidth, newWidth));
                flags.SetElementValue("width", newWidth);
                flags.SetElementValue("height", newHeight);
                flags.SetElementValue("map", string.Join(" ", result));
                changed = true;
            }
        }
        return changed;
    }
}
