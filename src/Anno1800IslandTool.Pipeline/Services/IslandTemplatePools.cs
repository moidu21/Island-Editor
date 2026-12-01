using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Export;

namespace Anno1800IslandTool.Pipeline.Services;

public static class IslandTemplatePools
{
    private const string Prefix = "islandtool_";
    public const int SharedTerrainSize = 768;
    public const string SharedLabel = RandomMapLayout.ExtendedLabel;

    public static int SlotSize(int terrainSize, int activeSize) =>
        terrainSize == SharedTerrainSize ? SharedTerrainSize : activeSize;

    public static string LayoutLabel(int terrainSize, int activeSize, CustomSessionSettings? session)
    {
        if (terrainSize == SharedTerrainSize) return SharedLabel;
        var label = RandomMapLayout.SlotLabel(activeSize);
        // A non-768 custom island with a large active area keeps its private pool.
        return label == SharedLabel && session != null ? session.Prefix + "extended" : label;
    }

    public static string NativeLabel(string label, CustomSessionSettings? session) =>
        session != null && label is "islandtool_small" or "islandtool_medium" or "islandtool_large"
            ? session.Prefix + label[Prefix.Length..] : label;

    public static string? LayoutLabelForAsset(string? nativeLabel, CustomSessionSettings? session)
    {
        if (nativeLabel == SharedLabel) return SharedLabel;
        if (nativeLabel == null || !nativeLabel.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        if (session == null) return nativeLabel.StartsWith("islandtool_session_", StringComparison.Ordinal) ? null : nativeLabel;
        if (!nativeLabel.StartsWith(session.Prefix, StringComparison.Ordinal)) return null;
        var suffix = nativeLabel[session.Prefix.Length..];
        return suffix == "extended" ? nativeLabel : Prefix + suffix;
    }

    public static bool UsesSharedPool(int terrainSize, RandomIslandSettings settings)
    {
        if (terrainSize != SharedTerrainSize) return false;
        if (settings.CustomSession != null || settings.SourceIslandAsset == null) return true;
        var values = XElement.Parse(settings.SourceIslandAsset).Element("Values");
        var registration = values?.Element("RandomIsland");
        return registration?.Element("AllowedIslandTemplateLabel")?.Value == SharedLabel ||
               registration?.Element("IslandBaseName")?.Value == "custom_" + values?.Element("Standard")?.Element("GUID")?.Value;
    }

    public static string MapPath(string source, int islandGuid)
    {
        string name = Path.GetFileNameWithoutExtension(source);
        string directory = source[..source.LastIndexOf('/')];
        string folder = name + "__" + islandGuid.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (Path.GetFileName(directory).Equals(folder, StringComparison.OrdinalIgnoreCase)) return source;
        if (Path.GetFileName(directory).Equals(name, StringComparison.OrdinalIgnoreCase))
            directory = directory[..directory.LastIndexOf('/')];
        return directory + "/" + folder + "/" + Path.GetFileName(source);
    }

    internal static XElement? Registration(string modRoot, int guid)
    {
        string assets = GameIslandCatalog.SafePath(modRoot, RandomIslandIntegration.AssetsPath);
        if (!File.Exists(assets)) return null;
        string id = guid.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return XDocument.Load(assets).Descendants("Values")
            .SingleOrDefault(values => values.Element("Standard")?.Element("GUID")?.Value == id && values.Element("RandomIsland") != null)
            ?.Element("RandomIsland");
    }

    // When updating a published mod, retain the public path of the same island.
    // A genuinely different asset with the same GUID must still reach the merge conflict check.
    internal static string CompiledPath(string authoredPath, RandomIslandSettings settings, XElement? previous)
    {
        if (settings.SourceIslandPath != null) return settings.SourceIslandPath;
        string scoped = MapPath(authoredPath, settings.Guid);
        string? prior = previous?.Element("FilePath")?.Value.Replace('\\','/');
        return prior != null && prior.Contains('/') && MapPath(prior, settings.Guid).Equals(scoped, StringComparison.OrdinalIgnoreCase)
            ? prior : scoped;
    }

    // The game's size filter uses ActiveMapRect. Keep the exact land mask and pad
    // only the longer extent of a compact island to the first Large grid span.
    public static bool PrepareNativeBounds(XElement info, IslandRootDefinition island)
    {
        var rect = island.ActiveMapRect;
        int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
        if (island.MapSize != SharedTerrainSize || width <= 0 || height <= 0 ||
            RandomMapLayout.SizeClass(Math.Max(width, height)) == "Large") return false;

        const int span = 280; // Next 8-tile grid boundary after the native Medium limit of 272.
        int CenteredStart(int start, int length)
        {
            int first = Math.Max(0, (start + length - span + 7) / 8 * 8);
            int last = Math.Min(start / 8 * 8, island.MapSize - span);
            return Math.Clamp((start - (span - length) / 2) / 8 * 8, first, last);
        }
        if (width >= height)
        {
            int left = CenteredStart(rect.Left, width);
            rect = rect with { Left = left, Right = left + span };
        }
        else
        {
            int top = CenteredStart(rect.Top, height);
            rect = rect with { Top = top, Bottom = top + span };
        }
        var grid = info.Element("ActiveMapGrid");
        if (grid != null && string.IsNullOrWhiteSpace(grid.Element("bits")?.Value) && island.ActiveMapGridBits.Count > 0)
            grid.SetElementValue("bits", string.Join(" ", island.ActiveMapGridBits.Select(bits => unchecked((int)bits))));
        info.SetElementValue("ActiveMapRect", $"{rect.Left} {rect.Top} {rect.Right} {rect.Bottom}");
        return true;
    }
}
