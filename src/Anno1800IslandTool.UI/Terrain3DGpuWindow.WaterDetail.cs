using System.IO;
using System.Numerics;
using HelixToolkit;
using HelixToolkit.Maths;
using HelixToolkit.SharpDX;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.UI.Rendering;
namespace Anno1800IslandTool.UI;
public partial class Terrain3DGpuWindow
{
 private byte[]? _waterTerrainColor;
 private static readonly Lazy<byte[]> DetailedWaterShader=new(()=>CompileWater("main"));
 private static readonly Lazy<byte[]> DetailedWaterOitShader=new(()=>CompileWater("WaterOIT"));
 private static byte[] CompileWater(string entry) {
  using var resource=typeof(Terrain3DGpuWindow).Assembly.GetManifestResourceStream("Anno1800IslandTool.UI.Rendering.Shaders.WaterPreview.hlsl")!;
  using var shader=SharpDX.D3DCompiler.ShaderBytecode.Compile(new StreamReader(resource).ReadToEnd(),entry,"ps_5_0");
  return shader.Bytecode.Data;
 }
 private void PrepareWaterTerrain()
 {
  const int size=256;float w=Math.Max(1,_project.Rd3d.GridWidth),h=Math.Max(1,_project.Rd3d.GridHeight);
  var data=new float[size*size*4];
  float rayTop=_sceneBounds.Max.Y+32;
  var positions=_geometry?.Positions;
  var indices=_geometry?.Indices;
  float defaultHeight=DecodedHeightToSceneY(TerrainHeightEncoding.WorldHeightToLegacyFineHeight(-24));
  Parallel.For(0,size,y=>{for(int x=0;x<size;x++){
   int i=(y*size+x)*4;
   float sceneGround=defaultHeight;
   if(_terrainRayIndex!=null && positions!=null && indices!=null && _terrainRayIndex.TryFindNearest(new Ray(new Vector3((x+.5f)*w/size,rayTop,(y+.5f)*h/size),-Vector3.UnitY),positions,indices,out var distance))sceneGround=rayTop-distance;
   data[i]=(_waterTerrainColor?[i+2]??80)/255f;data[i+1]=(_waterTerrainColor?[i+1]??90)/255f;data[i+2]=(_waterTerrainColor?[i]??65)/255f;
   data[i+3]=sceneGround;
  }});
  byte[] bytes=new byte[data.Length*4];Buffer.BlockCopy(data,0,bytes,0,bytes.Length);
  var texture=new TextureModel(bytes,SharpDX.DXGI.Format.R32G32B32A32_Float,size,size);
  float sea=DecodedHeightToSceneY(TerrainHeightEncoding.WorldHeightToLegacyFineHeight(0));
  foreach(var material in new[]{_oceanPreviewMaterial,_riverPreviewMaterial})if(material!=null){
   material.EmissiveMap=texture;material.RenderEmissiveMap=true;
   material.ReflectiveColor=new Color4(w,h,sea,(ReferenceEquals(material,_riverPreviewMaterial)?1:0)+(PreviewEconomyCheck.IsChecked==true?2:0));
   material.DiffuseMapSampler=PreviewSampling.Anisotropic;
  }
 }
 private void ApplyDetailedWater()
 {
  bool detailed=PreviewGpuLayersCheck.IsChecked==true;
  TerrainLayerPreview.Install(_effectsManager,PreviewOceanModel,detailed?DetailedWaterShader.Value:null,"IslandOcean",detailed?DetailedWaterOitShader.Value:null);
  TerrainLayerPreview.Install(_effectsManager,PreviewRiverWaterModel,detailed?DetailedWaterShader.Value:null,"IslandRiver",detailed?DetailedWaterOitShader.Value:null);
  if(!detailed)return;
  PrepareWaterTerrain();
  float width=Math.Max(1,_project.Rd3d.GridWidth),height=Math.Max(1,_project.Rd3d.GridHeight);
  float sea=DecodedHeightToSceneY(TerrainHeightEncoding.WorldHeightToLegacyFineHeight(-.025f));
  const int cells=160;var positions=new Vector3Collection();var normals=new Vector3Collection();var uv=new Vector2Collection();var colors=new Color4Collection();var indices=new IntCollection();
  for(int y=0;y<=cells;y++)for(int x=0;x<=cells;x++) {
   float px=width*(-.25f+1.5f*x/cells),pz=height*(-.25f+1.5f*y/cells),depth=24;
   if(px>=0 && px<=width && pz>=0 && pz<=height && _spatialIndex!=null && _spatialIndex.TrySampleWorldHeightFromNearest(px,pz,Math.Max(width,height)/cells*2,out var ground))
    depth=Math.Max(0,-(float)ground);
   positions.Add(new(px,sea,pz));normals.Add(Vector3.UnitY);uv.Add(new(px/320,pz/320));colors.Add(new Color4(1,1,1,Math.Clamp(depth/24,0,1)));
   if(x<cells && y<cells){int a=y*(cells+1)+x,b=a+1,c=a+cells+1,d=c+1;indices.AddRange(new[]{a,c,b,b,c,d});}
  }
  PreviewOceanModel.Geometry=new MeshGeometry3D{Positions=positions,Normals=normals,TextureCoordinates=uv,Colors=colors,Indices=indices};
  if(PreviewRiverWaterModel.Geometry is MeshGeometry3D river)river.Colors=new Color4Collection(river.Positions.Select(_=>new Color4(1,1,1,.10f)));
 }
}
