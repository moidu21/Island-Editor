using System.Text.Json;
using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Export;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class GameModPayloadTests
{
 [Fact] public void RuntimeModInfoRemovesEditorMetadataFromArchiveAndFolderOnly()
 {
  var root=Path.Combine(Path.GetTempPath(),"runtime-info-"+Guid.NewGuid());Directory.CreateDirectory(root);
  try
  {
   var json="{\"ModID\":\"custom\",\"Version\":\"2.0\",\"CustomAuthorField\":{\"keep\":true},\"IslandEditor\":{\"Sessions\":{},\"AdaptedRegions\":{\"Africa\":true}}}";
   File.WriteAllText(Path.Combine(root,"modinfo.json"),json);
   var zip=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".zip");
   try{
    CompiledModInfo.WriteArchive(root,zip,"Test",default);
    using var archive=System.IO.Compression.ZipFile.OpenRead(zip);using var reader=new StreamReader(archive.GetEntry("[Islands] Test/modinfo.json")!.Open());
    using var doc=JsonDocument.Parse(reader.ReadToEnd());Assert.False(doc.RootElement.TryGetProperty("IslandEditor",out _));Assert.True(doc.RootElement.GetProperty("CustomAuthorField").GetProperty("keep").GetBoolean());Assert.Equal("custom",doc.RootElement.GetProperty("ModID").GetString());
   }finally{File.Delete(zip);}
   Assert.Equal(json,File.ReadAllText(Path.Combine(root,"modinfo.json")));
   GameModPayload.CleanRuntimeModInfo(root);using var clean=JsonDocument.Parse(File.ReadAllText(Path.Combine(root,"modinfo.json")));Assert.False(clean.RootElement.TryGetProperty("IslandEditor",out _));Assert.Equal("2.0",clean.RootElement.GetProperty("Version").GetString());
  }finally{Directory.Delete(root,true);}
 }

 [Theory]
 [InlineData(true, 768)] [InlineData(false, 768)] [InlineData(true, 384)]
 public async Task LegacyProjectsNeverGenerateVanillaMaps(bool oldOption,int size)
 {
  var settings=JsonSerializer.Deserialize<RandomIslandSettings>(
   $$"""{"Enabled":true,"AdaptVanillaFor768":{{(oldOption ? "true" : "false")}}}""")!;
  var missing=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
  await new RandomMapExport(null!,null!).ApplyAsync(settings,size,missing,missing,missing,null,default,terrainSize:size);
  Assert.False(Directory.Exists(missing));
  Assert.DoesNotContain("AdaptVanillaFor768",JsonSerializer.Serialize(settings));
 }
 [Theory][InlineData("modinfo.json",true)][InlineData("data/config/export/main/asset/assets.xml",true)][InlineData("data/sessions/islands/test.a7m",true)][InlineData("data/terrain/test.tmc",true)][InlineData("data/terrain/test.glb",false)][InlineData("data/terrain/test.a7me",false)][InlineData("data/sessions/islands/_anno1800islandtool/state.json",false)][InlineData("formaptemplate.xml",false)][InlineData("island/model.glb",false)]
 public void RuntimeFilter(string path,bool expected)=>Assert.Equal(expected,GameModPayload.IsRuntimePath(path));
 [Fact]public void SessionModNamesAreSafeAndDistinct(){using var doc=JsonDocument.Parse(CompiledModInfo.Create("Author",true));Assert.Equal("[Islands-Session] Author",doc.RootElement.GetProperty("ModID").GetString());Assert.Equal("Islands/Session",doc.RootElement.GetProperty("Category").GetProperty("French").GetString());Assert.DoesNotContain('/',CompiledModInfo.ModId("Author",true));}
 [Fact]public void RememberingSessionsAndAdaptationSurvivesMergeWithoutChangingModIdentity(){var root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());try{var old=root+"/old";var incoming=root+"/new";var result=root+"/result";foreach(var d in new[]{old,incoming,result}){Directory.CreateDirectory(d);File.WriteAllText(d+"/modinfo.json",CompiledModInfo.Create(d==old?"Original":"Other"));}
 GameModPayload.Remember(old,new(){Guid=100,Biome="Africa"},"Africa");GameModPayload.Remember(incoming,new(){Guid=200,Biome="Arctic",EnableShipPoint=true,ShipSpawn=new(64,64),ExitDirections=new(){{180025,"SouthEast"}}},"Arctic");GameModPayload.MergeMetadata(old,incoming,result);
 Assert.Equal(2,GameModPayload.Sessions(File.ReadAllText(result+"/modinfo.json")).Length);Assert.True(GameModPayload.WasAdapted(result,"Africa"));Assert.True(GameModPayload.WasAdapted(result,"Arctic"));Assert.False(GameModPayload.WasAdapted(result,"Moderate"));using var doc=JsonDocument.Parse(File.ReadAllText(result+"/modinfo.json"));Assert.Equal("[Islands] Original",doc.RootElement.GetProperty("ModID").GetString());
 }finally{Directory.Delete(root,true);}}
 [Fact]public void AutomaticAndManualShipPointSerializeAsNativeType2(){var settings=new CustomSessionSettings{RegionSize=2048,EnableShipPoint=true};var empty=new Dictionary<string,int>();var slots=CustomRegionLayout.Plan(settings,empty,empty);var auto=RegionNavigation.Spawn(settings,slots);Assert.True(RegionNavigation.Safe(auto,slots,2048));settings.ShipSpawn=new(32,32);var doc=CustomRegionLayout.Build(XDocument.Parse("<Root><MapTemplate><Size>2048 2048</Size><PlayableArea>0 0 2048 2048</PlayableArea></MapTemplate></Root>"),settings,empty,empty);Assert.Equal("32 32",doc.Descendants("TemplateElement").Single(e=>e.Element("ElementType")?.Value=="2").Element("Element")!.Element("Position")!.Value);settings.ShipSpawn=new(slots[0].X,slots[0].Y);Assert.Throws<InvalidDataException>(()=>RegionNavigation.Spawn(settings,slots));}
 [Fact]public void ExitOverrideDoesNotMutateCopiedSettings(){var settings=new CustomSessionSettings();Assert.Equal("NorthWest",RegionNavigation.Exit(settings,180025,"NorthWest"));var copy=settings.Copy();copy.ExitDirections[180025]="SouthEast";Assert.Equal("SouthEast",RegionNavigation.Exit(copy,180025,"NorthWest"));Assert.Empty(settings.ExitDirections);copy.ExitDirections[180025]="Invalid";Assert.Throws<InvalidDataException>(()=>RegionNavigation.Exit(copy,180025,"NorthWest"));}
 [Fact]public void LegacyCleanupKeepsLatestSessionAndRuntimeFiles(){var root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());try{Directory.CreateDirectory(root+"/data/_anno1800islandtool/sessions");File.WriteAllText(root+"/modinfo.json",CompiledModInfo.Create("Test",true));GameModPayload.Remember(root,new(){Guid=100,ShipSpawn=new(64,64)});File.WriteAllText(root+"/data/_anno1800islandtool/sessions/old.json",JsonSerializer.Serialize(new CustomSessionSettings{Guid=100,ShipSpawn=new(32,32)}));File.WriteAllText(root+"/data/island.a7m","runtime");File.WriteAllText(root+"/data/island.glb","editor");File.WriteAllText(root+"/integration.txt","helper");File.WriteAllText(root+"/README.txt","existing author documentation");GameModPayload.CleanLegacyEditorFiles(root);Assert.Equal(new RegionShipPoint(64,64),Assert.Single(GameModPayload.Sessions(File.ReadAllText(root+"/modinfo.json"))).ShipSpawn);Assert.True(File.Exists(root+"/data/island.a7m"));Assert.True(File.Exists(root+"/README.txt"));Assert.False(File.Exists(root+"/data/island.glb"));Assert.False(File.Exists(root+"/integration.txt"));Assert.False(Directory.Exists(root+"/data/_anno1800islandtool"));}finally{Directory.Delete(root,true);}}
 [Theory][InlineData("Moderate")][InlineData("Colony01")][InlineData("Africa")][InlineData("Arctic")]
 public void StandaloneExportPreserves768SlotEligibilityWithoutPatchingVanillaSizes(string region){var p=new IslandProject{RandomIsland=new(){Enabled=true,Guid=1500000000,Region=region}};p.Root.MapSize=768;p.Root.ActiveMapRect=new(0,0,768,768);var doc=XElement.Parse(RandomIslandIntegration.Create(p,"data/island.a7m","test"));Assert.Equal("islandtool_extended",doc.Descendants("AllowedIslandTemplateLabel").Single().Value);Assert.DoesNotContain(doc.Elements(),e=>e.Attribute("GUID")?.Value=="2002538");}
}

