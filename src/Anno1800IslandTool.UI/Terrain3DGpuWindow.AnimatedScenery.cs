using System.Numerics;
using System.Xml.Linq;
using Anno1800IslandTool.Pipeline.Services;
using HelixToolkit;
using HelixToolkit.SharpDX;

namespace Anno1800IslandTool.UI;
public partial class Terrain3DGpuWindow
{
    private void RefreshAnimatedSceneryMarkers()
    {
        if (AnimatedSceneryMarkers is null) return;
        var positions = new Vector3Collection();
        var indices = new IntCollection();
        void Mark(Vector3 p, float scale)
        {
            var c = new Vector3(p.X * Math.Max(1,_project.Rd3d.GridWidth) / Math.Max(1,_project.Root.MapSize),
                WorldHeightToSceneY(p.Y), p.Z * Math.Max(1,_project.Rd3d.GridHeight) / Math.Max(1,_project.Root.MapSize));
            void Segment(Vector3 a, Vector3 b) { int i=positions.Count; positions.Add(a); positions.Add(b); indices.Add(i); indices.Add(i+1); }
            float radius=25*Math.Clamp(scale,.1f,20);
            Segment(c-new Vector3(radius,0,0),c+new Vector3(radius,0,0));
            Segment(c-new Vector3(0,0,radius),c+new Vector3(0,0,radius));
            Segment(c,c+new Vector3(0,radius*3,0));
        }
        foreach (var p in _pendingScenery.Where(p=>AnimatedSceneryPlacement.Supports(p.File)))
            Mark(new Vector3(p.Position.X,p.Position.Y,p.Position.Z),p.Scale);
        if (!string.IsNullOrWhiteSpace(_project.RawContent.GameDataText))
        {
            try
            {
                foreach (var node in XDocument.Parse(_project.RawContent.GameDataText).Descendants("objects").Elements()
                    .Where(n=>n.Element("guid")?.Value==AnimatedSceneryPlacement.WaterfallGuid))
                    Mark(PreviewSceneReader.Vector(node.Element("Position")?.Value),
                        PreviewSceneReader.Number(node.Element("Mesh")?.Element("Scale")?.Value,1));
            }
            catch (System.Xml.XmlException) { }
        }
        AnimatedSceneryMarkers.Geometry = new LineGeometry3D { Positions=positions,Indices=indices };
        RequestViewportRefresh();
        AnimatedSceneryMarkers.IsRendering = positions.Count>0;
        RequestViewportRefresh();
    }
}
