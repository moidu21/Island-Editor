using Anno1800IslandTool.Core.Models;
namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>Read-only snapshot of exactly the private normal selected by the export rules.</summary>
public static class PreviewPrivateNormals
{
 public static Dictionary<int,byte[]> Snapshot(IslandProject project,IEnumerable<MaterialDefinition> materials)
 {
  var result=new Dictionary<int,byte[]>();var state=project.SurfaceDetails;if(state==null)return result;
  foreach(var material in materials.Where(m=>m.Type=="0")) {
   string? prefix=null;
   if(state.FineNormalsEnabled && state.FineNormalSources.TryGetValue(material.Id,out var source) && string.Equals(source,material.FileName,StringComparison.OrdinalIgnoreCase))
    prefix=SurfaceDetailExport.TextureRoot+state.Key+"/fine/"+material.Id+"/";
   else if(state.HillNormalEnabled && state.HillNormalStrength<1 && string.Equals(material.FileName,state.HillNormalSource,StringComparison.OrdinalIgnoreCase))
    prefix=SurfaceDetailExport.TextureRoot+state.Key+"/hill_normal/";
   if(prefix!=null && state.Files.TryGetValue(prefix+"normal_0.dds",out var bytes))result[material.Id]=(byte[])bytes.Clone();
  }
  return result;
 }
}
