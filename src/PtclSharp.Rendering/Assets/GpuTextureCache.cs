using PtclSharp.Assets;
using PtclSharp.Rendering.Imaging;
using Silk.NET.OpenGL;

namespace PtclSharp.Rendering.Assets;

/// <summary>The GL textures of one effect source; a missing image draws white.</summary>
internal sealed unsafe class GpuTextureCache(GL gl, ProceduralTextures fallbacks, IEffectSource source) : IDisposable
{
    readonly Dictionary<ulong, uint> _uploaded = [];

    public uint Get(ulong guid)
    {
        if (guid == ulong.MaxValue)
            return fallbacks.White;
        if (_uploaded.TryGetValue(guid, out uint known))
            return known;
        return _uploaded[guid] = source.Texture(guid) is { } texture ? Upload(texture) : fallbacks.White;
    }

    uint Upload(EffectTexture texture)
    {
        if (EffectDebug.DumpTextureDirectory is { } directory)
        {
            Directory.CreateDirectory(directory);
            PngWriter.Write(Path.Combine(directory, texture.Name + ".png"), texture.Rgba, texture.Width, texture.Height);
            Console.WriteLine($"tex {texture.Name} {texture.Width}x{texture.Height} srgb={texture.Srgb} ch={string.Join(',', texture.Channels)}");
        }
        uint handle = gl.GenTexture();
        gl.ActiveTexture(TextureUnit.Texture15); // uploads must not disturb the units a draw has set up
        gl.BindTexture(TextureTarget.Texture2D, handle);
        fixed (byte* p = texture.Rgba)
            gl.TexImage2D(TextureTarget.Texture2D, 0, texture.Srgb ? InternalFormat.Srgb8Alpha8 : InternalFormat.Rgba8, (uint)texture.Width, (uint)texture.Height, 0,
                PixelFormat.Rgba, PixelType.UnsignedByte, p);
        gl.GenerateMipmap(TextureTarget.Texture2D);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureSwizzleR, (int)Swizzle(texture.Channels[0]));
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureSwizzleG, (int)Swizzle(texture.Channels[1]));
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureSwizzleB, (int)Swizzle(texture.Channels[2]));
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureSwizzleA, (int)Swizzle(texture.Channels[3]));
        return handle;
    }

    static GLEnum Swizzle(TextureChannel channel) => channel switch
    {
        TextureChannel.Red => GLEnum.Red,
        TextureChannel.Green => GLEnum.Green,
        TextureChannel.Blue => GLEnum.Blue,
        TextureChannel.Alpha => GLEnum.Alpha,
        TextureChannel.One => GLEnum.One,
        _ => GLEnum.Zero,
    };

    public void Dispose()
    {
        foreach (uint handle in _uploaded.Values)
            if (handle != fallbacks.White)
                gl.DeleteTexture(handle);
        _uploaded.Clear();
    }
}
