using System.IO.Compression;
using Anno1800IslandTool.Pipeline.Import;
using Anno1800IslandTool.Formats.Discovery;
using Anno1800IslandTool.Core.Enums;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class MaterialSetPathCollisionTests
{
 [Theory][InlineData(false)][InlineData(true)]
 public void ExactResourceWinsOverIslandWithSameBasename(bool materialFirst)
 {
  var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".zip");
  try {
   using(var z=ZipFile.Open(path,ZipArchiveMode.Create)) {
    void Add(string n,string t){using var w=new StreamWriter(z.CreateEntry(n).Open());w.Write(t);}
    void Mat()=>Add("data/config/engine/material_sets/island_1.xml","<MaterialSet><Material><ID>11</><Type>0</><FileName>grass.xml</></></>");
    if(materialFirst)Mat();
    Add("island_1.xml","<Root><MapSize>64</MapSize></Root>");
    Add("island_1/rd3d.xml","<Root><MaterialSetFileName>data/config/engine/material_sets/island_1.xml</MaterialSetFileName></Root>");
    if(!materialFirst)Mat();
   }
   var p=new IslandImporter().Import(path,new ImportOptions{ReadPagePayloads=false});
   Assert.Equal("island_1.xml",p.RootFilePath);
   Assert.Equal("data/config/engine/material_sets/island_1.xml",p.MaterialSetFilePath);
   Assert.Equal(11,Assert.Single(p.MaterialSet!.Materials).Id);
  }finally{File.Delete(path);}
 }
 [Fact]public void CustomSetIsNotAnIslandRoot()=>Assert.Equal(FileKind.MaterialSetXml,new IslandFileDiscovery().DetectKind("data/config/engine/material_sets/island_1.xml"));
}
