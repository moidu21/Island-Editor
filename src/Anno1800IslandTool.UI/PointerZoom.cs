using System.Windows;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf.SharpDX;
namespace Anno1800IslandTool.UI;
internal static class PointerZoom
{
    // Scale the camera about the picked world point: its screen projection stays fixed.
    internal static void Apply(Viewport3DX viewport, Point pointer, double factor, System.Numerics.Vector3? hit = null)
    {
        if (viewport.Camera is not HelixToolkit.Wpf.SharpDX.PerspectiveCamera camera) return;
        var look = camera.LookDirection;
        if (look.Length < .001) return;
        factor = Math.Clamp(look.Length * factor, 2, 4_000_000) / look.Length;
        Point3D anchor;
        if (hit is { } point) anchor = new Point3D(point.X, point.Y, point.Z);
        else
        {
            var ray = viewport.UnProject(pointer);
            var origin = new Point3D(ray.Position.X, ray.Position.Y, ray.Position.Z);
            var direction = new Vector3D(ray.Direction.X, ray.Direction.Y, ray.Direction.Z);
            var denominator = Vector3D.DotProduct(direction, look);
            if (!double.IsFinite(denominator) || Math.Abs(denominator) < 1e-9) return;
            var distance = Vector3D.DotProduct(camera.Position + look - origin, look) / denominator;
            if (!double.IsFinite(distance) || distance <= 0) return;
            anchor = origin + direction * distance;
        }
        camera.Position = anchor + (camera.Position - anchor) * factor;
        camera.LookDirection = look * factor;
    }
}
