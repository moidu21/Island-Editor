using System.Text;
using System.Xml.Linq;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public sealed class CompiledIslandLayoutTests : IDisposable
{
 readonly string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
 const string old="data/config/engine/material_sets/old.xml";
 string Info=>Path.Combine(root,"info.xml");
 string Rd=>Path.Combine(root,"rd3d.xml");
 public CompiledIslandLayoutTests(){Directory.CreateDirectory(root);File.WriteAllText(Info,"<Root><SourceMap>data/sessions/islands/Alice/NewIsland/NewIsland.a7m</SourceMap></Root>");File.WriteAllText(Rd,$"<Root><MaterialSetFileName>{old}</MaterialSetFileName></Root>");}
 string Put(string name,string text){var p=Path.Combine(root,name);Directory.CreateDirectory(Path.GetDirectoryName(p)!);File.WriteAllText(p,text,new UTF8Encoding(false));return p;}
 [Fact] public void RenamesSelectedPairAndPreservesOtherFiles(){
 var material="<Config><Materials><FileName>data/textures/keep.xml</FileName></Materials></Config>";
 Put(old,material);var layout=CompiledIslandLayout.Prepare(root,Info,Rd);
 Assert.Equal("data/sessions/islands/Alice/newisland",layout.IslandDirectory);Assert.Equal("newisland",layout.IslandName);
 Assert.Equal("data/sessions/islands/Alice/newisland/newisland.a7m",XDocument.Load(Info).Descendants("SourceMap").Single().Value);
 Assert.Equal(layout.MaterialReference,XDocument.Load(Rd).Descendants("MaterialSetFileName").Single().Value);
 var output=Path.Combine(root,"out");Put("out/"+old,"old");Put("out/"+old+".lnk","old");Put("out/"+old.Replace(".xml",".materialset"),"old");Put("out/addtoasset.xml","helper");Put("out/data/textures/keep.dds","texture");Put("out/data/config/engine/material_sets/other.materialset","other");
 layout.WriteMaterialPair(output);layout.WriteMaterialPair(output);
 var target=File.ReadAllText(Path.Combine(output,layout.MaterialReference+".lnk"));
 Assert.Equal("data/config/engine/material_sets/newisland.materialset",target);Assert.Equal(material,File.ReadAllText(Path.Combine(output,target)));
 Assert.False(File.Exists(Path.Combine(output,old)));Assert.False(File.Exists(Path.Combine(output,old+".lnk")));Assert.False(File.Exists(Path.Combine(output,old.Replace(".xml",".materialset"))));
 Assert.Equal("helper",File.ReadAllText(Path.Combine(output,"addtoasset.xml")));Assert.Equal("texture",File.ReadAllText(Path.Combine(output,"data/textures/keep.dds")));Assert.Equal("other",File.ReadAllText(Path.Combine(output,"data/config/engine/material_sets/other.materialset")));
 }
 [Theory][InlineData(false)][InlineData(true)] public void ReadsLooseOrLinkedSet(bool linked){
 if(linked){Put(old+".lnk","data/config/engine/material_sets/selected.materialset");Put("data/config/engine/material_sets/selected.materialset","<Config />");}else Put("old.xml","<Config />");
 Assert.Equal("<Config />",Encoding.UTF8.GetString(CompiledIslandLayout.Prepare(root,Info,Rd).MaterialBytes));}
 [Theory][InlineData("data/sessions/islands/../bad.a7m")][InlineData("C:/bad.a7m")][InlineData("data/elsewhere/bad.a7m")][InlineData("data/sessions/islands/A/bad.xml")]
 public void RejectsInvalidSourceMap(string value){File.WriteAllText(Info,$"<Root><SourceMap>{value}</SourceMap></Root>");Assert.Throws<InvalidDataException>(()=>CompiledIslandLayout.Prepare(root,Info,Rd));}
 [Fact] public void BrokenLinkLeavesStagedRdUnchanged(){Put(old+".lnk","data/missing.materialset");var before=File.ReadAllBytes(Rd);Assert.Throws<InvalidDataException>(()=>CompiledIslandLayout.Prepare(root,Info,Rd));Assert.Equal(before,File.ReadAllBytes(Rd));}
 [Fact] public void UppercaseMaterialPairIsRecreatedWithLowercasePhysicalNames()
 {
  const string reference="data/config/engine/material_sets/NewIsland.xml";
  File.WriteAllText(Rd,$"<Root><MaterialSetFileName>{reference}</MaterialSetFileName></Root>");Put(reference,"<Config />");
  var layout=CompiledIslandLayout.Prepare(root,Info,Rd);Put("out/"+reference+".lnk","old");Put("out/"+reference.Replace(".xml",".materialset"),"old");
  layout.WriteMaterialPair(Path.Combine(root,"out"));
  Assert.Equal(new[]{"newisland.materialset","newisland.xml.lnk"},Directory.GetFiles(Path.Combine(root,"out/data/config/engine/material_sets")).Select(Path.GetFileName).Order().ToArray());
 }
 [Fact] public void NativeRiverVariantKeepsItsNameAndImplicitPalette()
 {
  var info=Put("colony01_l_06_river_01.xml","<Root><SourceMap>data/dlc12/sessions/islands/pool/colony01/colony01_l_06/colony01_l_06.a7me</SourceMap></Root>");
  File.WriteAllText(Rd,"<Content><Terrain><Version>2</Version></Terrain></Content>");
  var layout=CompiledIslandLayout.Prepare(root,info,Rd);
  Assert.Equal("colony01_l_06_river_01",layout.IslandName);
  Assert.Equal("data/sessions/islands/pool/modded/colony01_l_06_river_01",layout.IslandDirectory);
  Assert.EndsWith("/terra_01.xml",layout.OriginalMaterialReference);
  Assert.Equal(layout.MaterialReference,XDocument.Load(Rd).Root!.Element("Terrain")!.Element("MaterialSetFileName")!.Value);
 }
 [Fact] public void RejectsAmbiguousLooseSet(){Put("a/old.xml","<Config />");Put("b/old.xml","<Config />");Assert.Throws<InvalidDataException>(()=>CompiledIslandLayout.Prepare(root,Info,Rd));}
 public void Dispose()=>Directory.Delete(root,true);
}
