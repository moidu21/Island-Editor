using System.Text;
using System.Xml.Linq;
namespace Anno1800IslandTool.Pipeline.Services;

public sealed record CompiledIslandLayout(string IslandDirectory, string IslandName, string MaterialReference, string OriginalMaterialReference, byte[] MaterialBytes)
{
    private const string SetDirectory = "data/config/engine/material_sets/";
    public static CompiledIslandLayout Prepare(string inputRoot, string infoFile, string rdFile, XElement? info = null, string? mapPath = null, string? materialName = null)
    {
        info ??= XElement.Load(infoFile, LoadOptions.PreserveWhitespace);
        var source = mapPath ?? info.Descendants("SourceMap").FirstOrDefault()?.Value.Trim().Replace('\\','/')
            ?? throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("SourceMap absent : destination de l’île indéterminée."));
        source = ResolveDestination(source, Path.GetFileNameWithoutExtension(infoFile));
        var name = WorldMachineCleanImport.ValidateName(Path.GetFileNameWithoutExtension(source));
        var directory = source[..source.LastIndexOf('/')];
        var originalName = Path.GetFileNameWithoutExtension(source);
        if (directory.EndsWith("/" + originalName, StringComparison.OrdinalIgnoreCase))
            directory = directory[..^originalName.Length] + name;
        var rd = XDocument.Load(rdFile, LoadOptions.PreserveWhitespace);
        var field = rd.Descendants("MaterialSetFileName").SingleOrDefault();
        var original = string.IsNullOrWhiteSpace(field?.Value)
            ? SetDirectory + DefaultMaterialSetResolver.VanillaFallbackMaterialSet
            : field.Value.Trim().Replace('\\','/');
        ValidateResourcePath(original);
        byte[] bytes = ReadMaterial(inputRoot, original);
        // Validate the selected text before touching staged RD3D or creating output.
        _ = PreviewSceneReader.ParseConfig(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'));
        string reference = SetDirectory + (materialName ?? name) + ".xml";
        if (field is null)
        {
            var terrain = rd.Root?.Element("Terrain") ?? throw new InvalidDataException("RD3D: Terrain");
            terrain.Add(new XElement("MaterialSetFileName", reference));
        }
        else field.Value = reference;
        rd.Save(rdFile);
        info.Descendants("SourceMap").Single().Value = directory + "/" + name + ".a7m";
        File.WriteAllText(infoFile, info.ToString(SaveOptions.DisableFormatting));
        return new(directory,name,reference,original,bytes);
    }
    internal static string ResolveDestination(string source, string? selectedName = null)
    {
        source = source.Trim().Replace('\\','/');
        ValidateResourcePath(source);
        if (!System.Text.RegularExpressions.Regex.IsMatch(source,
            @"^data/(?:(?:dlc|eoy)[0-9]+/(?:scenario[0-9]+/)?)?sessions/(?:_benchmark/)?islands/.+\.a7me?$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Chemin d’île invalide.") + " " + source);
        if (!source.EndsWith(".a7me", StringComparison.OrdinalIgnoreCase)) return source;
        var original = Path.GetFileNameWithoutExtension(source);
        var name = WorldMachineCleanImport.ValidateName(selectedName ?? original);
        var parent = source[..source.LastIndexOf('/')];
        // A river variant can point to the same editor source as the plain island.
        // Give installed variants their own output even when both share a directory.
        if (name.Equals(original, StringComparison.OrdinalIgnoreCase) ||
            GameIslandChoice.IsSurveyedVariant($"{parent}/{name}.a7minfo"))
            return $"data/sessions/islands/pool/modded/{name}/{name}.a7m";
        if (parent.EndsWith("/" + original, StringComparison.OrdinalIgnoreCase))
            parent = parent[..^original.Length] + name;
        return $"{parent}/{name}.a7m";
    }

    private static void ValidateResourcePath(string path)
    {
        if(string.IsNullOrWhiteSpace(path) || path.Contains(':') || Path.IsPathRooted(path) || path.Split('/').Any(p=>p is ".." or "." or ""))
            throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Chemin de ressource invalide : ") + path);
    }
    private static byte[] ReadMaterial(string root, string reference)
    {
        var path=GameIslandCatalog.SafePath(root,reference);
        if(File.Exists(path) && !reference.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))return File.ReadAllBytes(path);
        var link=reference.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)?path:path+".lnk";
        if(File.Exists(link))
        {
            var target=File.ReadAllText(link).Trim().Replace('\\','/');ValidateResourcePath(target);
            var resolved=GameIslandCatalog.SafePath(root,target);
            if(!File.Exists(resolved))throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Le lien materialset pointe vers un fichier absent : ") + target);
            return File.ReadAllBytes(resolved);
        }
        var resource=Path.ChangeExtension(path,".materialset");
        if(File.Exists(resource))return File.ReadAllBytes(resource);
        // Loose interpreted archives sometimes store the selected set by basename.
        var matches=Directory.GetFiles(root,Path.GetFileName(reference),SearchOption.AllDirectories);
        if(matches.Length==1)return File.ReadAllBytes(matches[0]);
        if(matches.Length>1)throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Plusieurs materialsets correspondent à ") + reference);
        if(new EmbeddedMaterialSetLibrary().TryRead(reference,out var text))return Encoding.UTF8.GetBytes(text);
        throw new FileNotFoundException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Materialset introuvable : ") + reference);
    }
    public void WriteMaterialPair(string compiledRoot)
    {
        // CopyAssets may have emitted the old selected pair. Remove only that pair,
        // never texture resources, integration helpers or unrelated material sets.
        var oldXml=OriginalMaterialReference.EndsWith(".xml.lnk",StringComparison.OrdinalIgnoreCase)?OriginalMaterialReference[..^4]
            :Path.ChangeExtension(OriginalMaterialReference,".xml").Replace('\\','/');
        if(oldXml.StartsWith(SetDirectory,StringComparison.OrdinalIgnoreCase) && !oldXml.Equals(MaterialReference,StringComparison.Ordinal))
            foreach(var old in new[]{oldXml,oldXml+".lnk",Path.ChangeExtension(oldXml,".materialset")})
            {
                var staged=GameIslandCatalog.SafePath(compiledRoot,old);
                if(File.Exists(staged))File.Delete(staged);
            }
        var resource=Path.ChangeExtension(MaterialReference,".materialset").Replace('\\','/');
        var file=GameIslandCatalog.SafePath(compiledRoot,resource);Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file,MaterialBytes);
        File.WriteAllText(GameIslandCatalog.SafePath(compiledRoot,MaterialReference+".lnk"),resource,new UTF8Encoding(false));
    }
}
