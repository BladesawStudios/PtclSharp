using BfShaderSharp.Bnsh;
using BfShaderSharp.Decompile;
using PtclSharp.Rendering.Gl;
using PtclSharp.Rendering.Lighting;
using PtclSharp.Simulation.Resources;
using Silk.NET.OpenGL;

namespace PtclSharp.Rendering.Assets;

/// <summary>
/// Everything one effect file needs on the GPU: its emitter sets, its decompiled shader programs and its textures, built on first use. The simulation
/// resources are game-neutral; this class is where BotW's file layout (BNSH shader archive, BNTX textures, resident pack) is handled.
/// </summary>
public sealed class EffectAssets
{
    readonly GL _gl;
    readonly GameEnvironment _environment;
    readonly BnshFile? _shaders;
    readonly Dictionary<int, GlProgram?> _programs = [];

    public EffectAssets(GL gl, ProceduralTextures fallbacks, GameEnvironment environment, string name, PtclFile file, string? bootupPack, string effectPath)
    {
        _gl = gl;
        _environment = environment;
        Name = name;
        File = file;
        IEmitterResourceReader reader = EmitterResourceReaders.For(file.Version);
        Sets = file.Vfxb.EmitterSets.Select(set => reader.ReadSet(file.Vfxb, set)).ToArray();

        Meshes = new MeshLibrary(gl, effectPath, bootupPack ?? "");
        if (Meshes.Error is not null)
            Messages.Add("meshes: " + Meshes.Error);
        Textures = new TextureCatalog(gl, fallbacks, file, bootupPack, Messages);
        _shaders = OpenShaderArchive(file);
    }

    public string Name { get; }

    public PtclFile File { get; }

    public IReadOnlyList<EmitterSetResource> Sets { get; }

    public List<string> Messages { get; } = [];

    public MeshLibrary Meshes { get; }

    public TextureCatalog Textures { get; }

    public int VariationCount => _shaders?.VariationCount ?? 0;

    /// <summary>The program for a shader variation index, or null (with a message) when it cannot be built.</summary>
    public GlProgram? GetProgram(int variation)
    {
        if (variation < 0 || _shaders is null || variation >= _shaders.VariationCount)
            return null;
        if (_programs.TryGetValue(variation, out GlProgram? known))
            return known;
        GlProgram? program = null;
        try { program = Build(variation); }
        catch (Exception e)
        {
            Messages.Add($"shader {variation}: {e.Message.Split('\n')[0]}");
            Console.Error.WriteLine($"[{Name}] shader {variation}: {e.Message}");
        }
        return _programs[variation] = program;
    }

    GlProgram Build(int variation)
    {
        ShaderProgramBinary binary = _shaders!.Variation(variation).Program;
        if (binary.Code(ShaderStage.Vertex) is not { } vertexCode || binary.Code(ShaderStage.Fragment) is not { } fragmentCode)
            throw new InvalidOperationException("variation has no vertex/fragment stage");

        string vertex = EffectDebug.DebugVertex(GlslClean.Apply(ReflectedGlsl.Extract(vertexCode, binary.Reflection(ShaderStage.Vertex))));
        string fragment = GlslClean.Apply(ReflectedGlsl.Extract(fragmentCode, binary.Reflection(ShaderStage.Fragment)));
        vertex = NameStorageBuffers(vertex, binary.Reflection(ShaderStage.Vertex), "vp_s");
        fragment = NameStorageBuffers(fragment, binary.Reflection(ShaderStage.Fragment), "fp_s");
        vertex = GlslClean.SupplyMissingOutputs(GlslClean.FixVertexSamples(vertex), fragment);
        fragment = GlslClean.ForwardizeGBuffer(fragment, GlslClean.SunInViewSpace(_environment.SunDirection));
        fragment = EffectDebug.DebugFragment(fragment);

        if (EffectDebug.DumpGlslDirectory is { } directory)
        {
            Directory.CreateDirectory(directory);
            System.IO.File.WriteAllText(Path.Combine(directory, $"{Name}_{variation}.vert"), vertex);
            System.IO.File.WriteAllText(Path.Combine(directory, $"{Name}_{variation}.frag"), fragment);
        }
        return new GlProgram(_gl, vertex, fragment, $"{Name}#{variation}");
    }

    // The decompiler numbers storage buffers in descriptor order, which is the order of their reflected slots; give them their names back.
    static string NameStorageBuffers(string glsl, StageReflection? reflection, string prefix)
    {
        if (reflection is not { } r)
            return glsl;
        string[] names = Enumerable.Range(0, r.StorageBuffers.Count)
            .OrderBy(r.StorageBufferSlot).Select(r.StorageBuffers.Key).ToArray();
        for (int i = 0; i < names.Length; i++)
            glsl = glsl.Replace($"buffer _{prefix}{i}\n", $"buffer _{names[i]}\n").Replace($"buffer _{prefix}{i}\r\n", $"buffer _{names[i]}\r\n");
        return glsl;
    }

    static bool IsBnsh(PtclFile file, int at) => at >= 0 && at + 4 <= file.Vfxb.Data.Length && file.Vfxb.Data.AsSpan(at, 4).SequenceEqual("BNSH"u8);

    BnshFile? OpenShaderArchive(PtclFile file)
    {
        VfxbNode? node = file.Vfxb.Roots.FirstOrDefault(root => root.Kind == "GRSN");
        if (node?.DataOffset is not int at || !IsBnsh(file, at))
        {
            // TotK pads the archive to the next 4 KB boundary of the file.
            at = node?.DataOffset is int offset ? (offset + 0xFFF) & ~0xFFF : -1;
            if (!IsBnsh(file, at))
            {
                Messages.Add("shader archive: no BNSH at the GRSN node");
                return null;
            }
        }
        try { return BnshFile.Read(file.Vfxb.Data.AsMemory(at)); }
        catch (Exception e)
        {
            Messages.Add($"shader archive: {e.Message}");
            return null;
        }
    }
}
