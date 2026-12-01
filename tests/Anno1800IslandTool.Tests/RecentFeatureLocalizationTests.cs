using Anno1800IslandTool.Core.Localization;
using Xunit;
namespace Anno1800IslandTool.Tests;
[Collection("Localization")]
public class RecentFeatureLocalizationTests
{
 [Theory]
 [InlineData("en")]
 [InlineData("de")]
 public void NewFeatureMessagesTranslateWithoutChangingValues(string language)
 {
  try {
   TextCatalog.Language=language;
   foreach(var label in new[]{"Créer une région — carte du monde","Générer automatiquement le sol à l’import","Graine du sol (même valeur = même variante)","Les gisements de gaz nécessitent une île du biome Arctique.","Chargement de la carte du monde…"}) Assert.NotEqual(label,TextCatalog.T(label));
   var message=TextCatalog.F($"\nRelief 16 bits {1025} × {1025} : source détaillée utilisée, altitude q × 460,8 / 65535 − {25} m. Géométrie reconstruite et filtrée par LOD ; retouches conservées par rapport à la surface de référence.");
   Assert.Contains("1025",message);Assert.Contains("25 m",message);Assert.DoesNotContain("source détaillée",message);
   Assert.Equal("data/graphics/islandtool/user/île.glb",TextCatalog.T("data/graphics/islandtool/user/île.glb"));
  } finally {TextCatalog.Language="fr";}
 }
 [Fact]
 public void EnglishImportErrorsAlsoHaveFrenchTranslations()
 {
  Assert.Equal("Normales manquantes",TextCatalog.Translate("Normals missing","fr"));
  Assert.Equal("Normalen fehlen",TextCatalog.Translate("Normals missing","de"));
 }
}
