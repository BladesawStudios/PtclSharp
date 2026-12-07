using PtclSharp.Assets;
using PtclSharp.Rendering.Gl;
using PtclSharp.Rendering.Lighting;
using Silk.NET.OpenGL;

namespace PtclSharp.Rendering.Assets;

/// <summary>One effect source's programs, textures and meshes on the GPU, uploaded on first use.</summary>
public sealed class EffectAssets : IDisposable
{
    readonly GL _gl;
    readonly GameEnvironment _environment;
    readonly Dictionary<int, GlProgram?> _programs = [];

    internal EffectAssets(GL gl, ProceduralTextures fallbacks, GameEnvironment environment, IEffectSource source)
    {
        _gl = gl;
        _environment = environment;
        Source = source;
        Textures = new GpuTextureCache(gl, fallbacks, source);
        Meshes = new GpuMeshCache(gl, source);
    }

    public IEffectSource Source { get; }

    public string Name => Source.Name;

    /// <summary>What the source could not prepare, and what the driver refused.</summary>
    public IEnumerable<string> Messages => Source.Messages.Concat(_failures);

    readonly List<string> _failures = [];

    internal GpuTextureCache Textures { get; }

    internal GpuMeshCache Meshes { get; }

    /// <summary>The program for a shader variation index, or null (with a message) when it cannot be built.</summary>
    public GlProgram? GetProgram(int variation)
    {
        if (_programs.TryGetValue(variation, out GlProgram? known))
            return known;
        GlProgram? program = null;
        try
        {
            if (Source.Program(variation) is { } prepared)
                program = Build(variation, prepared);
        }
        catch (Exception e)
        {
            _failures.Add($"shader {variation}: {e.Message.Split('\n')[0]}");
            Console.Error.WriteLine($"[{Name}] shader {variation}: {e.Message}");
        }
        return _programs[variation] = program;
    }

    GlProgram Build(int variation, EffectProgram prepared)
    {
        string vertex = EffectDebug.DebugVertex(prepared.Vertex);
        string fragment = ForwardShading.Apply(prepared.Fragment, ForwardShading.SunInViewSpace(_environment.SunDirection));
        fragment = EffectDebug.DebugFragment(fragment);
        if (EffectDebug.DumpGlslDirectory is { } directory)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, $"{Name}_{variation}.vert"), vertex);
            File.WriteAllText(Path.Combine(directory, $"{Name}_{variation}.frag"), fragment);
        }
        return new GlProgram(_gl, vertex, fragment, $"{Name}#{variation}");
    }

    public void Dispose()
    {
        foreach (GlProgram? program in _programs.Values)
            if (program is not null)
                _gl.DeleteProgram(program.Handle);
        _programs.Clear();
        Textures.Dispose();
        Meshes.Dispose();
    }
}
