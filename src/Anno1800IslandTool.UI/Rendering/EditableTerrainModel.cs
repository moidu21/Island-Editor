using System.Numerics;
using HelixToolkit.Maths;
using HelixToolkit.SharpDX;
using HelixToolkit.SharpDX.Core;
using HelixToolkit.SharpDX.Model.Scene;
using HelixToolkit.SharpDX.Render;
using HelixToolkit.SharpDX.Utilities;
using HelixToolkit.Wpf.SharpDX;
using SharpDX.Direct3D11;

namespace Anno1800IslandTool.UI.Rendering;

public sealed class EditableTerrainModel : MeshGeometryModel3D
{
    protected override SceneNode OnCreateSceneNode() => new EditableMeshNode();

    private sealed class EditableMeshNode : MeshNode
    {
        protected override IAttachableBufferModel OnCreateBufferModel(Guid modelId, Geometry3D geometry)
            => geometry is EditableTerrainGeometry && EffectsManager?.GeometryBufferManager is { } manager
                ? manager.Register<TerrainBufferModel>(modelId, geometry)
                : base.OnCreateBufferModel(modelId, geometry);
    }
}

internal sealed class EditableTerrainGeometry : MeshGeometry3D
{
    internal const int BlockSize = 256;
    internal readonly long[] BlockRevisions;
    internal long Revision;
    private readonly TerrainRayIndex _rayIndex;

    public EditableTerrainGeometry(int vertexCount, TerrainRayIndex rayIndex)
    {
        BlockRevisions = new long[(vertexCount + BlockSize - 1) / BlockSize];
        _rayIndex = rayIndex;
    }

    public override bool HitTest(HitTestContext context, Matrix4x4 modelMatrix, ref List<HitTestResult> hits, object originalSource)
    {
        if (modelMatrix != Matrix4x4.Identity || ReturnMultipleHitsOnHitTest || context is null)
            return base.HitTest(context, modelMatrix, ref hits, originalSource);

        var ray = context.RayWS;
        ray.Direction = Vector3.Normalize(ray.Direction);
        if (!_rayIndex.TryFindNearest(ray, Positions, Indices, out float distance, out int offset, true)) return false;
        int a = Indices[offset], b = Indices[offset + 1], c = Indices[offset + 2];
        var point = ray.Position + ray.Direction * distance;
        hits.Add(new HitTestResult
        {
            IsValid = true, ModelHit = originalSource, Geometry = this, PointHit = point,
            Distance = Vector3.Distance(ray.Position, point),
            NormalAtHit = Vector3.Normalize(Vector3.Cross(Positions[b] - Positions[a], Positions[c] - Positions[a])),
            TriangleIndices = Tuple.Create(a, b, c), Tag = offset / 3, IndiceStartLocation = offset / 3
        });
        return true;
    }

    internal void NotifyEdited(IEnumerable<int> affected)
    {
        long next = Revision + 1;
        foreach (int vertex in affected) Volatile.Write(ref BlockRevisions[vertex / BlockSize], next);
        Volatile.Write(ref Revision, next);
        UpdateVertices();
        UpdateColors();
    }
}

// Keep the three Helix vertex streams and the stock index buffer. Only the position/normal
// and color streams need writable D3D11 default buffers for local UpdateSubresource calls.
internal sealed class TerrainBufferModel : DefaultMeshGeometryBufferModel
{
    private readonly long[] _uploaded = [-1, -1, -1];
    private readonly DefaultVertex[] _vertices = new DefaultVertex[EditableTerrainGeometry.BlockSize];
    private readonly Color4[] _colors = new Color4[EditableTerrainGeometry.BlockSize];

    public TerrainBufferModel() : base([
        new ImmutableBufferProxy(DefaultVertex.SizeInBytes, BindFlags.VertexBuffer, ResourceOptionFlags.None, ResourceUsage.Default),
        new ImmutableBufferProxy(sizeof(float) * 2, BindFlags.VertexBuffer),
        new ImmutableBufferProxy(sizeof(float) * 4, BindFlags.VertexBuffer, ResourceOptionFlags.None, ResourceUsage.Default)
    ], false) { }

    protected override void OnCreateVertexBuffer(DeviceContextProxy context, IElementsBufferProxy buffer,
        int stream, Geometry3D geometry, IDeviceResources resources)
    {
        if (geometry is not EditableTerrainGeometry mesh || stream is not (0 or 2))
        {
            base.OnCreateVertexBuffer(context, buffer, stream, geometry, resources);
            return;
        }

        long version = Volatile.Read(ref mesh.Revision);
        long previous = _uploaded[stream];
        var destination = buffer.Buffer;
        int dirtyBlocks = 0;
        foreach (ref long revision in mesh.BlockRevisions.AsSpan())
            if (Volatile.Read(ref revision) > previous) dirtyBlocks++;
        // A full upload is cheaper than thousands of disjoint D3D commands after a broad edit.
        if (previous < 0 || version <= previous || destination is null || context.IsDeferred ||
            buffer.ElementCount != mesh.Positions.Count || mesh.Colors?.Count != mesh.Positions.Count ||
            dirtyBlocks > Math.Max(32, mesh.BlockRevisions.Length / 3))
        {
            base.OnCreateVertexBuffer(context, buffer, stream, geometry, resources);
        }
        else
        {
            for (int block = 0; block < mesh.BlockRevisions.Length; block++)
            {
                if (Volatile.Read(ref mesh.BlockRevisions[block]) <= previous) continue;
                int first = block * EditableTerrainGeometry.BlockSize;
                int count = Math.Min(EditableTerrainGeometry.BlockSize, mesh.Positions.Count - first);
                var region = new ResourceRegion(first * buffer.StructureSize, 0, 0,
                    (first + count) * buffer.StructureSize, 1, 1);
                if (stream == 0)
                {
                    for (int i = 0; i < count; i++)
                    {
                        int v = first + i;
                        _vertices[i] = new DefaultVertex
                        {
                            Position = new Vector4(mesh.Positions[v], 1f), Normal = mesh.Normals[v],
                            Tangent = mesh.Tangents?[v] ?? default, BiTangent = mesh.BiTangents?[v] ?? default
                        };
                    }
                    context.UpdateSubresource(_vertices, destination, 0, 0, 0, region);
                }
                else
                {
                    for (int i = 0; i < count; i++) _colors[i] = mesh.Colors[first + i];
                    context.UpdateSubresource(_colors, destination, 0, 0, 0, region);
                }
            }
        }
        _uploaded[stream] = version;
    }
}
