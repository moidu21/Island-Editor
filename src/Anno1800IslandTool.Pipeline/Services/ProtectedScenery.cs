using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;

namespace Anno1800IslandTool.Pipeline.Services;

public static class ProtectedScenery
{
    public const string Folder = "_protected_props/";

    public static bool IsSeeded(string file) => file.Replace('\\','/').Contains("/_seeded_props/",StringComparison.OrdinalIgnoreCase);

    public static bool? Destructible(string file, string? dataRoot)
    {
        file=file.Replace('\\','/');
        if(file.Contains("/" + Folder,StringComparison.OrdinalIgnoreCase)) return false;
        if(file.Contains("/_destructible_props/",StringComparison.OrdinalIgnoreCase)) return true;
        if(dataRoot is null || !file.StartsWith("data/",StringComparison.OrdinalIgnoreCase) || file.Split('/','\\').Contains("..")) return null;
        var path=Path.Combine(dataRoot,file[5..]);
        if(!File.Exists(path)) return null;
        var m=Regex.Match(File.ReadAllText(path),@"<Indestructible>([01])</");
        return m.Success ? m.Groups[1].Value=="0" : null;
    }

    // Preview the original resource: geometry and textures are unchanged.
    public static string PreviewResource(string file)
    {
        file=file.Replace('\\','/');
        foreach (var folder in new[] { Folder, "_destructible_props/" })
        {
            int at = file.IndexOf("/" + folder, StringComparison.OrdinalIgnoreCase);
            if (at >= 0) return file[(at + folder.Length + 1)..];
        }
        return file;
    }

    public static byte[] MakeIndestructible(byte[] resource) => SetIndestructible(resource, true);

    public static byte[] SetIndestructible(byte[] resource, bool indestructible)
    {
        var text = Encoding.UTF8.GetString(resource);
        var field = new Regex(@"(<Indestructible>)[^<]*(</(?:Indestructible)?>)");
        if (field.Matches(text).Count != 1)
            throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Le décor ne possède pas un champ Indestructible unique."));
        return Encoding.UTF8.GetBytes(field.Replace(text, "${1}" + (indestructible ? "1" : "0") + "${2}"));
    }

    public static void Add(IslandProject project, IReadOnlyList<SceneryPlacement> placements, string dataRoot)
    {
        var files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
        var next=new List<SceneryPlacement>(placements.Count);
        var refs=new Dictionary<(string,bool,bool),string>();
        foreach(var item in placements)
        {
            var key=(item.File,item.Destructible,item.Seeded);
            if(!refs.TryGetValue(key,out var resource))
                refs[key]=resource=Prepare(project,item,dataRoot,files);
            next.Add(item with { File=resource });
        }
        SceneryPlacementService.Add(project,next);
        foreach(var pair in files) project.GeneratedBinaryFileReplacements[pair.Key]=pair.Value;
    }

    public static string Prepare(IslandProject project,SceneryPlacement item,string dataRoot,IDictionary<string,byte[]> files)
    {
        var source = XDocument.Parse(project.RawContent.RootText).Descendants("SourceMap").FirstOrDefault()?.Value
            ?? throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("SourceMap absent : emplacement des décors indéterminé."));
        source = source.Replace('\\', '/');
        int slash = source.LastIndexOf('/');
        if (slash < 5 || !source.StartsWith("data/", StringComparison.OrdinalIgnoreCase) || source.Split('/').Contains(".."))
            throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("SourceMap invalide."));
        string archiveDirectory = Path.GetDirectoryName(project.RootFilePath ?? "")?.Replace('\\', '/') ?? "";
        if (archiveDirectory.Length > 0) archiveDirectory += "/";
        string file = PreviewResource(item.File.Replace('\\', '/'));
        if (!file.StartsWith("data/", StringComparison.OrdinalIgnoreCase) || file.Split('/').Contains("..")
            || !file.EndsWith(".prp", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Invalid prop resource."));
        if (!item.Destructible) SceneryConstructionBlocking.RememberBounds(project, file, dataRoot);
        string relative = (item.Seeded ? "_seeded_props/" : "") + (item.Destructible ? "_destructible_props/" : Folder) + file;
        if (!files.ContainsKey(archiveDirectory + relative)) files[archiveDirectory + relative] = SetIndestructible(File.ReadAllBytes(Path.Combine(dataRoot, file[5..])), !item.Destructible);
        return source[..(slash + 1)] + relative;
    }
}
