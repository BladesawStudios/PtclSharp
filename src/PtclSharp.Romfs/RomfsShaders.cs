using BfShaderSharp.Bnsh;
using BfShaderSharp.Decompile;
using PtclSharp.Assets;

namespace PtclSharp.Romfs;

/// <summary>Decompiles the variations of an effect file's shader archive into GLSL a desktop driver accepts.</summary>
internal sealed class RomfsShaders
{
    readonly BnshFile? _archive;

    public RomfsShaders(PtclFile file, List<string> messages) => _archive = Open(file, messages);

    public int VariationCount => _archive?.VariationCount ?? 0;

    public EffectProgram? Decompile(int variation)
    {
        if (variation < 0 || variation >= VariationCount)
            return null;
        ShaderProgramBinary binary = _archive!.Variation(variation).Program;
        if (binary.Code(ShaderStage.Vertex) is not { } vertexCode || binary.Code(ShaderStage.Fragment) is not { } fragmentCode)
            throw new InvalidOperationException("variation has no vertex/fragment stage");

        string vertex = GlslClean.Apply(ReflectedGlsl.Extract(vertexCode, binary.Reflection(ShaderStage.Vertex)));
        string fragment = GlslClean.Apply(ReflectedGlsl.Extract(fragmentCode, binary.Reflection(ShaderStage.Fragment)));
        vertex = NameStorageBuffers(vertex, binary.Reflection(ShaderStage.Vertex), "vp_s");
        fragment = NameStorageBuffers(fragment, binary.Reflection(ShaderStage.Fragment), "fp_s");
        return new EffectProgram(GlslClean.SupplyMissingOutputs(GlslClean.FixVertexSamples(vertex), fragment), fragment);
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

    static BnshFile? Open(PtclFile file, List<string> messages)
    {
        VfxbNode? node = file.Vfxb.Roots.FirstOrDefault(root => root.Kind == "GRSN");
        if (node?.DataOffset is not int at || !IsBnsh(file, at))
        {
            // TotK pads the archive to the next 4 KB boundary of the file.
            at = node?.DataOffset is int offset ? (offset + 0xFFF) & ~0xFFF : -1;
            if (!IsBnsh(file, at))
            {
                messages.Add("shader archive: no BNSH at the GRSN node");
                return null;
            }
        }
        try { return BnshFile.Read(file.Vfxb.Data.AsMemory(at)); }
        catch (Exception e)
        {
            messages.Add($"shader archive: {e.Message}");
            return null;
        }
    }
}
