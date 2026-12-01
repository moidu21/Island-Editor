using System.Xml.Linq;
using Anno1800IslandTool.Core.Localization;
using Anno1800IslandTool.Pipeline.Services;
using Anno1800IslandTool.Pipeline.Export;
using Xunit;
namespace Anno1800IslandTool.Tests;
[Collection("Localization")]
public class LocalizationRelease203Tests
{
    [Theory][InlineData("fr")][InlineData("en")][InlineData("de")]
    public void MapExpansionAndModMetadataDoNotDependOnDisplayLanguage(string language)
    {
        try
        {
            TextCatalog.Language = language;
            var source = XDocument.Parse("<Content><MapTemplate><Size>1024 1024</Size><PlayableArea>0 0 1024 1024</PlayableArea><ElementCount>1</ElementCount><TemplateElement><ElementType>0</ElementType><Element><Position>0 0</Position><MapFilePath>protected.a7m</MapFilePath></Element></TemplateElement></MapTemplate></Content>");
            var result = RandomMapLayout.AdaptWithExpansion(source,768,_=>1024);
            Assert.NotEqual("1024 1024",result.Document.Descendants("Size").First().Value);
            Assert.Single(result.Document.Descendants("IslandLabel").Where(x=>x.Value=="islandtool_extended"));
            Assert.Equal("protected.a7m",result.Document.Descendants("MapFilePath").Single().Value);
            Assert.Contains("Islands made by moidu21",CompiledModInfo.Create("moidu21"));
            Assert.Equal("[Islands] moidu21",CompiledModInfo.ModId("moidu21"));
            var message = TextCatalog.F($"Préparation des cartes régionales : {3}/{8}");
            Assert.Contains("3/8",message);
            if(language!="fr") Assert.DoesNotContain("Préparation",message);
        }
        finally { TextCatalog.Language = "fr"; }
    }
    [Theory][InlineData("en")][InlineData("de")]
    public void RecentExportAndProfileLabelsHaveTranslations(string language)
    {
        foreach(var source in new[]{"Voir la zone","Continuer vers l’export","Actualiser la liste","Copie de récupération automatique","Région détectée automatiquement","Inclinaison cascade (Alt + molette)","Le nom d’utilisateur est nécessaire pour générer modinfo.json."})
            Assert.NotEqual(source,TextCatalog.Translate(source,language));
    }
    [Theory][InlineData("en")][InlineData("de")]
    public void Release206ExportAndWorkspaceMessagesAreTranslated(string language)
    {
        foreach(var source in new[]{"Ancien Monde","Nouveau Monde","Utilisateur…","Puits d’argile","Apparition : cliquez le premier coin de la zone","⛶ Afficher les outils","GUID dupliqué : ","Asset sans GUID.","Ajouter à un dossier de mod","Ajouter à un mod ZIP","Lecture des GUID du mod…","L’emplacement réservé n’est pas aligné.","GUID suivant proposé. Vérifiez qu’il appartient à votre plage réservée."})
            Assert.NotEqual(source,TextCatalog.Translate(source,language));
    }
}
