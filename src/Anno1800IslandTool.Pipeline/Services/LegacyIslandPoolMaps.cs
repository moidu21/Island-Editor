using System.Xml.Linq;
using Anno1800IslandTool.Formats.Readers;
using Anno1800IslandTool.Pipeline.Export;

namespace Anno1800IslandTool.Pipeline.Services;

// Update an existing editor slot only when its last locally registered island
// has moved to the shared pool. Working copies are outside the user's mod.
internal sealed class LegacyIslandPoolMaps(IslandTools tools, IslandToolProcess process)
{
    public async Task UpdateAsync(XElement previous, string oldRoot, string merged, string work, CancellationToken token)
    {
        string? label = previous.Element("AllowedIslandTemplateLabel")?.Value;
        string? region = previous.Element("IslandRegion")?.Value;
        if (label == null || region == null || label == IslandTemplatePools.SharedLabel) return;
        var fields = label.Split('_');
        if (fields.Length != 4 || fields[0] != "islandtool" || fields[1] != "session" ||
            !int.TryParse(fields[2], out int sessionGuid)) return;
        var session = new Anno1800IslandTool.Core.Models.CustomSessionSettings { Guid = sessionGuid };
        var map = GameIslandCatalog.SafePath(merged, Path.ChangeExtension(session.MapPath, "a7tinfo"));
        if (!File.Exists(map)) return;

        var assets = XDocument.Load(GameIslandCatalog.SafePath(merged, RandomIslandIntegration.AssetsPath));
        if (assets.Descendants("RandomIsland").Any(i => i.Element("IslandRegion")?.Value == region &&
            i.Element("AllowedIslandTemplateLabel")?.Value == label)) return;

        string scratch = Path.Combine(work, "legacy-pool");
        Directory.CreateDirectory(scratch);
        var oldInfo = Path.ChangeExtension(previous.Element("FilePath")!.Value, "a7minfo");
        var info = Path.Combine(scratch, "original.a7minfo");
        File.Copy(GameIslandCatalog.SafePath(oldRoot, oldInfo), info, true);
        await process.FileDbAsync(scratch, ["decompress","-f",info,"-i",Path.Combine(tools.Formats,"a7minfo.xml"),"-y"], token);
        if (new IslandRootReader().Read(File.ReadAllText(Path.ChangeExtension(info,"xml"))).MapSize != 768) return;

        string native = Path.Combine(scratch,"map.a7tinfo");
        string xml = Path.ChangeExtension(native,"xml");
        string format = Path.Combine(Path.GetDirectoryName(tools.FileDbReader)!,"FileFormats","a7tinfo.xml");
        token.ThrowIfCancellationRequested();
        File.Copy(map, native, true);
        await process.FileDbAsync(scratch, ["decompress","-f",native,"-i",format,"-y"], token);
        var doc = XDocument.Load(xml);
        if (!PromoteSlots(doc,label)) return;
        File.WriteAllText(xml,doc.Root!.ToString());
        await process.FileDbAsync(scratch, ["compress","-f",xml,"-i",format,"-c","2","-o","a7tinfo","-y"], token);
        await process.FileDbAsync(scratch, ["decompress","-f",native,"-i",format,"-y"], token);
        if (!XNode.DeepEquals(doc.Root,XDocument.Load(xml).Root)) throw new InvalidDataException("A7TINFO: " + map);
        File.Copy(native, map, true);
    }

    internal static bool PromoteSlots(XDocument doc, string label)
    {
        bool changed = false;
        foreach (var slot in doc.Descendants("TemplateElement").Where(RegionalPlacement.Random).Elements("Element"))
        {
            if (slot.Element("MapFilePath") != null || slot.Element("IslandLabel")?.Value != label ||
                (slot.Element("Config")?.Element("Type")?.Element("id")?.Value is not (null or "0" or "Normal"))) continue;
            slot.SetElementValue("IslandLabel", IslandTemplatePools.SharedLabel);
            slot.SetElementValue("Size","Large");
            changed = true;
        }
        return changed;
    }

    internal static bool IsVanillaMapOfRegion(string path, string region)
    {
        if (path.Contains("/scenario",StringComparison.OrdinalIgnoreCase)) return false;
        return region switch {
            "Moderate" => path.Contains("/maps/pool/moderate/",StringComparison.OrdinalIgnoreCase) ||
                          path.Contains("/maps/campaign/moderate/",StringComparison.OrdinalIgnoreCase) || path.Contains("/maps/sunken_treasures/",StringComparison.OrdinalIgnoreCase),
            "Colony01" => path.Contains("/maps/pool/colony01/",StringComparison.OrdinalIgnoreCase) || path.Contains("/maps/campaign/colony01/",StringComparison.OrdinalIgnoreCase),
            "Arctic" => path.Contains("/maps/colony_03_sp/",StringComparison.OrdinalIgnoreCase),
            "Africa" => path.Contains("/maps/land_of_lions/",StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }
}
