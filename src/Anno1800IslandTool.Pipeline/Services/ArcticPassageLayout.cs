using Anno1800IslandTool.Core.Localization;
using System.Xml.Linq;
namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>The validated compact layout for the official Passage, not other Arctic sessions.</summary>
public static class ArcticPassageLayout
{
 public const int Size=2560, Offset=640;
 public static bool Applies(string path,int activeSize)=>activeSize>384 && path.Replace('\\','/').Equals("data/dlc03/sessions/maps/colony_03_sp/colony_03_sp.a7tinfo",StringComparison.OrdinalIgnoreCase);
 private static XDocument Resource(string name)
 {
  using var stream=typeof(ArcticPassageLayout).Assembly.GetManifestResourceStream("Anno1800IslandTool.Pipeline.Resources.ArcticPassage."+name) ?? throw new InvalidDataException(name);
  return XDocument.Load(stream);
 }
 public static RandomMapLayout.Result Create(XDocument source)
 {
  var doc=new XDocument(source);var map=doc.Descendants("MapTemplate").Single();
  if(map.Element("Size")?.Value!="1920 1920" || map.Elements("TemplateElement").Count()!=55)throw new InvalidDataException(TextCatalog.T("Unexpected original Passage layout."));
  foreach(var element in map.Elements("TemplateElement"))
  {
   var pos=element.Element("Element")!.Element("Position")!;var xy=pos.Value.Split(' ',StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
   if(xy.Length!=2 || xy.Any(v=>v%8!=0))throw new InvalidDataException(TextCatalog.T("Unaligned native island position."));
   pos.Value=$"{xy[0]+Offset} {xy[1]+Offset}";
  }
  map.SetElementValue("Size","2560 2560");map.SetElementValue("PlayableArea","144 144 2536 2536");
  map.Add(Resource("Additions.xml").Root!.Elements().Select(n=>new XElement(n)));
  map.SetElementValue("ElementCount",map.Elements("TemplateElement").Count());
  return new(doc,0,224,224,768);
 }
 public static XDocument Editor()
 {
  var doc=Resource("Editor.xml");var chunks=doc.Root!.Element("Chunks")!;chunks.RemoveNodes();
  for(int x=0;x<Size/64;x++)chunks.Add(new XElement("Column",Enumerable.Range(0,Size/64).Select(y=>new XElement("Chunk",$"{x}x{y}"))));
  return doc;
 }

 internal static XElement[] FillerIslands() => Resource("Additions.xml").Root!.Elements()
  .Where(n => n.Element("Element")?.Element("MapFilePath") != null).Select(n => new XElement(n)).ToArray();
}
