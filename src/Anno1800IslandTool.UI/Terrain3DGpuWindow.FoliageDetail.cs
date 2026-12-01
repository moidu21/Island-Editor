using System.IO;
using HelixToolkit.Wpf.SharpDX;
using Anno1800IslandTool.UI.Rendering;
namespace Anno1800IslandTool.UI;
public partial class Terrain3DGpuWindow
{
 private static readonly Lazy<byte[]> LeafShader=new(()=>CompileLeaf("main"));
 private static readonly Lazy<byte[]> LeafOitShader=new(()=>CompileLeaf("LeafOIT"));

 private static byte[] CompileLeaf(string entry){
  using var stream=typeof(Terrain3DGpuWindow).Assembly.GetManifestResourceStream("Anno1800IslandTool.UI.Rendering.Shaders.FoliagePreview.hlsl")!;
  using var code=SharpDX.D3DCompiler.ShaderBytecode.Compile(new StreamReader(stream).ReadToEnd(),entry,"ps_5_0");
  return code.Bytecode.Data;
 }
 private void InstallFoliage(InstancingMeshGeometryModel3D model){
  const string name="IslandLeaves";
  if(!_effectsManager.HasTechnique(name))TerrainLayerPreview.Install(_effectsManager,model,LeafShader.Value,name,LeafOitShader.Value);
  else {model.SceneNode.Detach();model.SceneNode.OnSetRenderTechnique=m=>m[name];model.SceneNode.Attach(_effectsManager);}
 }
}
