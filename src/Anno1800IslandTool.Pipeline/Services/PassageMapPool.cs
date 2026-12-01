using Anno1800IslandTool.Core.Localization;
using System.Xml.Linq;

namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>The same map assets and selection criteria are exported by every Arctic Large provider.</summary>
internal static class PassageMapPool
{
    internal const int FirstGuid = 2122389997, Count = 3;
    internal static bool Reserved(int guid) => guid >= FirstGuid && guid < FirstGuid + Count;
    internal static string World(int index) => index == 0 ? ArcticPassageExport.World :
        $"data/dlc03/sessions/maps/islandtool_passage_{index}/islandtool_passage_{index}.a7t";

    internal static bool SharedMap(XElement asset) =>
        int.TryParse(asset.Element("Values")?.Element("Standard")?.Element("GUID")?.Value, out var guid) && Reserved(guid) &&
        asset.Element("BaseAssetGUID")?.Value == "112793" &&
        asset.Element("Values")?.Element("MapTemplate")?.Element("TemplateFilename")?.Value == World(guid-FirstGuid);

    internal static void Register(XElement root)
    {
        for (int i = 0; i < Count; ++i)
        {
            int guid = FirstGuid + i;
            var asset = new XElement("Asset", new XElement("BaseAssetGUID",112793),
                new XElement("Values", new XElement("Standard",new XElement("GUID",guid),new XElement("Name",$"IslandTool.Passage.{i}")),
                    new XElement("MapTemplate",new XElement("TemplateFilename",World(i)),new XElement("TemplateMapType","Archipelago"),new XElement("TemplateSubRegion","SecondaryRegion"))));
            var existing = root.Descendants("Asset").FirstOrDefault(n=>n.Element("Values")?.Element("Standard")?.Element("GUID")?.Value==guid.ToString());
            if (existing != null && !SharedMap(existing)) throw new InvalidDataException(TextCatalog.F($"Conflit de GUID : {guid}"));
            if (existing == null) root.Add(new XElement("ModOp",new XAttribute("Type","add"),
                new XAttribute("Path",$"//Assets[Asset/Values/Standard/GUID='112793' and not(Asset/Values/Standard/GUID='{guid}')]"),asset));
        }
        void Patch(string type, string path, params XElement[] children)
        {
            var op = new XElement("ModOp",new XAttribute("Type",type),new XAttribute("GUID",180045),new XAttribute("Path",path),children);
            if (!root.Elements().Any(n=>XNode.DeepEquals(n,op))) root.Add(op);
        }
        // SessionModerateRandom declares the same session properties as SessionArctic,
        // plus the game's native MapGeneratorInput. Keep the actual region and participants.
        Patch("replace","/Template",new XElement("Template","SessionModerateRandom"));
        Patch("merge","/Values", new XElement("Session",new XElement("MapTemplate",0)),
            new XElement("MapGeneratorInput",new XElement("SessionSize","Large"),new XElement("SetIslandSizes","Large"),
                new XElement("SetRegion","Arctic"),new XElement("SetMapType","Archipelago"),new XElement("SetSubRegion","SecondaryRegion")));
    }
}
