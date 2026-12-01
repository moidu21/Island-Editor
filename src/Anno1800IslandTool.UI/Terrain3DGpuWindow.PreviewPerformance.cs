using System.Windows;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;

namespace Anno1800IslandTool.UI;

public partial class Terrain3DGpuWindow
{
    private void InitializePreviewPerformance()
    {
        PreviewGpuLayersCheck.ToolTip=UserProfile.L(
            "Textures adaptées aux falaises, feuillage éclairé sur les deux faces et berges adoucies. Sans le mode économique : détail du terrain au zoom, reflets du relief et anticrénelage renforcé. Les outils conservent leur LOD de travail.",
            "Cliff-aware textures, two-sided foliage lighting and softer riverbanks. With economy mode off: terrain detail on zoom, terrain reflections and improved antialiasing. Editing tools keep their working LOD.",
            "An Felsen angepasste Texturen, beidseitige Laubbeleuchtung und weichere Ufer. Ohne Sparmodus: mehr Geländedetails beim Zoomen, Geländespiegelungen und bessere Kantenglättung. Werkzeuge behalten ihren Arbeits-LOD.");
        ApplyPreviewPerformance();
        Activated += (_,_) => UpdateWaterAnimation(GamePreviewCheck.IsChecked==true);
        Deactivated += (_,_) => UpdateWaterAnimation(false);
        StateChanged += (_,_) => UpdateWaterAnimation(GamePreviewCheck.IsChecked==true);
        IsVisibleChanged += (_,_) => UpdateWaterAnimation(GamePreviewCheck.IsChecked==true);
    }

    private void GamePreviewPerformance_Changed(object sender,RoutedEventArgs e)
    {
        if(_initializing || PreviewEconomyCheck is null)return;
        ApplyPreviewPerformance();
        UpdateAdaptivePreview();
    }

    private void ApplyPreviewPerformance()
    {
        bool economy=PreviewEconomyCheck.IsChecked==true;
        bool detailed=GamePreviewCheck.IsChecked==true && PreviewGpuLayersCheck?.IsChecked==true;
        GpuViewport.EnableSSAO=detailed && !economy;
        GpuViewport.SSAOIntensity=.65;
        GpuViewport.SSAOSamplingRadius=12;
        // D3DImage needs two refreshes for reliability, not six per water tick.
        GpuViewport.MinimumUpdateCount=2;
        GpuViewport.FXAALevel=economy?FXAALevel.Low:FXAALevel.High;
        PreviewShadowMap.Intensity=economy?.55:.45;
        // Depth peeling repeats the entire forest for each transparent depth layer.
        GpuViewport.OITRenderMode=OITRenderType.SinglePassWeighted;
        GpuViewport.EnableDpiScale=!economy;
        PreviewShadowMap.Resolution=new System.Windows.Size(economy?1024:2048,economy?1024:2048);
        foreach(var child in PreviewSceneryGroup.Children)
            if(child is InstancingMeshGeometryModel3D mesh)mesh.IsThrowingShadow=!economy;
        foreach(var material in new[]{_oceanPreviewMaterial,_riverPreviewMaterial})if(material!=null){
            var bounds=material.ReflectiveColor;bounds.Alpha=(ReferenceEquals(material,_riverPreviewMaterial)?1:0)+(economy?2:0);material.ReflectiveColor=bounds;
        }
        UpdateWaterAnimation(GamePreviewCheck.IsChecked==true);
    }
}
