using Anno1800IslandTool.Core.Localization;
using System.Security;
using System.Text.RegularExpressions;
using Anno1800IslandTool.Core.Models;
namespace Anno1800IslandTool.Pipeline.Services;
public static class IslandAuthor
{
    public static string Validate(string name) { WorldMachineCleanImport.ValidateName(name.Trim()); return name.Trim(); }
    public static string MapPath(IslandProject project, RandomIslandSettings? settings = null)
    {
        settings ??= project.RandomIsland;
        if (settings.SourceIslandPath is string imported) return imported;
        string name = WorldMachineCleanImport.ValidateName(project.Metadata.IslandInternalName);
        string path = $"data/sessions/islands/{Validate(project.AuthorName)}/{name}/{name}.a7m";
        return settings.Enabled && settings.Guid > 0 && IslandTemplatePools.UsesSharedPool(project.Root.MapSize, settings)
            ? IslandTemplatePools.MapPath(path, settings.Guid) : path;
    }
    public static void Apply(IslandProject project, string author)
    {
        author = Validate(author);
        var oldAuthor = project.AuthorName;
        project.AuthorName = author;
        var before = project.RawContent.RootText;
        UpdateRoot(project);
        if (oldAuthor != author || before != project.RawContent.RootText)
        {
            project.IsModified = true;
            project.ModifiedSections.Add("Root");
        }
    }
    public static void UpdateRoot(IslandProject project)
    {
        if (string.IsNullOrWhiteSpace(project.AuthorName) || string.IsNullOrWhiteSpace(project.RawContent.RootText)) return;
        var path = SecurityElement.Escape(MapPath(project));
        var text = project.RawContent.RootText;
        if (Regex.IsMatch(text, @"<SourceMap(?:\s[^>]*)?\s*/>"))
            text = Regex.Replace(text, @"<SourceMap(?:\s[^>]*)?\s*/>", _ => "<SourceMap>" + path + "</SourceMap>");
        else if (Regex.IsMatch(text, @"<SourceMap(?:\s[^>]*)?>.*?</SourceMap>", RegexOptions.Singleline))
            text = Regex.Replace(text, @"<SourceMap(?:\s[^>]*)?>.*?</SourceMap>", _ => "<SourceMap>" + path + "</SourceMap>", RegexOptions.Singleline);
        else
        {
            var end = text.LastIndexOf("</", StringComparison.Ordinal);
            if (end < 0) throw new InvalidDataException(TextCatalog.T("Invalid island root."));
            text = text.Insert(end, "<SourceMap>" + path + "</SourceMap>\n");
        }
        project.RawContent.RootText = text;
    }
}
