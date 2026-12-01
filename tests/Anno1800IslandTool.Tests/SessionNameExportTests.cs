using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
using Anno1800IslandTool.Pipeline.Export;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class SessionNameExportTests
{
 [Theory]
 [InlineData("Moderate")][InlineData("Colony01")][InlineData("Arctic")][InlineData("Africa")]
 public void NamesSurviveExportMergeRenameAndRuntimeCleanup(string biome)
 {
  string root=Path.Combine(Path.GetTempPath(),"session-name-"+Guid.NewGuid().ToString("N"));
  try{
   string old=Path.Combine(root,"old"),incoming=Path.Combine(root,"incoming"),merged=Path.Combine(root,"merged");Directory.CreateDirectory(old);Directory.CreateDirectory(incoming);
   File.WriteAllText(Path.Combine(old,"modinfo.json"),"{}");File.WriteAllText(Path.Combine(incoming,"modinfo.json"),"{}");
   var a=new CustomSessionSettings{Guid=1500000000,Name="Îles & <Océan> 日本",Biome=biome};
   var b=new CustomSessionSettings{Guid=1500000100,Name="Autre région",Biome=biome};
   CustomSessionExport.WriteNameTexts(old,a);CustomSessionExport.WriteNameTexts(old,b);
   string english=Path.Combine(old,"data/config/gui/texts_english.xml");var text=XElement.Load(english);text.Add(new XElement("ModOp",new XAttribute("Type","replace"),new XAttribute("Path","/Unrelated"),new XElement("Keep",42)));File.WriteAllText(english,text.ToString());
   a.Name="Nouveau nom & îles";CustomSessionExport.WriteNameTexts(incoming,a);ExistingModExport.Merge(old,incoming,merged);GameModPayload.CleanGenerated(merged);
   foreach(string lang in CustomSessionExport.TextLanguages){string path=Path.Combine(merged,$"data/config/gui/texts_{lang}.xml");Assert.True(GameModPayload.IsRuntimePath(Path.GetRelativePath(merged,path)));var xml=XElement.Load(path);var names=xml.Elements("ModOp").Elements("Text").ToDictionary(n=>(int)n.Element("GUID")!,n=>n.Element("Text")!.Value);Assert.Equal(a.Name,names[a.Guid]);Assert.Equal(b.Name,names[b.Guid]);CustomSessionExport.WriteNameTexts(merged,a);Assert.Equal(xml.Elements("ModOp").Count(),XElement.Load(path).Elements("ModOp").Count());}
   Assert.Equal("42",XElement.Load(Path.Combine(merged,"data/config/gui/texts_english.xml")).Descendants("Keep").Single().Value);
  }finally{if(Directory.Exists(root))Directory.Delete(root,true);}
 }
 [Fact]
 public void AssetsWriterAndMergeNeverEmitXmlDeclaration()
 {
  string path=Path.GetTempFileName();try{
   var doc=new XDocument(new XDeclaration("1.0","utf-8",null),new XElement("ModOps"));CustomSessionExport.WriteAssets(path,doc);
   Assert.StartsWith("<ModOps",File.ReadAllText(path));Assert.DoesNotContain("<?xml",File.ReadAllText(path));
   Assert.StartsWith("<ModOps",ExistingModExport.MergeAssets(doc.ToString(),doc.ToString()));
  }finally{File.Delete(path);}
 }
 [Fact]
 public void NamesAreXmlEscapedWithoutChangingUserText()
 {
  var s=new CustomSessionSettings{Guid=1500000000,Name="Îles & <Océan> 日本"};var xml=XElement.Parse(CustomSessionExport.NameTexts(s).ToString());Assert.Equal(s.Name,xml.Elements("ModOp").Elements("Text").Single().Element("Text")!.Value);
 }
}
