using Anno1800IslandTool.Core.Localization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml.Linq;
using Anno1800IslandTool.Pipeline.Services;

namespace Anno1800IslandTool.Pipeline.Export;

/// <summary>Prepare in isolation; validate all collisions before committing to a mod.</summary>
public static class ExistingModExport
{
    /// <summary>Scan asset definitions, not references to base-game GUIDs. Includes split XML files.</summary>
    public static int? SuggestNextGuid(string source)
    {
        long maximum = 0;
        void Read(Stream stream, string name)
        {
            XDocument document;
            try
            {
                using var reader = System.Xml.XmlReader.Create(stream);
                reader.MoveToContent();
                // Native materials use anonymous </> closing tags. They contain
                // no asset definitions and must not be parsed as standard XML.
                if (reader.LocalName is "Material" or "MaterialSet") return;
                document = XDocument.Load(reader);
            }
            catch (System.Xml.XmlException ex) { throw new InvalidDataException(name + ": " + ex.Message, ex); }
            foreach (var standard in document.Descendants("Standard").Where(e => e.Parent?.Name == "Values" && e.Parent.Parent?.Name == "Asset"))
                if (!PassageMapPool.SharedMap(standard.Parent!.Parent!) && long.TryParse(standard.Element("GUID")?.Value, out var value) && value > maximum)
                    maximum = value;
        }
        if (Directory.Exists(source))
        {
            if (!File.Exists(Path.Combine(source, "modinfo.json")) || !Directory.Exists(Path.Combine(source, "data")))
                throw new InvalidDataException(TextCatalog.T("Choisissez le dossier du mod contenant directement modinfo.json et data."));
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
            foreach (var file in Directory.EnumerateFiles(Path.Combine(source, "data"), "*", options).Where(f => Path.GetExtension(f).Equals(".xml", StringComparison.OrdinalIgnoreCase)))
            { using var stream = File.OpenRead(file); Read(stream, file); }
        }
        else
        {
            using var zip = ZipFile.OpenRead(source);
            string Name(ZipArchiveEntry e) => e.FullName.Replace('\\', '/');
            var roots = zip.Entries.Where(e => Name(e).EndsWith("modinfo.json", StringComparison.OrdinalIgnoreCase))
                .Select(e => Name(e)[..^"modinfo.json".Length])
                .Where(prefix => zip.Entries.Any(e => Name(e).StartsWith(prefix + "data/", StringComparison.OrdinalIgnoreCase))).ToArray();
            if (roots.Length != 1) throw new InvalidDataException(TextCatalog.T("Sélectionnez un seul mod contenant modinfo.json et data."));
            foreach (var entry in zip.Entries.Where(e => Name(e).StartsWith(roots[0] + "data/", StringComparison.OrdinalIgnoreCase) && Name(e).EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
            { using var stream = entry.Open(); Read(stream, entry.FullName); }
        }
        if (maximum >= int.MaxValue) throw new InvalidDataException(TextCatalog.T("Impossible de proposer un GUID après le plus grand GUID du mod."));
        return maximum == 0 ? null : (int)maximum + 1;
    }

    public static string Snapshot(string source, string destination)
    {
        if(Directory.Exists(source) && (!File.Exists(Path.Combine(source,"modinfo.json")) || !Directory.Exists(Path.Combine(source,"data"))))
            throw new InvalidDataException(TextCatalog.T("Choisissez le dossier du mod contenant directement modinfo.json et data."));
        Directory.CreateDirectory(destination);
        if (Directory.Exists(source)) Copy(source, destination);
        else
        {
            using var zip = ZipFile.OpenRead(source);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in zip.Entries)
            {
                var relative = entry.FullName.Replace('\\', '/');
                if (relative.EndsWith('/')) continue;
                if (!seen.Add(relative)) throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Entrée dupliquée dans l’archive : ") + relative);
                var path = GameIslandCatalog.SafePath(destination, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                entry.ExtractToFile(path);
            }
        }
        var roots = Directory.GetFiles(destination, "modinfo.json", SearchOption.AllDirectories)
            .Select(Path.GetDirectoryName).Where(p => Directory.Exists(Path.Combine(p!, "data"))).ToArray();
        if (roots.Length != 1) throw new InvalidDataException(TextCatalog.T("Sélectionnez un seul mod contenant modinfo.json et data."));
        if(File.Exists(source)) File.WriteAllText(Path.Combine(destination,".source-zip-sha256"),Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source))));
        return roots[0]!;
    }

    public static string MergeAssets(string existing, string incoming)
    {
        var target = XDocument.Parse(existing); var added = XDocument.Parse(incoming);
        if (target.Root?.Name != "ModOps" || added.Root?.Name != "ModOps")
            throw new InvalidDataException(TextCatalog.T("assets.xml doit avoir une racine ModOps."));
        foreach (var operation in added.Root.Elements())
        {
            var clone = new XElement(operation);
            foreach (var asset in clone.Elements("Asset").ToArray())
            {
                string? guid = asset.Element("Values")?.Element("Standard")?.Element("GUID")?.Value;
                if (guid is null) throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("Asset sans GUID."));
                var newPath=asset.Element("Values")?.Element("RandomIsland")?.Element("FilePath")?.Value;
                if(newPath is not null && target.Descendants("Asset").Any(a =>
                    string.Equals(a.Element("Values")?.Element("RandomIsland")?.Element("FilePath")?.Value,newPath,StringComparison.OrdinalIgnoreCase)
                    && a.Element("Values")?.Element("Standard")?.Element("GUID")?.Value != guid))
                    throw new InvalidDataException(TextCatalog.T("Cette île existe déjà avec un autre GUID : ") + newPath);
                var matches = target.Descendants("Asset").Where(a => a.Element("Values")?.Element("Standard")?.Element("GUID")?.Value == guid).ToArray();
                if (matches.Length > 1) throw new InvalidDataException(global::Anno1800IslandTool.Core.Localization.TextCatalog.T("GUID dupliqué : ") + guid);
                if (matches.Length == 0) continue;
                string? PathOf(XElement a) => a.Element("Values")?.Element("RandomIsland")?.Element("FilePath")?.Value;
                bool ownSession=asset.Element("Values")?.Element("Standard")?.Element("Name")?.Value is string assetName
                    && (assetName=="IslandTool.Session."+guid || assetName=="IslandTool.Map."+(int.Parse(guid)-1))
                    && matches[0].Element("Values")?.Element("Standard")?.Element("Name")?.Value==assetName
                    && matches[0].Element("Template")?.Value==asset.Element("Template")?.Value;
                bool sharedMap = PassageMapPool.SharedMap(asset) && PassageMapPool.SharedMap(matches[0]);
                if (!ownSession && !sharedMap && (PathOf(asset) is null || !string.Equals(PathOf(asset), PathOf(matches[0]), StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException(TextCatalog.T("Conflit de GUID : ") + guid);
                matches[0].ReplaceWith(new XElement(asset)); asset.Remove();
            }
            if (operation.Elements("Asset").Any() && !clone.Elements("Asset").Any()) continue;
            if (!target.Root.Elements().Any(e => XNode.DeepEquals(e, clone))) target.Root.Add(clone);
        }
        return target.Root.ToString();
    }

    public static void Merge(string existingRoot, string compiledRoot, string resultRoot)
    {
        Copy(existingRoot, resultRoot);
        GameModPayload.MergeMetadata(existingRoot,compiledRoot,resultRoot);
        string assets = RandomIslandIntegration.AssetsPath;
        var oldAssets = GameIslandCatalog.SafePath(existingRoot, assets);
        var newAssets = GameIslandCatalog.SafePath(compiledRoot, assets);
        string? merged = File.Exists(oldAssets) && File.Exists(newAssets) ? MergeAssets(File.ReadAllText(oldAssets), File.ReadAllText(newAssets)) : null;
        var ownIslands = Directory.GetFiles(compiledRoot, "*.a7m", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(compiledRoot, Path.GetDirectoryName(f)!).Replace('\\', '/') + "/").ToArray();
        foreach (var file in Directory.GetFiles(compiledRoot, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(compiledRoot, file).Replace('\\', '/');
            if (rel.Equals("modinfo.json", StringComparison.OrdinalIgnoreCase)) continue;
            var target = GameIslandCatalog.SafePath(resultRoot, rel);
            if(rel==CustomSessionExport.WorldPatch && File.Exists(target)){File.WriteAllText(target,CustomSessionExport.MergeWorldPatch(File.ReadAllText(target),File.ReadAllText(file)));continue;}
            if(CustomSessionExport.IsSessionTextPath(rel) && File.Exists(target)){File.WriteAllText(target,CustomSessionExport.MergeNameTexts(File.ReadAllText(target),File.ReadAllText(file)));continue;}
            bool map = rel.Contains("/sessions/maps/", StringComparison.OrdinalIgnoreCase);
            bool owned = ownIslands.Any(p => rel.StartsWith(p, StringComparison.OrdinalIgnoreCase));
            if(rel.StartsWith("data/config/engine/material_sets/",StringComparison.OrdinalIgnoreCase))
            {
                var basename=Path.GetFileName(rel).Replace(".xml.lnk","",StringComparison.OrdinalIgnoreCase).Replace(".materialset","",StringComparison.OrdinalIgnoreCase);
                var references=Directory.GetFiles(existingRoot,"*.a7m",SearchOption.AllDirectories).Where(f=>Path.GetFileNameWithoutExtension(f).Equals(basename,StringComparison.OrdinalIgnoreCase)
                    || Path.GetFileName(Path.GetDirectoryName(f)).Equals(basename,StringComparison.OrdinalIgnoreCase)
                       && basename.StartsWith(Path.GetFileNameWithoutExtension(f)+"__",StringComparison.OrdinalIgnoreCase)
                       && int.TryParse(basename[(Path.GetFileNameWithoutExtension(f).Length+2)..],out _)).ToArray();
                owned=references.Length==1 && ownIslands.Contains(Path.GetRelativePath(existingRoot,Path.GetDirectoryName(references[0])!).Replace('\\','/')+"/",StringComparer.OrdinalIgnoreCase);
            }
            if (File.Exists(target) && rel != assets && !map && !owned && rel.StartsWith("data/", StringComparison.OrdinalIgnoreCase)
                && !SHA256.HashData(File.ReadAllBytes(file)).SequenceEqual(SHA256.HashData(File.ReadAllBytes(target))))
                throw new InvalidDataException(TextCatalog.T("Ressource déjà présente avec un contenu différent : ") + rel);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (rel == assets && merged is not null) File.WriteAllText(target, merged);
            else File.Copy(file, target, true);
        }
    }

    public static string Commit(string destination, string mergedRoot, string snapshotRoot, string? backupDirectory = null)
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N")[..8];
        if (File.Exists(destination))
        {
            var hash=Path.Combine(snapshotRoot,".source-zip-sha256");
            if(!File.Exists(hash))hash=Path.Combine(Path.GetDirectoryName(snapshotRoot)!,".source-zip-sha256");
            if(!File.Exists(hash) || File.ReadAllText(hash)!=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(destination))))
                throw new IOException(TextCatalog.T("Le mod a changé pendant l’export. Relancez l’opération."));
            var backup = BackupPath(destination, stamp, backupDirectory);
            var temporary = destination + ".partial-" + stamp;
            try
            {
                using (var original=ZipFile.OpenRead(destination))
                using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
                {
                    var metadata=original.Entries.Single(e=>e.FullName.Replace('\\','/').Split('/').Last()=="modinfo.json");
                    var prefix=metadata.FullName.Replace('\\','/')[..^"modinfo.json".Length];
                    var replacements=Directory.GetFiles(mergedRoot,"*",SearchOption.AllDirectories).Where(f=>Path.GetFileName(f)!=".source-zip-sha256")
                        .ToDictionary(f=>prefix+Path.GetRelativePath(mergedRoot,f).Replace('\\','/'),f=>f,StringComparer.OrdinalIgnoreCase);
                    foreach(var entry in original.Entries)
                    {
                        if(replacements.ContainsKey(entry.FullName.Replace('\\','/')))continue;
                        var copy=archive.CreateEntry(entry.FullName);using var input=entry.Open();using var output=copy.Open();input.CopyTo(output);
                    }
                    foreach(var item in replacements)archive.CreateEntryFromFile(item.Value,item.Key);
                }
                File.Copy(destination, backup);
                File.Replace(temporary, destination, null);
                return backup;
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        var backupZip = BackupPath(destination, stamp, backupDirectory);
        var current=Directory.GetFiles(destination,"*",SearchOption.AllDirectories).Select(f=>Path.GetRelativePath(destination,f)).Order(StringComparer.Ordinal).ToArray();
        var baseline=Directory.GetFiles(snapshotRoot,"*",SearchOption.AllDirectories).Select(f=>Path.GetRelativePath(snapshotRoot,f)).Order(StringComparer.Ordinal).ToArray();
        if(!current.SequenceEqual(baseline) || current.Any(f=>!SHA256.HashData(File.ReadAllBytes(Path.Combine(destination,f))).SequenceEqual(SHA256.HashData(File.ReadAllBytes(Path.Combine(snapshotRoot,f))))))
            throw new IOException(TextCatalog.T("Le mod a changé pendant l’export. Relancez l’opération."));
        // Keep backups in the editor workspace and use a non-mod extension, even if the editor is installed under mods.
        ZipFile.CreateFromDirectory(destination, backupZip);
        var changed = new List<string>();
        try
        {
            foreach (var file in Directory.GetFiles(mergedRoot, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(mergedRoot, file); var target = GameIslandCatalog.SafePath(destination, rel);
                if (File.Exists(target) && SHA256.HashData(File.ReadAllBytes(file)).SequenceEqual(SHA256.HashData(File.ReadAllBytes(target)))) continue;
                changed.Add(rel); Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.Copy(file, target, true);
            }
        }
        catch
        {
            foreach (var rel in changed.AsEnumerable().Reverse())
            {
                var target = GameIslandCatalog.SafePath(destination, rel); var old = GameIslandCatalog.SafePath(snapshotRoot, rel);
                if (File.Exists(old)) File.Copy(old, target, true); else if (File.Exists(target)) File.Delete(target);
            }
            throw;
        }
        return backupZip;
    }
    private static string BackupPath(string source, string stamp, string? directory)
    {
        directory ??= Path.Combine(AppContext.BaseDirectory, "workspace", "mod-backups");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, Path.GetFileName(Path.TrimEndingDirectorySeparator(source)) + "." + stamp + ".zip.backup");
    }

    private static void Copy(string source, string target)
    {
        if((File.GetAttributes(source)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException(TextCatalog.T("Lien de dossier non pris en charge : ")+source);
        foreach (var entry in new DirectoryInfo(source).EnumerateFileSystemInfos())
        {
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException(TextCatalog.T("Lien de dossier non pris en charge : ") + entry.FullName);
            var path = Path.Combine(target, entry.Name);
            if (entry is DirectoryInfo) { Directory.CreateDirectory(path); Copy(entry.FullName, path); }
            else { Directory.CreateDirectory(target); File.Copy(entry.FullName, path, true); }
        }
    }
}
