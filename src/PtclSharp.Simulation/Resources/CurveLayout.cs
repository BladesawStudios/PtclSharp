namespace PtclSharp.Simulation.Resources;

/// <summary>Where one game keeps the scale and colour curves inside the emitter data, for the CPU copy of the evaluation.</summary>
public sealed class CurveLayout
{
    public readonly record struct ColorTrack(int ColorTable, int AlphaTable, int ColorCount, int AlphaCount, int ColorMode, int AlphaMode,
        int ColorConst, int AlphaConst, int ColorLoop, int AlphaLoop, int ColorLoopRandom, int AlphaLoopRandom);

    public required ColorTrack Color0 { get; init; }
    public required ColorTrack Color1 { get; init; }
    public required int ScaleTable { get; init; }
    public required int ScaleKeyCount { get; init; }
    public required int ScaleLoop { get; init; }
    public required int ScaleLoopRandom { get; init; }
    public required int ColorScale { get; init; }
    public required bool ScalesColor1 { get; init; }
    /// <summary>Amplitude, period, random phase and time offset: two floats each.</summary>
    public required int WaveParams { get; init; }
    public required int WaveAlpha { get; init; }
    public required int WaveScaleX { get; init; }
    public required int WaveScaleY { get; init; }
    public required int WaveMode { get; init; }

    public static CurveLayout Botw { get; } = new()
    {
        Color0 = new(0x3c0, 0x440, 0x60, 0x64, 0x9a4, 0x9a6, 0x9a8, 0x9b4, 0x80, 0x84, 0x94, 0x98),
        Color1 = new(0x4c0, 0x540, 0x68, 0x6c, 0x9a5, 0x9a7, 0x9b8, 0x9c4, 0x88, 0x8c, 0x9c, 0xa0),
        ScaleTable = 0x600, ScaleKeyCount = 0x70, ScaleLoop = 0x90, ScaleLoopRandom = 0xa4, ColorScale = 0x3b0, ScalesColor1 = false,
        WaveParams = 0xe0, WaveAlpha = 0x9ec, WaveScaleX = 0x9ed, WaveScaleY = 0x9ee, WaveMode = 0x9ef
    };

    public static CurveLayout Totk { get; } = new()
    {
        Color0 = new(0x690, 0x710, 0x80, 0x84, 0xF44, 0xF46, 0xF48, 0xF54, 0xB0, 0xB4, 0xC4, 0xC8),
        Color1 = new(0x790, 0x810, 0x88, 0x8C, 0xF45, 0xF47, 0xF58, 0xF64, 0xB8, 0xBC, 0xCC, 0xD0),
        ScaleTable = 0x8D0, ScaleKeyCount = 0x90, ScaleLoop = 0xC0, ScaleLoopRandom = 0xD4, ColorScale = 0x680, ScalesColor1 = true,
        WaveParams = 0x110, WaveAlpha = 0xF8C, WaveScaleX = 0xF8D, WaveScaleY = 0xF8E, WaveMode = 0xF8F
    };
}
