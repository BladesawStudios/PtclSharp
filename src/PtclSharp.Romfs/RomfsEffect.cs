using System.Numerics;
using PtclSharp.Assets;

namespace PtclSharp.Romfs;

/// <summary>One effect file of a game dump, decoding its programs, textures and models as they are asked for.</summary>
public sealed class RomfsEffect : IEffectSource
{
    readonly List<string> _messages = [];
    readonly RomfsShaders _shaders;
    readonly RomfsTextures _textures;
    readonly MeshCache _meshes = new();

    internal RomfsEffect(string name, string path, PtclFile file, string? texToGo, string? bootupPack)
    {
        Name = name;
        Path = path;
        File = file;
        _shaders = new RomfsShaders(file, _messages);
        _textures = new RomfsTextures(file, texToGo, bootupPack, _messages);
        try { _meshes.Read(MeshDumpTool.EnsureCache(path, bootupPack ?? texToGo ?? "")); }
        catch (Exception e) { _messages.Add("meshes: " + e.Message); }
    }

    public string Name { get; }

    public string Path { get; }

    public PtclFile File { get; }

    public IReadOnlyList<string> Messages => _messages;

    public int VariationCount => _shaders.VariationCount;

    public string TextureName(ulong guid) => _textures.NameOf(guid);

    public EffectProgram? Program(int variation)
    {
        try { return _shaders.Decompile(variation); }
        catch (Exception e)
        {
            _messages.Add($"shader {variation}: {e.Message.Split('\n')[0]}");
            return null;
        }
    }

    public EffectTexture? Texture(ulong guid) => _textures.Decode(guid);

    public EffectMesh? Mesh(ulong id) => _meshes.Meshes.GetValueOrDefault(id);

    public IReadOnlyList<(Vector3 Position, Vector3 Normal)>? Primitive(ulong id) => _meshes.Primitives.GetValueOrDefault(id);
}
