using System.IO.Compression;
using System.Xml.Linq;
using Anno1800IslandTool.Pipeline.Export;
using Xunit;
namespace Anno1800IslandTool.Tests;
public sealed class ExistingModExportTests:IDisposable
{
 readonly string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
 string Put(string path,string text){var f=Path.Combine(root,path);Directory.CreateDirectory(Path.GetDirectoryName(f)!);File.WriteAllText(f,text);return f;}
 static string Asset(int guid,string path)=>$"<ModOps><ModOp Type='add' Path='//Assets'><Asset><Values><Standard><GUID>{guid}</GUID></Standard><RandomIsland><FilePath>{path}</FilePath></RandomIsland></Values></Asset></ModOp></ModOps>";
 [Fact] public void MergeIsIdempotentAndPreservesForeignOperations()
 {
  var old=Asset(1,"data/a.a7m");var next=Asset(2,"data/b.a7m");var merged=ExistingModExport.MergeAssets(old,next);
  Assert.Equal(merged,ExistingModExport.MergeAssets(merged,next));Assert.Equal(2,XDocument.Parse(merged).Descendants("Asset").Count());
 }
 [Fact] public void RejectsGuidAndIdentityCollisions()
 {
  Assert.Throws<InvalidDataException>(()=>ExistingModExport.MergeAssets(Asset(1,"data/a.a7m"),Asset(1,"data/b.a7m")));
  Assert.Throws<InvalidDataException>(()=>ExistingModExport.MergeAssets(Asset(1,"data/a.a7m"),Asset(2,"data/a.a7m")));
 }
 [Fact] public void DirectoryCommitPreservesMetadataAndCreatesBackup()
 {
  Put("old/modinfo.json","original");Put("old/data/keep.txt","keep");
  var snapshot=ExistingModExport.Snapshot(Path.Combine(root,"old"),Path.Combine(root,"snapshot"));
  Put("compiled/modinfo.json","new");Put("compiled/data/new.txt","new");
  ExistingModExport.Merge(snapshot,Path.Combine(root,"compiled"),Path.Combine(root,"merged"));
  var backup=ExistingModExport.Commit(Path.Combine(root,"old"),Path.Combine(root,"merged"),snapshot,Path.Combine(root,"backups"));
  Assert.Equal(Path.Combine(root,"backups"),Path.GetDirectoryName(backup));
  Assert.EndsWith(".zip.backup",backup);
  using(var saved=ZipFile.OpenRead(backup)){Assert.NotNull(saved.GetEntry("data/keep.txt"));Assert.Null(saved.GetEntry("data/new.txt"));}
  Assert.Empty(Directory.GetFiles(root,"*.zip"));
  Assert.True(File.Exists(backup));Assert.Equal("original",File.ReadAllText(Path.Combine(root,"old/modinfo.json")));Assert.Equal("keep",File.ReadAllText(Path.Combine(root,"old/data/keep.txt")));Assert.Equal("new",File.ReadAllText(Path.Combine(root,"old/data/new.txt")));
 }
 [Fact] public void ChangedModIsNotOverwritten()
 {
  Put("old/modinfo.json","original");Put("old/data/keep.txt","keep");var snapshot=ExistingModExport.Snapshot(Path.Combine(root,"old"),Path.Combine(root,"snapshot"));
  Put("old/data/keep.txt","user edit");Put("merged/data/new.txt","new");
  Assert.Throws<IOException>(()=>ExistingModExport.Commit(Path.Combine(root,"old"),Path.Combine(root,"merged"),snapshot));Assert.Equal("user edit",File.ReadAllText(Path.Combine(root,"old/data/keep.txt")));
 }
 [Fact] public void ZipCommitPreservesWrapperAndFilesOutsideMod()
 {
  Put("input/custom-name/modinfo.json","{\"ModID\":\"different id\"}");Put("input/custom-name/data/keep.txt","keep");Put("input/readme.txt","outside");
  var zip=Path.Combine(root,"mod.zip");ZipFile.CreateFromDirectory(Path.Combine(root,"input"),zip);
  var snapshot=ExistingModExport.Snapshot(zip,Path.Combine(root,"snapshot"));Put("compiled/data/new.txt","new");
  ExistingModExport.Merge(snapshot,Path.Combine(root,"compiled"),Path.Combine(root,"merged"));var backup=ExistingModExport.Commit(zip,Path.Combine(root,"merged"),snapshot,Path.Combine(root,"backups"));
  Assert.EndsWith(".zip.backup",backup);
  using(var saved=ZipFile.OpenRead(backup)){Assert.NotNull(saved.GetEntry("readme.txt"));Assert.Null(saved.GetEntry("custom-name/data/new.txt"));}
  using var result=ZipFile.OpenRead(zip);Assert.NotNull(result.GetEntry("custom-name/data/new.txt"));Assert.NotNull(result.GetEntry("readme.txt"));Assert.True(File.Exists(backup));Assert.Null(result.GetEntry(".source-zip-sha256"));
 }
 [Fact] public void ConflictingResourceDoesNotTouchSource()
 {
  Put("old/modinfo.json","original");Put("old/data/config/engine/material_sets/a.materialset","old");Put("compiled/data/config/engine/material_sets/a.materialset","new");
  Assert.Throws<InvalidDataException>(()=>ExistingModExport.Merge(Path.Combine(root,"old"),Path.Combine(root,"compiled"),Path.Combine(root,"merged")));Assert.Equal("old",File.ReadAllText(Path.Combine(root,"old/data/config/engine/material_sets/a.materialset")));
 }
 [Fact] public void UnsafeZipPathIsRejected()
 {
  Directory.CreateDirectory(root);var zip=Path.Combine(root,"unsafe.zip");
  using(var archive=ZipFile.Open(zip,ZipArchiveMode.Create)){using var writer=new StreamWriter(archive.CreateEntry("../outside.txt").Open());writer.Write("bad");}
  Assert.Throws<InvalidDataException>(()=>ExistingModExport.Snapshot(zip,Path.Combine(root,"snapshot")));Assert.False(File.Exists(Path.Combine(root,"outside.txt")));
 }
 [Fact] public void SuggestsAfterHighestDefinitionAcrossXmlFilesIgnoringReferences()
 {
  Put("mod/modinfo.json","{}");Put("mod/data/config/assets.xml",Asset(1200,"a"));
  Put("mod/data/config/included.xml",Asset(1208,"b"));Put("mod/data/config/ref.xml","<ModOps><ModOp GUID='9999999'><Item><GUID>9999999</GUID></Item></ModOp></ModOps>");
  Assert.Equal(1209,ExistingModExport.SuggestNextGuid(Path.Combine(root,"mod")));
  var zip=Path.Combine(root,"mod.zip");ZipFile.CreateFromDirectory(Path.Combine(root,"mod"),zip);
  Assert.Equal(1209,ExistingModExport.SuggestNextGuid(zip));
 }
 [Fact] public void NativeMaterialPseudoXmlIsIgnoredInFolderAndZip()
 {
  Put("mod/modinfo.json","{}");Put("mod/data/config/assets.xml",Asset(150000054,"a"));
  Put("mod/data/graphics/grass.xml","<Material><DiffuseFileName>grass.psd</></>");
  Put("mod/data/config/engine/material_sets/a.xml","<MaterialSet><Material><ID>9</></></>");
  Assert.Equal(150000055,ExistingModExport.SuggestNextGuid(Path.Combine(root,"mod")));
  var zip=Path.Combine(root,"mod.zip");ZipFile.CreateFromDirectory(Path.Combine(root,"mod"),zip);
  Assert.Equal(150000055,ExistingModExport.SuggestNextGuid(zip));
  Assert.Equal("<Material><DiffuseFileName>grass.psd</></>",File.ReadAllText(Path.Combine(root,"mod/data/graphics/grass.xml")));
 }
 [Fact] public void EmptyModDoesNotInventReservedRange()
 {
  Put("mod/modinfo.json","{}");Put("mod/data/assets.xml","<ModOps/>");
  Assert.Null(ExistingModExport.SuggestNextGuid(Path.Combine(root,"mod")));
 }
 [Fact] public void InvalidXmlAndGuidOverflowAreReported()
 {
  Put("mod/modinfo.json","{}");Put("mod/data/assets.xml","<broken>");
  Assert.Throws<InvalidDataException>(()=>ExistingModExport.SuggestNextGuid(Path.Combine(root,"mod")));
  Put("mod/data/assets.xml",Asset(int.MaxValue,"a"));
  Assert.Throws<InvalidDataException>(()=>ExistingModExport.SuggestNextGuid(Path.Combine(root,"mod")));
 }
 public void Dispose(){if(Directory.Exists(root))Directory.Delete(root,true);}
}
