using System.Numerics;
using Anno1800IslandTool.Core.Terrain;
using HelixToolkit;
using HelixToolkit.Maths;
using HelixToolkit.SharpDX;
namespace Anno1800IslandTool.UI;
public partial class Terrain3DGpuWindow
{
 private MeshGeometry3D? _finePreviewGeometry;
 private MeshGeometry3D? _coarsePreviewGeometry;
 private bool _finePreviewActive;
 private int _adaptiveVersion;
 private bool _refreshingAdaptive;
 private void InvalidateAdaptivePreview(){
  _adaptiveVersion++;_finePreviewGeometry=null;_coarsePreviewGeometry=null;_finePreviewActive=false;
  if(_geometry!=null)TerrainModel.Geometry=_geometry;
 }
 private async void RefreshAdaptiveOnNavigation(){
  if(_refreshingAdaptive || _previewClosed || !IsLoaded || GamePreviewCheck.IsChecked!=true || GetBrushMode()!=GpuBrushMode.Navigation || _finePreviewGeometry!=null)return;
  _refreshingAdaptive=true;
  try{await PrepareFinePreviewAsync(_resourceLifetime.Token);if(!_previewClosed && PreviewGpuLayersCheck.IsChecked==true)PrepareWaterTerrain();}
  catch(OperationCanceledException){}
  catch(Exception ex){GamePreviewStatus.Text=UiLocalizationManager.T("Aperçu indisponible : ")+ex.Message;}
  finally{_refreshingAdaptive=false;}
 }
 private async Task PrepareFinePreviewAsync(CancellationToken token)
 {
  int version=_adaptiveVersion;
  _finePreviewGeometry=null;_coarsePreviewGeometry=null;_finePreviewActive=false;
  if(PreviewGpuLayersCheck.IsChecked!=true)return;
  // LOD 0/1 contain metadata, not finer terrain. Use only real editable geometry.
  var groups=_project.MeshPages.Values.Where(p=>MeshPageClassifier.CanEditGeometry(p)
   && !_project.SuppressedTerrainPagePaths.Contains(p.OriginalRelativePath))
   .GroupBy(p=>p.Key.Lod).OrderBy(g=>g.Key)
   .Where(g=>g.Sum(p=>p.Clusters.Sum(c=>(long)c.Vertices.Count))<=2000000).ToArray();
  if(groups.Length==0)return;
  var finest=groups[0];var coarse=groups.LastOrDefault(g=>g.Key<=finest.Key+2) ?? finest;
  async Task<MeshGeometry3D> Build(IGrouping<int,MeshPage> group){
   if(group.Key==GetSelectedLod())return _geometry!;
   var pages=group.ToArray();var build=await Task.Run(()=>BuildGpuData(pages,group.Key,token,false,buildSpatialIndex:false),token);
   token.ThrowIfCancellationRequested();
   float shift=(build.MinimumDecodedHeight-_minimumDecodedHeight)*_sceneHeightScale;
   float w=Math.Max(1,_project.Rd3d.GridWidth),h=Math.Max(1,_project.Rd3d.GridHeight);
   return new MeshGeometry3D{
    Positions=new Vector3Collection(build.Positions.Select(p=>p+new Vector3(0,shift,0))),
    Normals=new Vector3Collection(build.Normals),Indices=new IntCollection(build.Indices),
    TextureCoordinates=new Vector2Collection(build.Positions.Select(p=>new Vector2(p.X/w,p.Z/h)))
   };
  }
  var fine=await Build(finest);
  var far=coarse.Key==finest.Key?fine:await Build(coarse);
  if(version!=_adaptiveVersion)return;
  _finePreviewGeometry=fine;_coarsePreviewGeometry=far;
  UpdateAdaptivePreview();
 }
 private void UpdateAdaptivePreview()
 {
  if(_geometry is null)return;
  bool eligible=GamePreviewCheck.IsChecked==true && PreviewGpuLayersCheck.IsChecked==true
   && PreviewEconomyCheck.IsChecked!=true && _finePreviewGeometry!=null && GetBrushMode()==GpuBrushMode.Navigation;
  double distance=GpuViewport.Camera?.LookDirection.Length ?? double.MaxValue;
  double span=Math.Max(1,Math.Max(_project.Rd3d.GridWidth,_project.Rd3d.GridHeight));
  bool fine=eligible && distance<span*(_finePreviewActive?1.05:.85);
  var desired=eligible?(fine?_finePreviewGeometry:_coarsePreviewGeometry):_geometry;
  if(!ReferenceEquals(TerrainModel.Geometry,desired)){TerrainModel.Geometry=desired;RequestViewportRefresh();}
  _finePreviewActive=fine;
 }
}
