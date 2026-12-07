using PtclSharp.Assets;
using Silk.NET.OpenGL;

namespace PtclSharp.Rendering.Assets;

/// <summary>A draw mesh (an effect's G3D model) on the GPU.</summary>
internal sealed class GpuMesh
{
    public uint Pos, Normal, Tangent, Color, Uv0, Uv1, Indices;
    public int IndexCount;
    public PrimitiveType Topology = PrimitiveType.Triangles;
}

/// <summary>The draw meshes of one effect source as GL buffers.</summary>
internal sealed unsafe class GpuMeshCache(GL gl, IEffectSource source) : IDisposable
{
    readonly Dictionary<ulong, GpuMesh?> _uploaded = [];

    public GpuMesh? Get(ulong id)
    {
        if (_uploaded.TryGetValue(id, out GpuMesh? known))
            return known;
        return _uploaded[id] = source.Mesh(id) is { } mesh ? Upload(mesh) : null;
    }

    GpuMesh Upload(EffectMesh source)
    {
        var mesh = new GpuMesh
        {
            Pos = Attribute(source, 0), Normal = Attribute(source, 1), Tangent = Attribute(source, 2), Color = Attribute(source, 3),
            Uv0 = Attribute(source, 4), Uv1 = Attribute(source, 5), IndexCount = source.Indices.Length,
            Topology = source.Topology switch
            {
                EffectTopology.TriangleStrip => PrimitiveType.TriangleStrip,
                EffectTopology.Lines => PrimitiveType.Lines,
                _ => PrimitiveType.Triangles,
            },
        };
        mesh.Indices = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, mesh.Indices);
        fixed (uint* p = source.Indices)
            gl.BufferData(BufferTargetARB.ElementArrayBuffer, (nuint)(source.Indices.Length * 4), p, BufferUsageARB.StaticDraw);
        return mesh;
    }

    // One vec4 buffer out of the interleaved six-attribute vertex data.
    uint Attribute(EffectMesh mesh, int slot)
    {
        float[] values = new float[mesh.VertexCount * 4];
        for (int i = 0; i < mesh.VertexCount; i++)
            Array.Copy(mesh.Vertices, (i * EffectMesh.FloatsPerVertex) + (slot * 4), values, i * 4, 4);
        uint buffer = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, buffer);
        fixed (float* p = values)
            gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(values.Length * 4), p, BufferUsageARB.StaticDraw);
        return buffer;
    }

    public void Dispose()
    {
        foreach (GpuMesh? mesh in _uploaded.Values)
            if (mesh is not null)
                foreach (uint buffer in new[] { mesh.Pos, mesh.Normal, mesh.Tangent, mesh.Color, mesh.Uv0, mesh.Uv1, mesh.Indices })
                    gl.DeleteBuffer(buffer);
        _uploaded.Clear();
    }
}
