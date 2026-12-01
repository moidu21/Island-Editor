using Anno1800IslandTool.Core.Localization;
using System.IO;
using System.Globalization;
using System.Runtime.InteropServices;
using Anno1800IslandTool.Core.Terrain;
using Anno1800IslandTool.Pipeline.Services;
using HelixToolkit.SharpDX;
using HelixToolkit.SharpDX.Shaders;
using HelixToolkit.Wpf.SharpDX;
using HelixToolkit.Maths;
using SharpDX.D3DCompiler;
namespace Anno1800IslandTool.UI.Rendering;

internal sealed record TerrainLayerPreview(PhongMaterial Material,byte[] Shader)
{
 private static readonly object ShaderLock = new();
 private static string? lastConstants;
 private static byte[]? lastShader;

 private static byte[] CompileTerrainShader(string constants)
 {
  lock (ShaderLock)
  {
   if (lastConstants == constants) return lastShader!;
   using var stream = typeof(TerrainLayerPreview).Assembly.GetManifestResourceStream("Anno1800IslandTool.UI.Rendering.Shaders.TerrainLayers.hlsl")!;
   using var reader = new StreamReader(stream);
   string source = reader.ReadToEnd().Replace("__TERRAIN_CONSTANTS__", constants);
   using var compiled = ShaderBytecode.Compile(source, "main", "ps_5_0", ShaderFlags.OptimizationLevel3);
   lastShader = compiled.Bytecode.Data;
   lastConstants = constants;
   return lastShader;
  }
 }

 private static byte[] BuildAtlas(IReadOnlyDictionary<int, PreviewTexture> textures, int[] materialIds,
  int columns, int rows, int resolution, int border, uint fallback, CancellationToken token)
 {
  int stride = resolution + border * 2, width = stride * columns;
  var data = new byte[checked(width * stride * rows * 4)];
  Parallel.For(0, columns * rows, new ParallelOptions { CancellationToken = token }, slot =>
  {
   PreviewTexture? texture = null;
   if (slot < materialIds.Length) textures.TryGetValue(materialIds[slot], out texture);
   int first = slot / columns * stride * width + slot % columns * stride;
   for (int y = 0; y < stride; y++)
   {
    token.ThrowIfCancellationRequested();
    var row = MemoryMarshal.Cast<byte, uint>(data.AsSpan((first + y * width) * 4, stride * 4));
    if (texture is null)
    {
     row.Fill(fallback);
     continue;
    }
    int sy = ((y - border + resolution) % resolution) * texture.Height / resolution;
    var source = MemoryMarshal.Cast<byte, uint>(texture.Rgba.AsSpan(sy * texture.Width * 4, texture.Width * 4));
    var tile = row.Slice(border, resolution);
    if (texture.Width == resolution) source.CopyTo(tile);
    else for (int x = 0; x < resolution; x++) tile[x] = source[x * texture.Width / resolution];
    tile[^border..].CopyTo(row[..border]);
    tile[..border].CopyTo(row[(border + resolution)..]);
   }
  });
  return data;
 }

 public static TerrainLayerPreview Build(TerrainMaterialMap map,Dictionary<int,PreviewTexture> diffuse,
  Dictionary<int,PreviewTexture> normals,Dictionary<int,PreviewTexture> specular,IReadOnlyList<PreviewLayer> layers,
  float worldWidth,float worldHeight,int resolution,byte[] tint,int tintSize,CancellationToken token,bool arctic=false)
 {
  var ordered=layers.Where(l=>diffuse.ContainsKey(l.Id)).ToArray();if(ordered.Length==0)throw new InvalidDataException(TextCatalog.T("No terrain layers"));
  var materialIds = ordered.Select(l => l.Id).Distinct().ToArray();
  int columns = 1, rows = 1;
  while (columns * rows < materialIds.Length)
  {
   if (columns == rows) columns *= 2;
   else rows *= 2;
  }
  int border = Math.Min(16, resolution), stride = resolution + 2 * border;
  int w = columns * stride, h = rows * stride;
  byte[] Atlas(Dictionary<int, PreviewTexture> textures, uint fallback) =>
   BuildAtlas(textures, materialIds, columns, rows, resolution, border, fallback, token);

  var packed = new byte[checked(map.Width * map.Height * 8)];
  var cells = MemoryMarshal.Cast<byte, uint>(packed.AsSpan());
  for (int y = 0; y < map.Height; y++)
  {
   token.ThrowIfCancellationRequested();
   int blockRow = y / map.MaterialIdBlockSize * map.BlockWidth;
   for (int x = 0; x < map.Width; x++)
   {
    int i = y * map.Width + x;
    cells[i * 2] = map.PackedMaterialIds[blockRow + x / map.MaterialIdBlockSize];
    cells[i * 2 + 1] = map.PackedMaterialAlphas[i];
   }
  }
  static string F(float n)=>n.ToString("R",CultureInfo.InvariantCulture);
  string constants=$"static const bool arcticTerrain={(arctic?"true":"false")};\n"+
   $"static const int mapWidth={map.Width},mapHeight={map.Height},layerCount={ordered.Length};\n"+
   $"static const float2 worldSize=float2({F(worldWidth)},{F(worldHeight)}),atlasSize=float2({w},{h});\nstatic const float tileSize={resolution},tileStride={stride},tileBorder={border};\n"+
   $"static const uint atlasColumns={columns};\n"+
   $"static const uint atlasSlots[{ordered.Length}]={{"+string.Join(",",ordered.Select(l=>Array.IndexOf(materialIds,l.Id)))+"};\n"+
   $"static const uint layerIds[{ordered.Length}]={{"+string.Join(",",ordered.Select(l=>l.Id))+"};\n"+
   $"static const float periods[{ordered.Length}]={{"+string.Join(",",ordered.Select(l=>F(diffuse[l.Id].Repetition)))+"};\n"+
   $"static const float sharpness[{ordered.Length}]={{"+string.Join(",",ordered.Select(l=>F(l.AlphaSharpness)))+"};\n";
  var shader = CompileTerrainShader(constants);
  var material=new PhongMaterial{DiffuseColor=Color4.White,AmbientColor=new(.38f,.38f,.38f,1),SpecularColor=Color4.White,SpecularShininess=12,
   DiffuseMap=new TextureModel(Atlas(diffuse,0xff808080),SharpDX.DXGI.Format.R8G8B8A8_UNorm,w,h),RenderDiffuseMap=true,
   NormalMap=new TextureModel(Atlas(normals,0xffff8080),SharpDX.DXGI.Format.R8G8B8A8_UNorm,w,h),RenderNormalMap=true,
   SpecularColorMap=new TextureModel(Atlas(specular,0xff000000),SharpDX.DXGI.Format.R8G8B8A8_UNorm,w,h),RenderSpecularColorMap=true,
   DiffuseAlphaMap=new TextureModel(packed,SharpDX.DXGI.Format.R32G32_UInt,map.Width,map.Height),RenderDiffuseAlphaMap=true,
   EmissiveMap=new TextureModel(tint,SharpDX.DXGI.Format.B8G8R8A8_UNorm,tintSize,tintSize),RenderEmissiveMap=true,
   DiffuseMapSampler=PreviewSampling.TerrainAtlas,RenderShadowMap=true,EnableAutoTangent=true};
  material.Freeze();return new(material,shader);
 }
 public static void Install(DefaultEffectsManager manager,Element3D mesh,byte[]? shader,string name="IslandDetailedTerrain",byte[]? transparentShader=null)
 {
  bool instanced=mesh is InstancingMeshGeometryModel3D;
  string baseName=instanced?DefaultRenderTechniqueNames.InstancingMesh:DefaultRenderTechniqueNames.Mesh;
  mesh.SceneNode.Detach();
  if(manager.HasTechnique(name))manager.RemoveTechnique(name);
  if(shader!=null){
   var original=manager[baseName].Description;
   var passes=original.PassDescriptions.Select(p=>(p.Name==DefaultPassNames.Default || (transparentShader!=null && p.Name==DefaultPassNames.OITPass)) ? new ShaderPassDescription(p.Name){
    ShaderList=p.ShaderList.Where(s=>s.ShaderType!=ShaderStage.Pixel).Append(new HelixToolkit.SharpDX.Shaders.ShaderDescription("IslandPreviewPS",ShaderStage.Pixel,new ShaderReflector(),p.Name==DefaultPassNames.OITPass?transparentShader!:shader)).ToArray(),
    BlendStateDescription=p.BlendStateDescription,DepthStencilStateDescription=p.DepthStencilStateDescription,RasterStateDescription=p.RasterStateDescription} : p).ToArray();
   manager.AddTechnique(new TechniqueDescription(name){InputLayoutDescription=original.InputLayoutDescription,PassDescriptions=passes});
  }
  mesh.SceneNode.OnSetRenderTechnique=m=>m[shader==null?baseName:name];
  mesh.SceneNode.Attach(manager);
 }
}
