using System.Buffers.Binary;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Localization;

namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>One shared random Large berth for The Passage. Preserve all authored scenario elements.</summary>
public sealed class ArcticPassageExport(IslandTools tools, IslandToolProcess process)
{
    public const string Label = "islandtool_arctic_large";
    public const int Footprint = 512;
    public const string World = "data/dlc03/sessions/maps/colony_03_sp/colony_03_sp.a7t";
    public sealed record Placement(int Side, int Offset, bool Changed)
    {
        internal IReadOnlyList<PassageSection> Sections { get; init; } = [];
    }
    static string? IslandLabel(XElement n) => n.Element("Element")?.Element("IslandLabel")?.Value;
    static void SetPosition(XElement n, int x, int y) => n.Element("Element")!.SetElementValue("Position", $"{x} {y}");

    public static Placement Arrange(XDocument doc, Func<string, int> fixedSize, int variant = 0)
    {
        var map = doc.Descendants("MapTemplate").Single();
        var before = new XElement(map);
        var original = map.Elements("TemplateElement").ToArray();
        var continent = original.Single(n => IslandLabel(n) == "arctic_continental_island");
        var anchor = MapPlacement.Bounds(continent, fixedSize);
        var dimensions = MapPlacement.Numbers(map.Element("Size")!.Value);
        // In the native Passage the mainland reaches the maximum of both axes.
        if (variant < 0 || variant >= PassageMapPool.Count) throw new ArgumentOutOfRangeException(nameof(variant));
        int side = Math.Max(ArcticPassageLayout.Size, dimensions.Max()) + 64 * variant;
        int offset = side - anchor.X - anchor.Size;
        if (dimensions[0] != dimensions[1] || offset < 0 || offset % 8 != 0 ||
            anchor.X != anchor.Y || side > 4096 || side % 64 != 0)
            throw new InvalidDataException(TextCatalog.T("L’emplacement du continent est incompatible avec cette carte du Passage."));
        const int low = 144;
        int high = side - 24;
        map.SetElementValue("Size", $"{side} {side}");
        map.SetElementValue("PlayableArea", $"{low} {low} {high} {high}");

        var fillers = ArcticPassageLayout.FillerIslands();
        var large = RandomMapLayout.RandomIslandElement("0 0", "Large", Label);
        var planned = new[] { large }.Concat(fillers.Skip(variant * 3).Concat(fillers.Take(variant * 3))
            .OrderByDescending(n => MapPlacement.Width(n, fixedSize))).ToArray();
        var labels = planned.Select(IslandLabel).ToHashSet(StringComparer.Ordinal);
        var fixedNodes = new List<XElement>();
        var occupied = new List<MapPlacement.Box>();
        var ships = new List<XElement>();
        foreach (var n in original.Where(n => !labels.Contains(IslandLabel(n))))
        {
            var box = MapPlacement.Bounds(n, fixedSize);
            var shifted = new MapPlacement.Box(box.X + offset, box.Y + offset, box.Size);
            if (shifted.X < 0 || shifted.Y < 0 || shifted.X + shifted.Size > side || shifted.Y + shifted.Size > side)
                throw new InvalidDataException(TextCatalog.T("Une île ajoutée dépasse les limites de placement de la carte."));
            if (offset != 0) SetPosition(n, shifted.X, shifted.Y);
            if (n.Element("ElementType")?.Value == "2") ships.Add(n);
            else fixedNodes.Add(n);
        }
        var sections = MoveScenarioSections(fixedNodes, fixedSize, variant, side);
        occupied.AddRange(fixedNodes.Select(n => MapPlacement.Bounds(n, fixedSize)));
        // Spread the additional islands across the water outside the vanilla cluster.
        // Leave the native islands, their baked terrain and their quest actors in register.
        int west = occupied.Min(o => o.X), south = occupied.Min(o => o.Y);
        foreach (var prototype in planned)
        {
            string label = IslandLabel(prototype)!;
            var n = original.SingleOrDefault(e => IslandLabel(e) == label);
            if (n != null)
            {
                if (n.Element("ElementType")?.Value != prototype.Element("ElementType")?.Value ||
                    n.Element("Element")?.Element("MapFilePath")?.Value != prototype.Element("Element")?.Element("MapFilePath")?.Value ||
                    (label == Label && (n.Element("Element")?.Element("Size")?.Value != "Large" ||
                     n.Descendants("Config").FirstOrDefault()?.Element("Type")?.Element("id")?.Value != "Normal")))
                    throw new InvalidDataException(TextCatalog.T("L’emplacement Large du Passage est incompatible avec cette carte."));
                n.Remove();
            }
            else n = prototype;
            int width = MapPlacement.Width(n, fixedSize);
            bool Suitable(MapPlacement.Box box)
            {
                if (label == Label && variant == 1) return box.X > side/2 && box.Y + box.Size < side/2;
                if (label == Label && variant == 2) return box.Y > side/2 && box.X + box.Size < side/2;
                return box.X + box.Size <= west || box.Y + box.Size <= south;
            }
            var berth = MapPlacement.FindDistributed(map, width, occupied, MapPlacement.Gap, Suitable)
                ?? MapPlacement.FindDistributed(map, width, occupied)
                ?? throw new InvalidDataException(TextCatalog.T("Aucun espace navigable pour une grande île dans le Passage."));
            SetPosition(n, berth.X, berth.Y);
            map.Add(n);
            occupied.Add(berth);
        }
        foreach (var ship in ships)
        {
            var current = MapPlacement.Bounds(ship, fixedSize);
            // Use the nearest safe edge to the original starting point.
            int first = low + MapPlacement.Gap, last = high - MapPlacement.Gap - current.Size;
            var points = Enumerable.Range(0, (last-first)/8+1).Select(i => first + 8*i);
            var best = points.SelectMany(p => new[] { new MapPlacement.Box(first,p,current.Size), new(last,p,current.Size),
                    new(p,first,current.Size), new(p,last,current.Size) })
                .Where(b => !occupied.Any(o => b.Conflicts(o)))
                .OrderBy(b => (long)(b.X-current.X)*(b.X-current.X) + (long)(b.Y-current.Y)*(b.Y-current.Y))
                .Select(b => (MapPlacement.Box?)b).FirstOrDefault()
                ?? throw new InvalidDataException(TextCatalog.T("Aucun point bateau libre."));
            SetPosition(ship, best.X, best.Y);
            occupied.Add(best);
        }
        map.SetElementValue("ElementCount", map.Elements("TemplateElement").Count());
        if (variant != 0) VaryScenery(map, fixedSize, variant);
        MapPlacement.Validate(doc, fixedSize);
        return new(side, offset, !XNode.DeepEquals(before, map)) { Sections = sections };
    }

    private static void VaryScenery(XElement map, Func<string,int> fixedSize, int variant)
    {
        var elements = map.Elements("TemplateElement").Select(n => n.Element("Element")!).ToArray();
        // Keep the four labelled gas islands, the continent, Nate and the Inuits on
        // their original assets. Added fillers have no baked island in the session grid.
        foreach (var e in elements)
        {
            string label=e.Element("IslandLabel")?.Value ?? "";
            var path=e.Element("MapFilePath");
            if (path == null || !label.StartsWith("islandtool_added_",StringComparison.Ordinal)) continue;
            string name=Path.GetFileNameWithoutExtension(path.Value);
            if (!name.StartsWith("colony03_",StringComparison.Ordinal)) continue;
            int split=name.LastIndexOf('_');
            if (!int.TryParse(name.AsSpan(split+1),out int id)) continue;
            (int first,int count)=name[..split] switch
            {
                "colony03_d" when id is >=1 and <=17 => (1,17),
                "colony03_a02" when id is >=1 and <=4 => (1,4),
                "colony03_a01" when id is >=1 and <=3 => (1,3),
                "colony03_a01" when id is >=5 and <=8 => (5,4),
                _ => (0,0)
            };
            if (count==0) continue;
            int next=first+(id-first+variant*(count==17?5:1))%count;
            var alternative=PoolIsland(name[..split],next);
            if (fixedSize(alternative)!=fixedSize(path.Value)) throw new InvalidDataException(TextCatalog.T("Emprises incompatibles : ")+alternative);
            path.Value=alternative;
        }
    }

    private static string PoolIsland(string prefix, int id)
    {
        var name=$"{prefix}_{id:D2}";
        return $"data/dlc03/sessions/islands/pool/{name}/{name}.a7m";
    }

    private static List<PassageSection> MoveScenarioSections(List<XElement> nodes, Func<string,int> fixedSize, int variant, int side)
    {
        var moves = new List<PassageSection>();
        if (variant == 0) return moves;
        // These are berths in the extra sea around the authored map. Move complete
        // intersecting groups, including the small icebergs around the gas plateaus.
        (string Label, int X, int Y)[] destinations = variant == 1
            ? [("gas_island03",320,1152), ("gas_island04",1472,256), ("gas_island01",320,1856), ("arctic_oldnate_island",960,448)]
            : [("gas_island03",1216,320), ("gas_island04",352,256), ("gas_island01",1856,384), ("arctic_oldnate_island",576,1056)];
        var boxes = nodes.ToDictionary(n=>n,n=>MapPlacement.Bounds(n,fixedSize));
        var all = boxes.Values.ToList();
        foreach (var (label, toX, toY) in destinations)
        {
            var seed = nodes.Single(n=>IslandLabel(n)==label);
            var first = boxes[seed];
            int x=first.X, y=first.Y, right=x+first.Size, bottom=y+first.Size;
            bool extended;
            do
            {
                extended=false;
                foreach(var b in all)
                {
                    if(b.X>=right || b.Y>=bottom || b.X+b.Size<=x || b.Y+b.Size<=y) continue;
                    var bounds=(Math.Min(x,b.X),Math.Min(y,b.Y),Math.Max(right,b.X+b.Size),Math.Max(bottom,b.Y+b.Size));
                    if(bounds==(x,y,right,bottom))continue;
                    (x,y,right,bottom)=bounds;
                    extended=true;
                }
            } while(extended);
            var move = new PassageSection(x,y,right-x,bottom-y,toX,toY);
            if ((x|y|move.Width|move.Height|toX|toY)%8!=0 || toX+move.Width>side || toY+move.Height>side ||
                all.Any(b=> b.X<toX+move.Width+MapPlacement.Gap && b.X+b.Size>toX-MapPlacement.Gap &&
                            b.Y<toY+move.Height+MapPlacement.Gap && b.Y+b.Size>toY-MapPlacement.Gap))
                throw new InvalidDataException(TextCatalog.T("Aucune zone libre pour déplacer le groupe du Passage : ")+label);
            moves.Add(move);
            // Move every island in this complete source rectangle.
            foreach(var pair in boxes)
            {
                var b=pair.Value;
                if(b.X<x || b.X>=right || b.Y<y || b.Y>=bottom)continue;
                SetPosition(pair.Key,toX+b.X-x,toY+b.Y-y);
            }
        }
        // A vanilla iceberg has baked depth and water masks. Exchange entire isolated
        // berths of equal size so its native model, seabed and rotation travel together.
        var ice = nodes.Where(n=>string.IsNullOrEmpty(IslandLabel(n)) &&
            n.Descendants("MapFilePath").FirstOrDefault()?.Value.Contains("/colony03_d_",StringComparison.Ordinal)==true)
            .Where(n=>
            {
                var box=boxes[n];
                return box.Size==64 && !nodes.Any(other=>other!=n && boxes[other].Conflicts(box,8)) &&
                    !moves.Any(m=>box.X<m.X+m.Width+8 && box.X+box.Size+8>m.X && box.Y<m.Y+m.Height+8 && box.Y+box.Size+8>m.Y);
            }).OrderBy(n=>boxes[n].Y).ThenBy(n=>boxes[n].X).ToArray();
        int half=ice.Length/2;
        for(int i=0;i<half;i++)
        {
            var a=ice[i];
            var b=ice[variant==1 ? half+i : ice.Length-1-i];
            var from=boxes[a]; var to=boxes[b];
            moves.Add(new PassageSection(from.X,from.Y,from.Size,from.Size,to.X,to.Y));
            SetPosition(a,to.X,to.Y);
            SetPosition(b,from.X,from.Y);
        }
        // Independent, invertible exchanges are needed by the native world grids.
        var rectangles=moves.SelectMany(m=>new[]{(m.X,m.Y,m.Width,m.Height),(m.ToX,m.ToY,m.Width,m.Height)}).ToArray();
        for(int i=0;i<rectangles.Length;i++)
            foreach(var b in rectangles.Skip(i+1))
            {
                var a=rectangles[i];
                if(a.Item1<b.Item1+b.Width && b.Item1<a.Item1+a.Width && a.Item2<b.Item2+b.Height && b.Item2<a.Item2+a.Height)
                    throw new InvalidDataException(TextCatalog.T("Deux zones de déplacement du Passage se recouvrent."));
            }
        return moves;
    }

    public async Task ApplyAsync(string gameFolder, string compiled, string work, string? existing, CancellationToken token)
    {
        var stage = Directory.CreateDirectory(Path.Combine(work, "arctic-passage")).FullName;
        var archives = GameIslandCatalog.Archives(gameFolder);
        string Local(string relative) => GameIslandCatalog.SafePath(stage, relative);
        async Task StageFiles(IEnumerable<string> paths)
        {
            var missing = new List<string>();
            foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string? source = existing == null ? null : GameIslandCatalog.SafePath(existing, path);
                if (!File.Exists(source)) { missing.Add(path); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(Local(path))!);
                File.Copy(source!, Local(path));
            }
            if (missing.Count > 0) await process.ExtractGameFilesAsync(archives, stage, missing, (_, _, _) => {}, token);
        }
        var info = Path.ChangeExtension(World, "a7tinfo");
        await StageFiles([World, info]);
        var format = Path.Combine(Path.GetDirectoryName(tools.FileDbReader)!, "FileFormats", "a7tinfo.xml");
        await process.FileDbAsync(stage, ["decompress", "-f", Local(info), "-i", format, "-y"], token);
        string xml = Path.ChangeExtension(Local(info), "xml");
        var layout = XDocument.Load(xml);
        var map = layout.Descendants("MapTemplate").Single();
        int[] oldSize = MapPlacement.Numbers(map.Element("Size")!.Value);
        var paths = map.Descendants("MapFilePath").Concat(ArcticPassageLayout.FillerIslands().SelectMany(n => n.Descendants("MapFilePath")))
            .Select(n => n.Value).Where(p => p.Length != 0)
            .Concat(Enumerable.Range(1,17).Select(i=>PoolIsland("colony03_d",i)))
            .Concat(Enumerable.Range(1,8).Where(i=>i!=4).Select(i=>PoolIsland("colony03_a01",i)))
            .Concat(Enumerable.Range(1,4).Select(i=>PoolIsland("colony03_a02",i)))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var metadata = paths.Select(p => Path.ChangeExtension(p, "a7minfo")).ToArray();
        await StageFiles(metadata);
        foreach (var batch in metadata.Chunk(24))
            await process.FileDbAsync(stage, ["decompress", "-f", ..batch.Select(Local), "-i", Path.Combine(tools.Formats, "a7minfo.xml"), "-y"], token);
        var widths = paths.ToDictionary(p => p, p => MapPlacement.Numbers(XElement.Load(Path.ChangeExtension(Local(p), "xml"))
            .Element("MapSize")!.Value).Max(), StringComparer.OrdinalIgnoreCase);
        var sourceLayout = layout;
        var pack = Directory.CreateDirectory(Path.Combine(stage, "world")).FullName;
        await process.RdaAsync(pack, ["extract", "-f", Local(World), "-o", pack, "--filter", ".*", "-y", "-n"], token);
        string data = Path.Combine(pack, "gamedata.data");
        await process.FileDbAsync(pack, ["decompress", "-f", data, "-y"], token);
        string gameXml = Path.ChangeExtension(data, "xml");
        string sourceGameXml = Path.Combine(stage,"source-world.xml");
        File.Move(gameXml,sourceGameXml);
        for (int variant=0; variant<PassageMapPool.Count; variant++)
        {
            token.ThrowIfCancellationRequested();
            await WriteVariant(variant);
        }
        async Task WriteVariant(int variant)
        {
            var variantLayout = new XDocument(sourceLayout);
            var placement = Arrange(variantLayout, p=>widths[p],variant);
            var game = XDocument.Load(sourceGameXml);
            var session = game.Root!.Element("GameSessionManager")!;
            byte[] dimensions = Convert.FromHexString(session.Element("TerrainManager")!.Element("WorldSize")!.Value);
            if (dimensions.Length != 8 || BinaryPrimitives.ReadInt32LittleEndian(dimensions) != oldSize[0] ||
                BinaryPrimitives.ReadInt32LittleEndian(dimensions.AsSpan(4)) != oldSize[1])
                throw new InvalidDataException(TextCatalog.T("Les dimensions du monde et de la carte du Passage diffèrent."));
            var playable = MapPlacement.Numbers(variantLayout.Descendants("MapTemplate").Single().Element("PlayableArea")!.Value);
            var worldOut = GameIslandCatalog.SafePath(compiled, PassageMapPool.World(variant));
            Directory.CreateDirectory(Path.GetDirectoryName(worldOut)!);
            bool reframe = placement.Side != oldSize[0] || placement.Offset != 0;
            var playableHex = string.Concat(playable.Select(n => Convert.ToHexString(BitConverter.GetBytes(n))));
            var settings = session.Element("SessionSettings")!;
            if (reframe || !playableHex.Equals(settings.Element("PlayableArea")?.Value, StringComparison.OrdinalIgnoreCase))
            {
                if (reframe) RandomMapWorldResize.Apply(game, placement.Side, playable, placement.Offset, trimEmptyBorder: true, sections: placement.Sections);
                else settings.SetElementValue("PlayableArea", playableHex);
                if (placement.Offset != 0) await TranslateAreasAsync(game, stage, placement.Offset, placement.Sections, token);
                // FileDBReader treats an XML declaration as a record. Give it the native root directly.
                File.WriteAllText(gameXml, game.Root!.ToString(SaveOptions.DisableFormatting));
                await process.FileDbAsync(pack, ["compress", "-f", gameXml, "-c", "2", "-o", "data", "-y"], token);
                if (new FileInfo(data).Length <= 40) throw new InvalidDataException(TextCatalog.T("Monde agrandi non produit : ") + World);
                File.Delete(gameXml);
                await process.RdaAsync(pack, ["pack", "-v", "2", "-f", ..Directory.GetFileSystemEntries(pack).Select(Path.GetFileName),
                    "-r", "-o", worldOut, "-y", "-n"], token);
            }
            else File.Copy(Local(World), worldOut);
            if (placement.Changed || variant != 0)
            {
                File.WriteAllText(xml, variantLayout.Root!.ToString());
                await process.FileDbAsync(stage, ["compress", "-f", xml, "-i", format, "-c", "2", "-o", "a7tinfo", "-y"], token);
                await process.FileDbAsync(stage, ["decompress", "-f", Local(info), "-i", format, "-y"], token);
                if (!XNode.DeepEquals(variantLayout.Root, XElement.Load(xml)))
                    throw new InvalidDataException(TextCatalog.T("Vérification native de la carte échouée : ") + info);
            }
            File.Copy(Local(info), Path.ChangeExtension(worldOut, "a7tinfo"));
        }
    }
    private async Task TranslateAreasAsync(XDocument game, string stage, int offset, IReadOnlyList<PassageSection> sections, CancellationToken token)
    {
        var dir = Directory.CreateDirectory(Path.Combine(stage, "areas")).FullName;
        int index = 0;
        foreach (var area in game.Descendants("AreaManagerData").Elements().Where(a => a.Element("Data") != null))
        {
            var file = Path.Combine(dir, $"area-{index++}.data");
            File.WriteAllBytes(file, Convert.FromHexString(area.Element("Data")!.Value));
            await process.FileDbAsync(dir, ["decompress", "-f", file, "-y"], token);
            var xml = Path.ChangeExtension(file, "xml");
            var actors = XDocument.Load(xml);
            RandomMapWorldResize.TranslatePositions(actors, offset, sections: sections);
            File.WriteAllText(xml, actors.Root!.ToString(SaveOptions.DisableFormatting));
            await process.FileDbAsync(dir, ["compress", "-f", xml, "-c", "2", "-o", "data", "-y"], token);
            var bytes = File.ReadAllBytes(file);
            if (bytes.Length <= 40 && actors.Root!.HasElements) throw new InvalidDataException(TextCatalog.T("Vérification native de la carte échouée : ") + file);
            area.SetElementValue("Data", Convert.ToHexString(bytes));
            area.SetElementValue("ByteCount", Convert.ToHexString(BitConverter.GetBytes(bytes.Length)));
        }
    }

}
