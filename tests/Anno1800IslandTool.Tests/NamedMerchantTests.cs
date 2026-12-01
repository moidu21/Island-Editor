using System.Xml.Linq;
using System.Text.Json;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class NamedMerchantTests
{
 [Theory][InlineData("Moderate")][InlineData("Colony01")][InlineData("Arctic")][InlineData("Africa")]
 public void NamedMerchantsExportTheirExactIslandsInEveryBiome(string biome)
 {
  var settings=new CustomSessionSettings{Biome=biome,RegionSize=3072,Merchants=RegionMerchants.All.Select(m=>m.Id).ToList()};
  var empty=new Dictionary<string,int>();var plan=CustomRegionLayout.Plan(settings,empty,empty);
  Assert.Equal(6,plan.Count(s=>s.Category=="ThirdParty"));
  var native=XDocument.Parse("<Root><MapTemplate><Size>2048 2048</Size><PlayableArea>0 0 2048 2048</PlayableArea></MapTemplate></Root>");
  var doc=CustomRegionLayout.Build(native,settings,empty,empty);
  foreach(var merchant in RegionMerchants.All){var e=doc.Descendants("Element").Single(e=>e.Element("MapFilePath")?.Value==merchant.Path);var slot=plan.Single(s=>s.Id=="merchant:"+merchant.Id+":0");Assert.Equal($"{slot.X} {slot.Y}",e.Element("Position")!.Value);Assert.Null(e.Element("Config"));Assert.Null(e.Parent!.Element("ElementType"));Assert.Equal("ThirdParty",e.Descendants("Type").Single().Element("id")!.Value);Assert.Equal(merchant.Width,slot.Width);}
 }
 [Fact] public void AddingAndRemovingAnotherMerchantKeepsMovedMerchantPosition()
 {
  var settings=new CustomSessionSettings{RegionSize=3072,Merchants=new(){"nate"}};var empty=new Dictionary<string,int>();
  var plan=CustomRegionLayout.Plan(settings,empty,empty);var nate=plan.Single(s=>s.Id=="merchant:nate:0");
  settings.PreserveLayout=true;settings.IslandPositions=new(){new(nate.Id,nate.X+8,nate.Y)};
  settings.Merchants.Add("eli");var restored=JsonSerializer.Deserialize<CustomSessionSettings>(JsonSerializer.Serialize(settings))!;
  var result=CustomRegionLayout.Plan(restored,empty,empty);Assert.Equal(nate.X+8,result.Single(s=>s.Id==nate.Id).X);Assert.Equal(2,result.Count);
  var copy=restored.Copy();copy.Merchants.Remove("eli");Assert.Equal(2,restored.Merchants.Count);Assert.Single(CustomRegionLayout.Plan(copy,empty,empty));
 }
 [Fact] public void InvalidAndDuplicateMerchantsAreRejected(){var s=new CustomSessionSettings{Merchants=new(){"nate","nate"}};var d=new Dictionary<string,int>();Assert.Throws<InvalidDataException>(()=>CustomRegionLayout.Plan(s,d,d));s.Merchants=new(){"missing"};Assert.Throws<InvalidDataException>(()=>CustomRegionLayout.Plan(s,d,d));}
}
