using System.Numerics;

namespace PtclSharp.Assets;

/// <summary>What one effect file needs for drawing, already decoded: read from the game's files or from a host's own cache.</summary>
/// <remarks>Each method returns null when the item is absent or cannot be prepared, and says why in <see cref="Messages"/>.</remarks>
public interface IEffectSource
{
    string Name { get; }

    IReadOnlyList<string> Messages { get; }

    EffectProgram? Program(int variation);

    EffectTexture? Texture(ulong guid);

    EffectMesh? Mesh(ulong id);

    /// <summary>The points of a volume primitive, which emission samples.</summary>
    IReadOnlyList<(Vector3 Position, Vector3 Normal)>? Primitive(ulong id);
}
