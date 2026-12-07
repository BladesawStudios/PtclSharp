using System.Text.RegularExpressions;

namespace PtclSharp.Romfs;

/// <summary>Makes the Tegra decompiler's GLSL compile on a desktop driver (the same fixes WildRenderingSharp applies).</summary>
public static partial class GlslClean
{
    private static readonly string[] DroppedPrefixes = ["#extension", "#pragma optionNV"];

    private static readonly string[] SafeMath =
    [
        "#define safe_log2(x) log2(max(float(x), 1e-7))",
        "#define log2(x) safe_log2(x)",
        "#define safe_inversesqrt(x) inversesqrt(max(float(x), 1e-12))",
        "#define inversesqrt(x) safe_inversesqrt(x)",
    ];

    [GeneratedRegex(@"binding\s*=\s*-\d+")]
    private static partial Regex NegativeBinding();

    [GeneratedRegex(@"^[ \t]*fp_s\d+\.data\[[^\]\n]*\][ \t]*=(?!=)[^;\n]*;", RegexOptions.Multiline)]
    private static partial Regex FragmentStorageWrite();

    private const string NL = "\n";

    [GeneratedRegex(@"location\s*=\s*(\d+)\)\s*(?:(?:flat|noperspective|smooth)\s+)?out\s")]
    private static partial Regex VertexOutput();

    [GeneratedRegex(@"location\s*=\s*(\d+)\)\s*((?:(?:flat|noperspective|smooth)\s+)?)in\s+(\w+)\s+\w+\s*;")]
    private static partial Regex FragmentInput();

    [GeneratedRegex(@"\btexture\((\w+), (vec\d\([^()]*\)), ([^()]+)\)")]
    private static partial Regex BiasedSample();

    [GeneratedRegex(@"(?<=\bfma\((?:[^();]*, )?)(-?\d+)(?=[,)])")]
    private static partial Regex IntegerInFma();

    /// <summary>
    /// A vertex stage has no derivatives, so desktop GLSL refuses a biased sample there; the bias is then the level of detail.
    /// </summary>
    public static string FixVertexSamples(string vertex) => BiasedSample().Replace(vertex, "textureLod($1, $2, $3)");

    /// <summary>
    /// Some programs' fragment stage reads an attribute the vertex stage never writes. The console reads (0, 0, 0, 1) there; GL refuses
    /// to link, so the vertex stage is given the output with that value.
    /// </summary>
    public static string SupplyMissingOutputs(string vertex, string fragment)
    {
        var written = VertexOutput().Matches(vertex).Select(m => m.Groups[1].Value).ToHashSet();
        var missing = FragmentInput().Matches(fragment).Where(m => !written.Contains(m.Groups[1].Value)).ToList();
        int main = vertex.IndexOf("void main()", StringComparison.Ordinal);
        int body = main < 0 ? -1 : vertex.IndexOf('{', main);
        if (missing.Count == 0 || body < 0) return vertex;
        string declarations = "", values = "";
        foreach (Match m in missing)
        {
            string location = m.Groups[1].Value, type = m.Groups[3].Value;
            declarations += $"layout (location = {location}) {m.Groups[2].Value}out {type} supplied_attr{location};{NL}";
            values += $"{NL}    supplied_attr{location} = {type}({(type.EndsWith("vec4", StringComparison.Ordinal) ? "0, 0, 0, 1" : "0")});";
        }
        return vertex[..main] + declarations + NL + vertex[main..(body + 1)] + values + vertex[(body + 1)..];
    }

    public static string Apply(string source)
    {
        var output = new List<string>();
        bool versionSeen = false;
        foreach (string raw in source.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            string t = line.TrimStart();
            if (DroppedPrefixes.Any(p => t.StartsWith(p, StringComparison.Ordinal))) continue;
            line = line.Replace("gl_FragData[0]", "out_color0");
            line = line.Replace("output_color[0]", "out_color0");
            output.Add(line);
            if (!versionSeen && t.StartsWith("#version", StringComparison.Ordinal))
            {
                versionSeen = true;
                output.AddRange(SafeMath);
            }
        }
        string text = string.Join('\n', output);
        text = NegativeBinding().Replace(text, "binding = 15");
        text = FragmentStorageWrite().Replace(text, "");
        // NVIDIA finds fma(float, int, float) ambiguous.
        text = IntegerInFma().Replace(text, "$1.0");
        return text;
    }
}
