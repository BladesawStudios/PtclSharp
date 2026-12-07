namespace PtclSharp.Assets;

public enum EffectTopology
{
    Triangles,
    TriangleStrip,
    Lines,
}

/// <summary>A draw model: six four-float attributes per vertex (position, normal, tangent, colour, two texture coordinates).</summary>
public sealed record EffectMesh(float[] Vertices, uint[] Indices, EffectTopology Topology)
{
    public const int FloatsPerVertex = 24;

    public int VertexCount => Vertices.Length / FloatsPerVertex;
}
