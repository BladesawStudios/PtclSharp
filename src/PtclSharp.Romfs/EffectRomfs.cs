namespace PtclSharp.Romfs;

/// <summary>Finds and opens the effect files of a BotW or TotK game dump.</summary>
public sealed class EffectRomfs(string root)
{
    static readonly string[] TotkSuffixes = [".esetb.byml.zs", ".Product.110.esetb.byml.zs", ".Nin_NX_NVN.esetb.byml.zs"];
    byte[]? _zsDictionary;

    public string Root { get; } = root;

    public bool IsTotk => Directory.Exists(Path.Combine(Root, "TexToGo"));

    public string EffectDirectory => Path.Combine(Root, "Effect");

    /// <summary>The names <see cref="Open"/> accepts.</summary>
    public string[] EffectNames()
    {
        if (!Directory.Exists(EffectDirectory))
            return [];
        string suffix = IsTotk ? ".esetb.byml.zs" : ".sesetlist";
        return Directory.GetFiles(EffectDirectory, "*" + suffix).Select(path => Path.GetFileName(path)[..^suffix.Length])
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public string EffectPath(string name)
    {
        if (!IsTotk)
            return Path.Combine(EffectDirectory, name + ".sesetlist");
        return TotkSuffixes.Select(suffix => Path.Combine(EffectDirectory, name + suffix)).FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException($"no TotK effect file for {name} in {EffectDirectory}");
    }

    public RomfsEffect Open(string name)
    {
        string path = EffectPath(name);
        if (!IsTotk)
            return new RomfsEffect(name, path, PtclFile.ReadSesetlist(File.ReadAllBytes(path)), null, Path.Combine(Root, "Pack", "Bootup.pack"));
        PtclFile file = PtclFile.ReadEsetb(File.ReadAllBytes(path), ZsDictionary());
        return new RomfsEffect(name, path, file, Path.Combine(Root, "TexToGo"), null);
    }

    // TotK compresses its effect files against zs.zsdic, which ships inside Pack/ZsDic.pack.zs.
    byte[] ZsDictionary()
    {
        if (_zsDictionary is not null)
            return _zsDictionary;
        byte[] pack = PtclFile.DecompressZstd(File.ReadAllBytes(Path.Combine(Root, "Pack", "ZsDic.pack.zs")));
        return _zsDictionary = SarcReader.Extract(pack, "zs.zsdic") ?? throw new InvalidDataException("zs.zsdic is not in ZsDic.pack.zs");
    }
}
