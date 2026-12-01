using System.IO;
using System.Xml;
using System.Xml.Linq;
using Anno1800IslandTool.Pipeline.Services;
namespace Anno1800IslandTool.UI;
internal static class ObjectDisplayNames
{
    private static IReadOnlyDictionary<string, string> names = new Dictionary<string, string>();
    private static Task? loading;
    private static string? loadedRoot;
    internal static string Get(string guid)
    {
        var mine = MineSlotService.Catalog.FirstOrDefault(m => m.Guid == guid)?.Label;
        if (mine is not null) return mine;
        if(guid is "112691" or "113750")return Anno1800IslandTool.Core.Localization.TextCatalog.T("Gisement de gaz arctique");
        if (DepositSlotService.IsDepositGuid(guid)) return guid is "100417" or "101061" ? "Puits d’argile" : Anno1800IslandTool.Core.Localization.TextCatalog.T("Puits de pétrole");
        return names.TryGetValue(guid, out var name) ? name : "Objet " + guid;
    }
    internal static Task LoadAsync()
    {
        var root = RdaGameResources.ActiveDataRoot;
        // The metadata cache may exist before a 3D preview has initialized ActiveDataRoot.
        root ??= Directory.Exists(RdaGameResources.CacheFolder) ? Directory.EnumerateDirectories(RdaGameResources.CacheFolder).Select(d => Path.Combine(d, "data")).FirstOrDefault(d => File.Exists(Path.Combine(d, "config/export/main/asset/assets.xml"))) : null;
        if (root is null) return Task.CompletedTask;
        if (root == loadedRoot && loading is not null) return loading;
        loadedRoot = root;
        return loading = Task.Run(() =>
        {
            var result = new Dictionary<string, string>();
            var path = Path.Combine(root, "config/export/main/asset/assets.xml");
            if (!File.Exists(path)) return;
            try
            {
                using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, IgnoreWhitespace = true });
                while (reader.Read())
                {
                    if (reader.NodeType != XmlNodeType.Element || reader.Name != "Asset") continue;
                    using var subtree = reader.ReadSubtree();
                    var standard = XElement.Load(subtree).Element("Values")?.Element("Standard");
                    var guid = standard?.Element("GUID")?.Value; var name = standard?.Element("Name")?.Value;
                    if (!string.IsNullOrWhiteSpace(guid) && !string.IsNullOrWhiteSpace(name)) result[guid] = name;
                }
                names = result;
            }
            catch (Exception ex) when (ex is IOException or XmlException or UnauthorizedAccessException) { }
        });
    }
}
