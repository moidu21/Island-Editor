using System.Globalization;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Common;
using Anno1800IslandTool.Core.Models;
namespace Anno1800IslandTool.Formats;

/// <summary>Native alternating category/area keys, with sparse cell membership preserved.</summary>
public static class SpawnAreaCodec
{
    private static int N(string s) => int.Parse(s, CultureInfo.InvariantCulture);
    private static int[] Numbers(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(N).ToArray();
    public static IReadOnlyList<int> Categories(string body)
    {
        var root = XElement.Parse("<SpawnAreaPoints>" + body + "</SpawnAreaPoints>");
        return root.Elements().Where(e => e.Element("m_XSize") is not null).Select(e => N(e.PreviousNode is XElement key ? key.Value : "0")).ToArray();
    }
    public static List<SpawnAreaPointDefinition> Read(string body)
    {
        var root = XElement.Parse("<SpawnAreaPoints>" + body + "</SpawnAreaPoints>");
        var result = new List<SpawnAreaPointDefinition>();
        foreach (var grid in root.Elements().Where(e => e.Element("m_XSize") is not null))
        {
            int category = N(((XElement)grid.PreviousNode!).Value);
            int width = N(grid.Element("m_XSize")!.Value), height = N(grid.Element("m_YSize")!.Value);
            var cells = new Dictionary<int, int[]>();
            var points = grid.Element("m_AreaPointGrid")?.Elements().ToArray() ?? [];
            for (int i = 0; i + 1 < points.Length; i += 2) cells[N(points[i].Value)] = Numbers(points[i + 1].Value);
            var rects = grid.Element("m_AreaRect")?.Elements().ToArray() ?? [];
            var seen = new HashSet<int>();
            for (int i = 0; i + 1 < rects.Length; i += 2)
            {
                int id = N(rects[i].Value); seen.Add(id); var b = Numbers(rects[i + 1].Value);
                if (b.Length != 4) throw new FormatException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Rectangle d’apparition invalide."));
                result.Add(new() { CategoryId = category, AreaId = id, GridWidth = width, GridHeight = height,
                    Bounds = new RectI(b[0], b[1], b[2], b[3]), Cells = cells.GetValueOrDefault(id) ?? [],
                    Position = new Float3((b[0] + b[2]) / 2f, 0, (b[1] + b[3]) / 2f), Tag = Anno1800IslandTool.Core.Localization.TextCatalog.F($"Catégorie {category} · zone {id}") });
            }
            foreach (var pair in cells.Where(p => !seen.Contains(p.Key)))
            {
                var valid = pair.Value.Where(c => c >= 0 && c < (long)width*height).ToArray();
                if (valid.Length == 0 || width <= 0) continue;
                var b = new RectI(valid.Min(c => c % width), valid.Min(c => c / width), valid.Max(c => c % width)+1, valid.Max(c => c / width)+1);
                result.Add(new() { CategoryId=category, AreaId=pair.Key, GridWidth=width, GridHeight=height, Bounds=b, Cells=valid,
                    Position=new Float3((b.Left+b.Right)/2f,0,(b.Top+b.Bottom)/2f), Tag=Anno1800IslandTool.Core.Localization.TextCatalog.F($"Catégorie {category} · zone {pair.Key}") });
            }
        }
        return result;
    }
    public static string Write(string body, IReadOnlyList<SpawnAreaPointDefinition> areas)
    {
        var root = XElement.Parse("<SpawnAreaPoints>" + body + "</SpawnAreaPoints>");
        if (areas.Any(a => a.CategoryId is null || a.AreaId is null || a.Bounds is null))
            throw new InvalidOperationException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Chaque apparition native doit avoir une catégorie et une zone."));
        foreach (var group in areas.GroupBy(a => a.CategoryId!.Value))
        {
            if (group.Select(a => a.AreaId).Distinct().Count() != group.Count()) throw new InvalidOperationException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Identifiant de zone dupliqué."));
            if (!root.Elements().Any(e => e.Element("m_XSize") is not null && ((XElement)e.PreviousNode!).Value == group.Key.ToString(CultureInfo.InvariantCulture)))
                root.Add(new XElement("None", group.Key), new XElement("None", new XElement("m_XSize", group.First().GridWidth), new XElement("m_YSize", group.First().GridHeight), new XElement("m_AreaPointGrid"), new XElement("m_AreaRect")));
        }
        foreach (var grid in root.Elements().Where(e => e.Element("m_XSize") is not null).ToArray())
        {
            int category = N(((XElement)grid.PreviousNode!).Value);
            int width = N(grid.Element("m_XSize")!.Value), height = N(grid.Element("m_YSize")!.Value);
            var points = new XElement("m_AreaPointGrid"); var rects = new XElement("m_AreaRect");
            foreach (var a in areas.Where(a => a.CategoryId == category))
            {
                var b = a.Bounds!.Value;
                var membership = a.Cells;
                if (a.GridWidth != width || a.GridHeight != height)
                {
                    if (a.GridWidth <= 0) throw new InvalidOperationException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Grille d’apparition invalide."));
                    b = new RectI(Math.Clamp(b.Left, 0, width), Math.Clamp(b.Top, 0, height), Math.Clamp(b.Right, 0, width), Math.Clamp(b.Bottom, 0, height));
                    membership = a.Cells.Where(i => i % a.GridWidth < width && i / a.GridWidth < height).Select(i => i / a.GridWidth * width + i % a.GridWidth).ToArray();
                    if (b.Right <= b.Left || b.Bottom <= b.Top) continue;
                }
                if ( b.Left < 0 || b.Top < 0 || b.Right > width || b.Bottom > height || b.Right <= b.Left || b.Bottom <= b.Top || membership.Any(i => i < 0 || i >= (long)width * height || i % width < b.Left || i % width >= b.Right || i / width < b.Top || i / width >= b.Bottom))
                    throw new InvalidOperationException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Zone d’apparition hors grille ou incohérente."));
                points.Add(new XElement("None", a.AreaId), new XElement("None", string.Join(" ", membership)));
                rects.Add(new XElement("None", a.AreaId), new XElement("None", $"{b.Left} {b.Top} {b.Right} {b.Bottom}"));
            }
            if (grid.Element("m_AreaPointGrid") is { } oldPoints) oldPoints.ReplaceWith(points); else grid.Add(points);
            if (grid.Element("m_AreaRect") is { } oldRects) oldRects.ReplaceWith(rects); else grid.Add(rects);
        }
        return root.ToString(SaveOptions.DisableFormatting);
    }
}
