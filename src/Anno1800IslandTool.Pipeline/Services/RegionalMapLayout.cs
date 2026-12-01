using System.Xml.Linq;

namespace Anno1800IslandTool.Pipeline.Services;

public static class RegionalMapLayout
{
    public sealed record Filler(string Path, int Size);
    private static int[] Numbers(XElement e) => e.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
    public static RandomMapLayout.Result Adapt(XDocument source, int size, Func<string,int> fixedSize, IReadOnlyDictionary<string,int>? slotFootprints=null)
    {
        source=MapPlacement.Repair(source,fixedSize,slotFootprints);
        var label = RandomMapLayout.SlotLabel(size);
        var slots = source.Descendants("TemplateElement").Where(e => e.Element("Element")?.Element("IslandLabel")?.Value == label).ToArray();
        if (slots.Length > 1) throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Emplacement d’île réservé en double : ") + label);
        if (slots.Length == 1)
        {
            var position = Numbers(slots[0].Element("Element")!.Element("Position")!);
            if (position.Any(x => x % 8 != 0)) throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("L’emplacement réservé n’est pas aligné."));
            return new(new XDocument(source), 0, position[0], position[1], MapPlacement.Footprint(label,slotFootprints));
        }
        // Keep every existing island. Expand in the smallest supported increments only when needed.
        try { return RandomMapLayout.Adapt(source, size, fixedSize, false, slotFootprints); }
        catch (InvalidDataException e) when (e.Data.Contains("NoSafeSlot")) { }
        var map = source.Descendants("MapTemplate").Single(); var old = Numbers(map.Element("Size")!); var area = Numbers(map.Element("PlayableArea")!);
        if (old[0] != old[1]) throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("L’agrandissement des régions rectangulaires n’est pas pris en charge."));
        for (int side = ((old[0] + 255) / 256) * 256 + 256; side <= 4096; side += 256)
        {
            var candidate = new XDocument(source); var next = candidate.Descendants("MapTemplate").Single(); var delta = side - old[0];
            next.SetElementValue("Size", $"{side} {side}"); next.SetElementValue("PlayableArea", $"{area[0]} {area[1]} {area[2]+delta} {area[3]+delta}");
            try { return RandomMapLayout.Adapt(candidate, size, fixedSize, false, slotFootprints); }
            catch (InvalidDataException e) when (e.Data.Contains("NoSafeSlot")) { }
        }
        // At the engine limit only ordinary pool slots may be replaced; fixed/story islands remain protected.
        return RandomMapLayout.Adapt(source, size, fixedSize, false, slotFootprints);
    }

    public static int FillExpansion(XDocument doc, int originalSize, Func<string,int> fixedSize, IReadOnlyList<Filler> fillers, int[]? originalPlayable=null, IReadOnlyDictionary<string,int>? slotFootprints=null)
    {
        var map=doc.Descendants("MapTemplate").Single();var side=Numbers(map.Element("Size")!)[0];
        if(side<=originalSize || fillers.Count==0)return 0;
        var area=Numbers(map.Element("PlayableArea")!);
        var occupied=new List<(int X,int Y,int Size)>();
        foreach(var node in map.Elements("TemplateElement"))
        {
            var e=node.Element("Element")!;var xy=Numbers(e.Element("Position")!);var path=e.Element("MapFilePath")?.Value;
            int width=MapPlacement.Width(node,fixedSize,slotFootprints);
            occupied.Add((xy[0],xy[1],width));
        }
        int count=0;const int gap=96;
        // Cycle through size groups, choosing vanilla assets from the installed game.
        var used=map.Descendants("MapFilePath").Select(e=>e.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var groups=fillers.Where(f=>!used.Contains(f.Path)).GroupBy(f=>f.Size<=192?"Small":f.Size<=384?"Medium":"Large").OrderByDescending(g=>g.Max(f=>f.Size)).Select(g=>new Queue<Filler>(g.OrderBy(f=>f.Path,StringComparer.Ordinal))).ToArray();
        bool added=true;
        while(added && count<24)
        {
            added=false;
            foreach(var queue in groups)
            {
                if(queue.Count==0)continue;var f=queue.Dequeue();
                var place=MapPlacement.FindDistributed(map,f.Size,occupied.Select(o=>new MapPlacement.Box(o.X,o.Y,o.Size)).ToArray(),gap,
                    b=>!(b.X>=(originalPlayable?[0]??0) && b.Y>=(originalPlayable?[1]??0) && b.X+b.Size<=(originalPlayable?[2]??originalSize) && b.Y+b.Size<=(originalPlayable?[3]??originalSize)));
                if(place is not null)
                {
                    int x=place.Value.X,y=place.Value.Y;
                    map.Add(new XElement("TemplateElement",new XElement("ElementType",0),new XElement("Element",
                        new XElement("Position",$"{x} {y}"),new XElement("MapFilePath",f.Path),new XElement("Rotation90",count%4),
                        new XElement("IslandLabel","islandtool_filler_"+count+"_"+originalSize),
                        new XElement("RandomIslandConfig",new XElement("value",new XElement("Type",new XElement("id","Normal")),new XElement("Difficulty",new XElement("id","Normal")))),
                        new XElement("RandomizeFertilities",1),new XElement("MineSlotMapping"))));
                    occupied.Add((x,y,f.Size));count++;added=true;
                }
            }
        }
        map.SetElementValue("ElementCount",map.Elements("TemplateElement").Count());return count;
    }
    public static XDocument ResizeEditor(XDocument? original,int size)
    {
        var doc=original is null?ArcticPassageLayout.Editor():new XDocument(original);
        var root=doc.Root!;var dims=root.Element("Dimensions")??throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Dimensions de la carte d’édition manquantes."));
        dims.SetElementValue("X",size);dims.SetElementValue("Z",size);
        var chunks=root.Element("Chunks")??throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Blocs de la carte d’édition manquants."));chunks.RemoveNodes();
        for(int x=0;x<size/64;x++)chunks.Add(new XElement("Column",Enumerable.Range(0,size/64).Select(y=>new XElement("Chunk",$"{x}x{y}"))));
        return doc;
    }
}
