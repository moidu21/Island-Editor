using System.Windows.Threading;
namespace Anno1800IslandTool.UI;
public partial class Terrain3DGpuWindow
{
    private bool _redrawQueued;
    private void RequestViewportRefresh()
    {
        if (_previewClosed || _redrawQueued) return;
        _redrawQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
        {
            _redrawQueued = false;
            if (_previewClosed) return;
            GpuViewport.InvalidateSceneGraph();
            GpuViewport.InvalidateRender();
        }));
    }
}
