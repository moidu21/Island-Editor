namespace Anno1800IslandTool.Pipeline.Services;
/// <summary>Native fixed merchant islands; widths verified from a7minfo.</summary>
public static class RegionMerchants
{
 public sealed record Merchant(string Id,string Name,string Path,int Width,string Label="") { public override string ToString()=>Name; }
 public static readonly IReadOnlyList<Merchant> All = new Merchant[]{
 new("blake","Sir Archibald Blake","data/sessions/islands/pool/moderate/moderate_3rdparty02_01/moderate_3rdparty02_01.a7m",128),
 new("eli","Eli Bleakworth","data/sessions/islands/pool/moderate/moderate_3rdparty07_01/moderate_3rdparty07_01.a7m",128),
 new("kahina","Madame Kahina","data/sessions/islands/pool/moderate/moderate_3rdparty08_01/moderate_3rdparty08_01.a7m",128),
 new("isabel","Isabel Sarmento","data/sessions/islands/pool/colony01/colony01_3rdparty05_01/colony01_3rdparty05_01.a7m",128),
 new("nate",Anno1800IslandTool.Core.Localization.TextCatalog.T("Nate — Le Trésor englouti (DLC)"),"data/dlc01/sessions/islands/pool/moderate_3rdparty06_01/moderate_3rdparty06_01.a7m",128,"old_nate_island"),
 new("ketema",Anno1800IslandTool.Core.Localization.TextCatalog.T("Empereur Ketema — Terre des lions (DLC)"),"data/dlc06/sessions/islands/pool/colony02_3rdparty10_01/colony02_3rdparty10_01.a7m",320)
 };
 public static Merchant Get(string id)=>All.SingleOrDefault(m=>m.Id==id)??throw new InvalidDataException(Anno1800IslandTool.Core.Localization.TextCatalog.T("Marchand inconnu : ")+id);
 public static Merchant? FromSlot(string id)=>id.StartsWith("merchant:")?Get(id.Split(':')[1]):null;
}
