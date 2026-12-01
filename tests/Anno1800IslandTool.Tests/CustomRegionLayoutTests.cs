using System.Xml.Linq;
using Anno1800IslandTool.Core.Models;
using Anno1800IslandTool.Pipeline.Services;
using Xunit;
namespace Anno1800IslandTool.Tests;
public class CustomRegionLayoutTests
{
 static readonly Dictionary<string,int> Footprints=new(){["islandtool_extended"]=768,["islandtool_small"]=192,["islandtool_medium"]=384,["islandtool_large"]=512};
 static readonly Dictionary<string,int> Counts=new(){["islandtool_extended"]=3,["islandtool_small"]=3,["islandtool_medium"]=2,["islandtool_large"]=2};
 [Theory][InlineData(2048)][InlineData(2304)][InlineData(2560)][InlineData(2816)][InlineData(3072)]
 public void ExactSizeDeterministicAndSafe(int side)
 {
  var settings=new CustomSessionSettings{RegionSize=side,LayoutSeed=123};
  var slots=CustomRegionLayout.Plan(settings,Footprints,Counts);
  Assert.Equal(slots,CustomRegionLayout.Plan(settings,Footprints,Counts));
  Assert.Single(slots.Where(s=>s.Category=="768"));
  for(int i=0;i<slots.Count;i++)
  {
   var a=slots[i];Assert.InRange(a.X,48,side-a.Width-48);Assert.InRange(a.Y,48,side-a.Width-48);Assert.Equal(0,a.X%8);Assert.Equal(0,a.Y%8);
   for(int j=i+1;j<slots.Count;j++){var b=slots[j];Assert.False(new MapPlacement.Box(a.X,a.Y,a.Width).Conflicts(new(b.X,b.Y,b.Width)));}
  }
  settings.LayoutSeed++;Assert.NotEqual(slots.Select(s=>(s.X,s.Y)),CustomRegionLayout.Plan(settings,Footprints,Counts).Select(s=>(s.X,s.Y)));
 }
 [Fact]public void ExportUsesExactlyPreviewPositionsWithoutStoryElements()
 {
  var native=XDocument.Parse("<Root><MapTemplate><Size>2048 2048</Size><PlayableArea>0 0 2048 2048</PlayableArea><TemplateElement><ElementType>0</ElementType><Element><MapFilePath>story.a7m</MapFilePath></Element></TemplateElement></MapTemplate></Root>");
  var settings=new CustomSessionSettings{RegionSize=2304,LayoutSeed=357};
  var expected=CustomRegionLayout.Plan(settings,Footprints,Counts);var doc=CustomRegionLayout.Build(native,settings,Footprints,Counts);
  Assert.Equal("2304 2304",doc.Descendants("MapTemplate").Single().Element("Size")!.Value);
  Assert.Empty(doc.Descendants("MapFilePath"));Assert.Equal(expected.Count,doc.Descendants("TemplateElement").Count());
  Assert.Equal(expected.Select(s=>$"{s.X} {s.Y}"),doc.Descendants("Position").Select(e=>e.Value));
  Assert.Equal(expected.Select(s=>s.Label),doc.Descendants("Element").Select(e=>e.Element("IslandLabel")?.Value??""));
 }
 [Fact]public void VanillaLargeSlotsAreHalfTheExtendedWidth()
 {
  var slots=CustomRegionLayout.Plan(new(){RegionSize=2560,LayoutSeed=42},Footprints,Counts);
  var ordinary=slots.Where(s=>s.Label.Length==0&&s.Category=="Large").ToArray();Assert.NotEmpty(ordinary);
  Assert.All(ordinary,s=>Assert.Equal(384,s.Width));
  Assert.Equal(768,slots.Single(s=>s.Category=="768").Width);
  Assert.All(slots.Where(s=>s.Label=="islandtool_large"),s=>Assert.Equal(512,s.Width)); // Real mod terrain remains authoritative.
 }
 [Theory][InlineData(2624)][InlineData(3136)][InlineData(4096)]
 public void RejectsOversizedSessions(int size)
 {
  var settings=new CustomSessionSettings{Guid=100,RegionSize=size};
  Assert.NotNull(settings.Validate(200));Assert.Throws<InvalidDataException>(()=>CustomRegionLayout.Plan(settings,Footprints,Counts));
 }
 [Fact]public void TooSmallFailsInsteadOfSilentlyExpanding()
 {
  var widths=Enumerable.Range(0,30).ToDictionary(i=>"islandtool_test"+i,_=>768);var counts=widths.ToDictionary(p=>p.Key,_=>1);
  Assert.Throws<InvalidDataException>(()=>CustomRegionLayout.Plan(new(){RegionSize=2048},widths,counts));
 }
 [Fact]public void EditedLayoutSurvivesSerializationAndExport()
 {
  var settings=new CustomSessionSettings{RegionSize=3072,Biome="Moderate",MerchantCount=2,IncludePirates=true,LayoutSeed=357};
  var slots=CustomRegionLayout.Plan(settings,Footprints,Counts).ToList();var first=slots[0];
  var moved=first with{X=first.X+8};Assert.True(CustomRegionLayout.CanPlace(moved,slots,3072));slots[0]=moved;
  settings.PreserveLayout=true;settings.IslandPositions=slots.Select(s=>new RegionIslandPosition(s.Id,s.X,s.Y)).ToList();
  var saved=System.Text.Json.JsonSerializer.Deserialize<CustomSessionSettings>(System.Text.Json.JsonSerializer.Serialize(settings))!;
  Assert.Equal(slots,CustomRegionLayout.Plan(saved,Footprints,Counts));
  var native=XDocument.Parse("<Root><MapTemplate><Size>2048 2048</Size><PlayableArea>0 0 2048 2048</PlayableArea></MapTemplate></Root>");
  var doc=CustomRegionLayout.Build(native,saved,Footprints,Counts);
  Assert.Equal(slots.Select(s=>$"{s.X} {s.Y}"),doc.Descendants("Position").Select(e=>e.Value));
  Assert.Equal(2,doc.Descendants("Config").Count(c=>c.Element("Type")?.Element("id")?.Value=="ThirdParty"));
  Assert.Single(doc.Descendants("Config").Where(c=>c.Element("Type")?.Element("id")?.Value=="Pirate"));
 }
 [Fact]public void InvalidManualPlacementIsRejectedAndCopyIsIndependent()
 {
  var settings=new CustomSessionSettings{RegionSize=3072,IslandPositions=[new("islandtool_extended:0",0,0)]};
  var copy=settings.Copy();copy.IslandPositions.Clear();Assert.Single(settings.IslandPositions);
  Assert.Throws<InvalidDataException>(()=>CustomRegionLayout.Plan(settings,Footprints,Counts));
  settings.IslandPositions=[new("islandtool_extended:0",48,48),new("islandtool_small:0",48,48)];
  Assert.Throws<InvalidDataException>(()=>CustomRegionLayout.Plan(settings,Footprints,Counts));
 }
 [Theory][InlineData("Moderate",3,true)][InlineData("Colony01",1,true)][InlineData("Africa",0,false)][InlineData("Arctic",0,false)]
 public void NpcChoicesRespectBiome(string biome,int merchants,bool pirate)
 {
  var settings=new CustomSessionSettings{RegionSize=3072,Biome=biome,MerchantCount=merchants,IncludePirates=pirate};
  var slots=CustomRegionLayout.Plan(settings,Footprints,Counts);
  Assert.Equal(merchants,slots.Count(s=>s.Category=="ThirdParty"));Assert.Equal(pirate?1:0,slots.Count(s=>s.Category=="Pirate"));
  settings.MerchantCount++;Assert.Throws<InvalidDataException>(()=>CustomRegionLayout.Plan(settings,Footprints,Counts));
 }

 [Fact]public void RemovedOrdinarySlotDoesNotReappear()
 {
  var settings=new CustomSessionSettings{RegionSize=3072,Biome="Colony01"};var slots=CustomRegionLayout.Plan(settings,Footprints,Counts).ToList();
  var removed=slots.First(s=>s.Label.Length==0);slots.Remove(removed);settings.PreserveLayout=true;settings.IslandPositions=slots.Select(s=>new RegionIslandPosition(s.Id,s.X,s.Y)).ToList();
  Assert.Equal(slots,CustomRegionLayout.Plan(settings,Footprints,Counts));
  settings.MerchantCount=1;var extended=CustomRegionLayout.Plan(settings,Footprints,Counts);Assert.Single(extended.Where(s=>s.Category=="ThirdParty"));Assert.DoesNotContain(extended,s=>s.Id==removed.Id);
  Assert.All(slots,s=>Assert.Contains(s,extended));
 }

}
