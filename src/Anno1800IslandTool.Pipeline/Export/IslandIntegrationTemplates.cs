using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
namespace Anno1800IslandTool.Pipeline.Export;

public static class IslandIntegrationTemplates
{
    private static string IslandName(IslandProject project)
    {
        var name=project.Metadata.IslandInternalName;
        if(string.IsNullOrWhiteSpace(name)) name=Path.GetFileNameWithoutExtension(project.RootFilePath ?? "island.xml");
        return name.ToLowerInvariant();
    }

    public static string ResolveMapPath(IslandProject project, RandomIslandSettings settings)
    {
        if (settings.SourceIslandPath is string imported) return imported;
        if (!string.IsNullOrWhiteSpace(project.AuthorName))
            return Services.IslandAuthor.MapPath(project, settings);
        var name = IslandName(project);
        string? source=null;
        if(!string.IsNullOrWhiteSpace(project.RawContent.RootText))
            source=XDocument.Parse(project.RawContent.RootText).Descendants("SourceMap").FirstOrDefault()?.Value;
        var path=(source ?? $"data/sessions/islands/pool/modded/{name}/{name}.a7m").Trim().Replace('\\','/');
        if (path.EndsWith(".a7me", StringComparison.OrdinalIgnoreCase))
            path = Services.CompiledIslandLayout.ResolveDestination(path, name);
        var slash=path.LastIndexOf('/');
        var oldName=Path.GetFileNameWithoutExtension(path);
        var parent=slash<0?"":path[..slash];
        // An exported rename updates the filename and its matching island directory,
        // retaining the biome/pool path supplied by SourceMap.
        if(parent.EndsWith("/"+oldName,StringComparison.OrdinalIgnoreCase)) parent=parent[..^oldName.Length]+name;
        path=(parent.Length==0?"":parent+"/")+name+".a7m";
        return settings.Enabled && settings.Guid > 0 && Services.IslandTemplatePools.UsesSharedPool(project.Root.MapSize, settings)
            ? Services.IslandTemplatePools.MapPath(path, settings.Guid) : path;
    }

    public static IReadOnlyDictionary<string,string> Create(IslandProject project)
    {
        var name = IslandName(project);
        var path = ResolveMapPath(project, project.RandomIsland);
        var asset=new XElement("ModOp",new XAttribute("Type","add"),new XAttribute("Path","//Assets[Asset/Values/Standard/GUID='112140']"),
            new XElement("Asset",new XElement("Template","Island"),new XElement("Values",
                new XElement("Standard",new XElement("GUID","CHANGEME"),new XElement("Name",name)),
                new XElement("Island",new XElement("NameOfIsland",name)))));
        // A fixed map island still needs RandomIslandConfig. Normal is portable:
        // Enbesa Starter fertility sets additionally require special island labels.
        var element=new XElement("Element",new XElement("Position","200 200"),new XElement("MapFilePath",path),
            new XElement("Rotation90","3"),new XElement("MineSlotMapping"),
            new XElement("RandomIslandConfig",new XElement("value",
                new XElement("Type",new XElement("id","Normal")),new XElement("Difficulty",new XElement("id","Normal")))));
        var materialName = (project.Rd3d.MaterialSetFileName ?? project.EffectiveMaterialSetName)
            .Replace('\\', '/').Split('/').Last();
        var arctic = materialName.StartsWith("arctic", StringComparison.OrdinalIgnoreCase);
        var assetText = asset.ToString();
        var arcticNote = Anno1800IslandTool.Core.Localization.TextCatalog.T("Arctique : conserver Normal par défaut. Pour Starter, remplacer Type/id par Starter et ajouter IslandLabel = starter_island dans Element. Conserver RandomizeFertilities = 1. Les correctifs de fertilités sont fournis dans addtoasset.xml pour Normal et Starter.");
        if (arctic)
        {
            element.Element("Rotation90")!.AddAfterSelf(
                new XElement("FertilityGuids"), new XElement("RandomizeFertilities", "1"));
            element.Add(new XComment(arcticNote));
            // Preserve vanilla eligibility and extend the confirmed pools to large islands.
            assetText += Environment.NewLine + FertilitySizePatch(
                "116937,116938,116939,116940,115977,116933,116935,116936,116927,116929,116930,116932", "Small;Large");
            assetText += Environment.NewLine + FertilitySizePatch(
                "115967,117055,117056,117060,117061,115969,117063,117064,117065,117066,115970,117067,117068,117069,117070", "Medium;Large");
        }
        var fixedElement=new XElement(element);
        var mapping=fixedElement.Element("MineSlotMapping")!;
        var unresolved=0;
        // Category 1 contains resource slots. Categories 3 and 15 contain work
        // areas/caves, whose IDs must never be assigned a resource in the map.
        var slotsXml=Anno1800IslandTool.Formats.Writers.SlotObjectsXmlWriter.Write(project.Root.SlotObjects,project.RawContent.RootText);
        if (!string.IsNullOrEmpty(slotsXml))
        {
            var blocks=XElement.Parse(slotsXml).Elements().ToArray();
            for(int i=0;i+1<blocks.Length;i+=2)
            {
                if(blocks[i].Element("value")?.Element("id")?.Value!="1") continue;
                foreach(var slot in blocks[i+1].Elements())
                {
                    var guid=slot.Element("ObjectGuid")!.Value;
                    // Clay and oil editor tools place generic slots with an
                    // unambiguous resource kind. Mines marked Random have none.
                    guid=guid switch { "100417"=>"101061", "100849"=>"101062", "113750"=>"112691", _=>guid };
                    if(guid is "1000029" or "614" or "116037")
                    {
                        unresolved++;
                        mapping.Add(new XComment(Anno1800IslandTool.Core.Localization.TextCatalog.T("Choisir un type de mine concret dans l’éditeur puis réexporter. / Select a concrete mine type in the editor and export again.")));
                        guid="CHANGEME_SLOT_GUID";
                    }
                    mapping.Add(new XElement("None",slot.Element("ObjectId")!.Value),new XElement("None",guid));
                }
            }
        }
        var instructions=Anno1800IslandTool.Core.Localization.TextCatalog.T("Remplacez CHANGEME par un GUID unique. addtoasset.xml est un fragment à insérer dans assets.xml. ")
            +Anno1800IslandTool.Core.Localization.TextCatalog.T("Le GUID 112140 désigne uniquement le conteneur d’insertion, pas la région. La région est celle de la session. ")
            +Anno1800IslandTool.Core.Localization.TextCatalog.T("Les deux formaptemplate sont au format FileDBReader/a7tinfo ; n’en insérer qu’un pour cette île. ")
            +Anno1800IslandTool.Core.Localization.TextCatalog.T("formaptemplate.xml : fertilités et gisements aléatoires selon les pools de la session. ")
            +Anno1800IslandTool.Core.Localization.TextCatalog.T("formaptemplate_filedb.xml : fertilités aléatoires, tous les gisements conservés (mines, argile, pétrole). ")
            +Anno1800IslandTool.Core.Localization.TextCatalog.T("Une MineSlotMapping non vide désactive le tirage de tous les gisements. Les régions doivent disposer des bâtiments adaptés aux ressources choisies. ")
            +Anno1800IslandTool.Core.Localization.TextCatalog.T("Le type Normal évite les conditions de libellé propres aux îles Starter d’Enbesa. ")
            +Anno1800IslandTool.Core.Localization.TextCatalog.T("Les ObjectId sont signés Int64 pour a7tinfo. Testez dans une nouvelle partie.");
        if(arctic) instructions += " " + arcticNote;
        if(unresolved>0) instructions += Anno1800IslandTool.Core.Localization.TextCatalog.F($" ATTENTION : {unresolved} mine(s) sans type concret : le modèle de gisements fixes contient CHANGEME_SLOT_GUID et doit être complété avant compilation. Le modèle tout aléatoire reste prêt à utiliser.");
        instructions += global::Anno1800IslandTool.Core.Localization.TextCatalog.T("\nassets.xml (data/config/export/main/asset) déclare une RandomIsland lorsque le tirage aléatoire est activé à l’export compilé. Le GUID réservé, la région, le type Normal et les conditions du modèle de carte déterminent son éligibilité. Pas de garantie d’apparition pour chaque seed. Les fichiers formaptemplate restent destinés au placement manuel. Les îles Small, Medium et Large participent au tirage des emplacements compatibles de leur biome dans les cartes du jeu. Les îles de 768 participent au pool partagé de leur biome pour les régions personnalisées équipées d’un emplacement de 768. Dans la vue 2D d’une région personnalisée, vous pouvez également choisir une île fixe. Ne confondez pas le GUID réservé RandomIsland avec le CHANGEME du fragment de placement manuel.");
        return new Dictionary<string,string>{[RandomIslandIntegration.AssetsPath]=RandomIslandIntegration.Create(project,path,name),
            [RandomIslandIntegration.SettingsPath]=System.Text.Json.JsonSerializer.Serialize(project.RandomIsland),
            ["addtoasset.xml"]=assetText,
            ["formaptemplate.xml"]=new XElement("TemplateElement",element).ToString(),
            ["formaptemplate_filedb.xml"]=new XElement("TemplateElement",fixedElement).ToString(),
            ["_anno1800islandtool/integration.txt"]=instructions};
    }
    private static XElement FertilitySizePatch(string guids, string sizes) =>
        new("ModOp", new XAttribute("Type", "replace"), new XAttribute("GUID", guids),
            new XAttribute("Path", "/Values/ResourceSetCondition/AllowedIslandSize"),
            new XElement("AllowedIslandSize", sizes));
}
