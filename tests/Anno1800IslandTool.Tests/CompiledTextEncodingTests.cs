using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Anno1800IslandTool.Pipeline.Services;
using Anno1800IslandTool.Core.Localization;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class CompiledTextEncodingTests
{
 [Fact] public void CompilerReadsUtf8SourceLiterals(){Assert.Equal("Cr\u00e9ation de la carte de la r\u00e9gion personnalis\u00e9e : ","Création de la carte de la région personnalisée : ");}
 [Fact] public void RegionProgressTextIsCorrectInCompiledAssembly(){
  using var stream=File.OpenRead(typeof(RandomMapExport).Assembly.Location);
  using var pe=new PEReader(stream);var md=pe.GetMetadataReader();var values=new List<string>();
  for(var h=MetadataTokens.UserStringHandle(1);!h.IsNil;h=md.GetNextHandle(h))values.Add(md.GetUserString(h));
  Assert.Contains("Cr\u00e9ation de la carte de la r\u00e9gion personnalis\u00e9e : ",values);
  Assert.DoesNotContain(values,s=>s.Contains("\u00c3\u00a9")||s.Contains("\u00c3\u00a8")||s.Contains("\u00e2\u20ac\u2122"));
 }
 [Fact] public void AccentedProgressKeyFindsBothTranslations(){
  const string key="Création de la carte de la région personnalisée : ";
  Assert.Equal("Creating the custom region map: ",TextCatalog.Translate(key,"en"));
  Assert.Equal("Karte der benutzerdefinierten Region wird erstellt: ",TextCatalog.Translate(key,"de"));
 }
}
