using BntxSharp;
using PtclSharp.Assets;
using TxtgSharp;

namespace PtclSharp.Romfs;

/// <summary>Finds and decodes the textures an effect file names by GUID.</summary>
/// <remarks>
/// BotW keeps them in the file's own BNTX archive and the resident effect resource. TotK keeps each as its own file in TexToGo.
/// </remarks>
internal sealed class RomfsTextures
{
    readonly Dictionary<ulong, (string Name, BntxTexture? Pixels)> _entries = [];
    readonly List<string> _messages;
    readonly string? _texToGo;

    public RomfsTextures(PtclFile file, string? texToGo, string? bootupPack, List<string> messages)
    {
        _messages = messages;
        _texToGo = texToGo;
        if (file.ContainerFormat == PtclContainerFormat.EsetbByml)
        {
            foreach (PtclTextureReference texture in file.Textures)
                _entries[texture.Guid] = (texture.Name, null);
            return;
        }
        Add(file, overwrite: true);
        if (bootupPack is null || !File.Exists(bootupPack))
            return;
        try
        {
            byte[]? resident = SarcReader.Extract(File.ReadAllBytes(bootupPack), "Effect/GameResident.sesetlist");
            if (resident is not null)
                Add(PtclFile.ReadSesetlist(resident), overwrite: false);
        }
        catch (Exception e) { _messages.Add($"resident: {e.Message}"); }
    }

    public string NameOf(ulong guid) => _entries.TryGetValue(guid, out var entry) ? entry.Name : $"0x{guid:X}";

    public EffectTexture? Decode(ulong guid)
    {
        if (!_entries.TryGetValue(guid, out var entry) || (_texToGo is null && entry.Pixels is null))
        {
            _messages.Add($"texture {NameOf(guid)} is not in the catalog");
            return null;
        }
        try { return _texToGo is null ? FromBntx(entry.Pixels!) : FromTexToGo(entry.Name); }
        catch (Exception e)
        {
            _messages.Add($"texture {entry.Name}: {e.Message}");
            return null;
        }
    }

    void Add(PtclFile file, bool overwrite)
    {
        BotwTextureTable table = BotwTextureTable.Read(file.Vfxb);
        var pixels = new Dictionary<string, BntxTexture>(StringComparer.OrdinalIgnoreCase);
        if (!table.Archive.IsEmpty)
        {
            try
            {
                foreach (BntxTexture texture in BntxFile.Load(table.Archive.Span).Textures)
                    pixels[texture.Name] = texture;
            }
            catch (Exception e) { _messages.Add($"textures: {e.Message}"); }
        }
        foreach (BotwTextureName name in table.Names)
            if (overwrite || !_entries.ContainsKey(name.Guid))
                _entries[name.Guid] = (name.Name, pixels.GetValueOrDefault(name.Name));
    }

    EffectTexture FromTexToGo(string name)
    {
        string txtg = Path.Combine(_texToGo!, name + ".txtg"), bntx = Path.Combine(_texToGo!, name + ".bntx.zs");
        if (File.Exists(txtg) || !File.Exists(bntx))
            return FromTxtg(name, TxtgFile.FromFile(txtg));
        return FromBntx(BntxFile.Load(PtclFile.DecompressZstd(File.ReadAllBytes(bntx))).Textures[0]);
    }

    static EffectTexture FromTxtg(string name, TxtgFile texture)
    {
        if (!texture.TryGetTextureFormat(out _, out bool srgb))
            throw new NotSupportedException($"unsupported format {texture.RawFormatCode:X}");
        var (r, g, b, a) = texture.ChannelSelectors;
        return new EffectTexture(name, texture.Width, texture.Height, srgb, texture.ToRgba8(0, 0), [Selector(r), Selector(g), Selector(b), Selector(a)]);
    }

    // TXTG numbers its selectors differently from BNTX: 0 to 3 are R, G, B, A, then zero and one.
    static TextureChannel Selector(byte selector) => selector switch
    {
        0 => TextureChannel.Red,
        1 => TextureChannel.Green,
        2 => TextureChannel.Blue,
        3 => TextureChannel.Alpha,
        4 => TextureChannel.Zero,
        _ => TextureChannel.One,
    };

    static EffectTexture FromBntx(BntxTexture texture)
    {
        bool srgb = texture.Format.ToString().EndsWith("SRGB", StringComparison.Ordinal);
        TextureChannel[] channels = [.. texture.ChannelTypes.Take(4).Select(Channel)];
        return new EffectTexture(texture.Name, texture.Width, texture.Height, srgb, texture.ToRgba8(0, 0), channels);
    }

    static TextureChannel Channel(ChannelType channel) => channel switch
    {
        ChannelType.Zero => TextureChannel.Zero,
        ChannelType.One => TextureChannel.One,
        ChannelType.Green => TextureChannel.Green,
        ChannelType.Blue => TextureChannel.Blue,
        ChannelType.Alpha => TextureChannel.Alpha,
        _ => TextureChannel.Red,
    };
}
