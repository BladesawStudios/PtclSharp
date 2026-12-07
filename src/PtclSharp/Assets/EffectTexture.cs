namespace PtclSharp.Assets;

/// <summary>Where a sampled channel takes its value from.</summary>
public enum TextureChannel
{
    Zero,
    One,
    Red,
    Green,
    Blue,
    Alpha,
}

/// <summary>The top level of an effect texture as RGBA8, with the channel mapping the game samples it through.</summary>
public sealed record EffectTexture(string Name, int Width, int Height, bool Srgb, byte[] Rgba, IReadOnlyList<TextureChannel> Channels);
