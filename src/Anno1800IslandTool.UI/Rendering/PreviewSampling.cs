using SharpDX.Direct3D11;
namespace Anno1800IslandTool.UI.Rendering;
internal static class PreviewSampling
{
 internal static SamplerStateDescription TerrainAtlas { get {var sampler=Anisotropic;sampler.MaximumLod=4;return sampler;} }
 internal static SamplerStateDescription Anisotropic => new() {
  Filter=Filter.Anisotropic,MaximumAnisotropy=16,AddressU=TextureAddressMode.Wrap,
  AddressV=TextureAddressMode.Wrap,AddressW=TextureAddressMode.Wrap,
  MinimumLod=0,MaximumLod=float.MaxValue,ComparisonFunction=Comparison.Never
 };
}
