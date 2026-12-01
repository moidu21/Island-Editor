using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
using Anno1800IslandTool.Pipeline.Editing;
using Anno1800IslandTool.Pipeline.Export;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class IslandAuthorTests
{
    [Theory]
    [InlineData("<Map><SourceMap>data/old/Old.a7me</SourceMap></Map>")]
    [InlineData("<Map><SourceMap /></Map>")]
    [InlineData("<Map></Map>")]
    public void RootAndIntegrationUseSameAuthorPath(string root)
    {
        var p = new IslandProject(); p.Metadata.IslandInternalName = "MonIle"; p.RawContent.RootText = root;
        IslandAuthor.Apply(p, "Quent");
        new ProjectTextRegenerator().RegenerateRootText(p);
        Assert.Equal("data/sessions/islands/Quent/monile/monile.a7m", XDocument.Parse(p.RawContent.RootText).Descendants("SourceMap").Single().Value);
        var template = XDocument.Parse(IslandIntegrationTemplates.Create(p)["formaptemplate.xml"]);
        Assert.Equal("data/sessions/islands/Quent/monile/monile.a7m", template.Descendants("MapFilePath").Single().Value);
    }
    [Fact] public void RefreshDoesNotMarkProjectAgainButRenameAndNewUserDo()
    {
        var p = new IslandProject(); p.Metadata.IslandInternalName="MonIle"; 
        p.RawContent.RootText="<Map></Map>";
        IslandAuthor.Apply(p,"Alice"); var revision=p.ModificationRevision;
        IslandAuthor.Apply(p,"Alice"); Assert.Equal(revision,p.ModificationRevision);
        IslandAuthor.Apply(p,"Bob"); Assert.Contains("/Bob/",p.RawContent.RootText);
        p.Metadata.IslandInternalName="AutreIle";
        new ProjectTextRegenerator().RegenerateRootText(p);
        Assert.Contains("/Bob/autreile/autreile.a7m",p.RawContent.RootText);
    }
    [Theory]
    [InlineData("../bad")][InlineData("a/b")][InlineData("a\\b")][InlineData("")][InlineData("CON")]
    public void InvalidUserCannotBecomePath(string name) => Assert.Throws<ArgumentException>(()=>IslandAuthor.Validate(name));
}
