using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
using Anno1800IslandTool.Pipeline.Export;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class ModZipContextTests
{
 [Theory][InlineData("",false)][InlineData("Mod/",false)][InlineData("Mod/",true)]
 public void ReadsIslandIdentityAndPreservesSessionLabels(string prefix,bool session){
  string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".zip");
  try{
   using(var zip=ZipFile.Open(path,ZipArchiveMode.Create)){
    void Add(string name,string text){using var writer=new StreamWriter(zip.CreateEntry(prefix+name).Open());writer.Write(text);}
    Add("modinfo.json","{}");Add("data/config/engine/material_sets/test.xml.lnk","data/config/engine/material_sets/test.materialset");Add("data/config/engine/material_sets/test.materialset","<MaterialSet/>");Add("data/islands/test.a7m","");Add("data/islands/test.a7minfo","");
    Add(RandomIslandIntegration.AssetsPath,"<ModOps><ModOp><Asset><Values><Standard><GUID>2122386000</GUID></Standard><RandomIsland><FilePath>data/islands/test.a7m</FilePath><IslandRegion>Colony01</IslandRegion><AllowedIslandTemplateLabel>islandtool_session_123_large</AllowedIslandTemplateLabel></RandomIsland></Values></Asset>"+(session?"<Asset><Values><Standard><GUID>123</GUID><Name>Session</Name></Standard><Session/><Text><LocaText><French><Text>Ma région</Text></French></LocaText></Text></Values></Asset>":"")+"</ModOp></ModOps>");
   }
   Assert.True(IslandZipArchive.IsMod(path));
   var context=IslandZipArchive.ReadModContext(path,prefix+"data/islands/test.a7minfo")!;
   Assert.Equal(2122386000,context.Guid);Assert.Equal("data/islands/test.a7m",context.SourceIslandPath);
   Assert.Equal(Path.GetFullPath(path),context.SourceModArchive);Assert.Null(context.CustomSession);
   Assert.Equal(session?1:0,context.SourceModRegions.Count);
   Assert.Equal("islandtool_session_123_large",XElement.Parse(context.SourceIslandAsset!).Descendants("AllowedIslandTemplateLabel").Single().Value);
   string interpreted=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".zip");
   try{using(var temp=ZipFile.Open(interpreted,ZipArchiveMode.Create)){using var writer=new StreamWriter(temp.CreateEntry("test/rd3d.xml").Open());writer.Write("<Root><MaterialSetFileName>data/config/engine/material_sets/test.xml</MaterialSetFileName></Root>");}IslandZipArchive.AttachModContext(interpreted,context);using var z=ZipFile.OpenRead(interpreted);using var input=z.GetEntry(RandomIslandIntegration.SettingsPath)!.Open();var restored=JsonSerializer.Deserialize<RandomIslandSettings>(input)!;Assert.Equal(context.SourceModArchive,restored.SourceModArchive);Assert.Equal(context.SourceIslandAsset,restored.SourceIslandAsset);using var mat=new StreamReader(z.GetEntry("data/config/engine/material_sets/test.xml")!.Open());Assert.Equal("<MaterialSet/>",mat.ReadToEnd());}finally{File.Delete(interpreted);}
  }finally{File.Delete(path);}
 }
 [Fact]public void StandaloneIslandIsNotMod(){string p=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".zip");try{using(var z=ZipFile.Open(p,ZipArchiveMode.Create)){z.CreateEntry("island.a7m");z.CreateEntry("island.a7minfo");}Assert.False(IslandZipArchive.IsMod(p));Assert.Null(IslandZipArchive.ReadModContext(p,"island.a7minfo"));}finally{File.Delete(p);}}
 [Fact]public void MultipleModsAreNotSilentlyMerged(){string p=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".zip");try{using(var z=ZipFile.Open(p,ZipArchiveMode.Create)){z.CreateEntry("one/modinfo.json");z.CreateEntry("two/modinfo.json");}Assert.Throws<InvalidDataException>(()=>IslandZipArchive.ReadModContext(p,"one/data/island.a7minfo"));}finally{File.Delete(p);}}
}
