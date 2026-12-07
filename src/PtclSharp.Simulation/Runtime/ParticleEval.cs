using System.Buffers.Binary;
using System.Numerics;
using PtclSharp.Simulation.Resources;

namespace PtclSharp.Simulation.Runtime;

/// <summary>
/// CPU evaluation of the per-particle scale, colour and rotation curves (EmitterCalculator::CalculateParticleScaleVecFromTime and
/// friends). The GPU does the same in the vertex shader; the CPU copy exists for child-emitter inheritance and for tools.
/// Reads the emitter's static block (BotW layout offsets live in the BotW reader; this class uses the block, which is shared in shape).
/// </summary>
public static class ParticleEval
{
    private static float F(byte[] b, int at) => BinaryPrimitives.ReadSingleLittleEndian(b.AsSpan(at));
    private static int I(byte[] b, int at) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(at));

    private static Vector3 Key8(byte[] b, int table, int keyCount, float random, float time, float loopRate, float isLoopRandom, float life)
    {
        if (keyCount <= 0) return Vector3.One;
        keyCount = Math.Min(keyCount, 8);
        Vector4 K(int i) => new(F(b, table + (i * 16)), F(b, table + (i * 16) + 4), F(b, table + (i * 16) + 8), F(b, table + (i * 16) + 12));
        if (keyCount == 1) { var k = K(0); return new Vector3(k.X, k.Y, k.Z); }
        float local;
        if (loopRate > 0) { local = time + (isLoopRandom * random * loopRate); local = (local % loopRate) / loopRate; }
        else local = time / life;
        Vector4 last = K(keyCount - 1), first = K(0);
        if (last.W <= local) return new Vector3(last.X, last.Y, last.Z);
        if (local < first.W) return new Vector3(first.X, first.Y, first.Z);
        for (int i = 0; i < keyCount - 1; i++)
        {
            Vector4 a = K(i), c = K(i + 1);
            if (a.W <= local && local < c.W)
            {
                Vector3 va = new(a.X, a.Y, a.Z), vc = new(c.X, c.Y, c.Z);
                return va + ((vc - va) * ((local - a.W) / (c.W - a.W)));
            }
        }
        return Vector3.Zero;
    }

    private static float Wave(CurveLayout o, byte[] b, float time, int axis, Vector4 random)
    {
        int type = b[o.WaveMode] >> 4;
        int w = o.WaveParams + (axis * 4);
        float amp = F(b, w), cycle = F(b, w + 8), phRnd = F(b, w + 0x10), phInit = F(b, w + 0x18);
        float t = ((time + phInit) / cycle) + (phRnd * random.X);
        float Fract(float x) => x - MathF.Floor(x);
        return type switch
        {
            0 => 1f - (((MathF.Cos(t * MathF.PI * 2f) + 1f) * 0.5f) * amp),
            1 => MathF.Abs(1f - (Fract(t) * amp)),
            2 => MathF.Abs(1f - ((1f - (0.5f <= Fract(t) ? 1f : 0f)) * amp)),
            _ => 1f
        };
    }

    public static Vector3 Scale(EmitterResource r, Vector3 initial, Vector4 random, float life, float time)
    {
        byte[] b = r.FullData;
        CurveLayout o = r.Curves;
        if (b.Length < o.WaveMode) return initial;
        int keys = Math.Clamp(I(b, o.ScaleKeyCount), 0, 8);
        Vector3 s = initial;
        if (keys > 1)
        {
            float loopRate = F(b, o.ScaleLoop);
            s *= Key8(b, o.ScaleTable, keys, random.X, time, loopRate, F(b, o.ScaleLoopRandom), life);
        }
        else
        {
            var k = new Vector3(F(b, o.ScaleTable), F(b, o.ScaleTable + 4), F(b, o.ScaleTable + 8));
            s *= k;
        }
        if (b[o.WaveScaleX] != 0)
        {
            float fx = Wave(o, b, time, 0, random);
            float fy = b[o.WaveScaleY] != 0 ? Wave(o, b, time, 1, random) : fx;
            s.X *= fx; s.Y *= fy;
        }
        return s;
    }

    private static Vector4 Color(EmitterResource r, in CurveLayout.ColorTrack t, Vector4 random, Vector4 emitterColor, Vector3 emitterAnimColor,
        float emitterAnimAlpha, float life, float time, bool useColorScale)
    {
        byte[] b = r.FullData;
        CurveLayout o = r.Curves;
        Vector4 c = new(F(b, t.ColorConst), F(b, t.ColorConst + 4), F(b, t.ColorConst + 8), F(b, t.AlphaConst));
        int cKeys = Math.Clamp(I(b, t.ColorCount), 0, 8), aKeys = Math.Clamp(I(b, t.AlphaCount), 0, 8);
        if (b[t.ColorMode] == 2 && cKeys > 0)
        {
            int idx = Math.Min((int)(random.X * cKeys), cKeys - 1);
            c.X = F(b, t.ColorTable + (idx * 16)); c.Y = F(b, t.ColorTable + (idx * 16) + 4); c.Z = F(b, t.ColorTable + (idx * 16) + 8);
        }
        else if (b[t.ColorMode] == 1 && cKeys > 0)
        {
            Vector3 v = Key8(b, t.ColorTable, cKeys, random.X, time, F(b, t.ColorLoop), F(b, t.ColorLoopRandom), life);
            c.X = v.X; c.Y = v.Y; c.Z = v.Z;
        }
        if (b[t.AlphaMode] == 1 && aKeys > 0)
            c.W = Key8(b, t.AlphaTable, aKeys, random.X, time, F(b, t.AlphaLoop), F(b, t.AlphaLoopRandom), life).X;
        float colorScale = useColorScale ? F(b, o.ColorScale) : 1f;
        c.X *= emitterColor.X * emitterAnimColor.X * colorScale;
        c.Y *= emitterColor.Y * emitterAnimColor.Y * colorScale;
        c.Z *= emitterColor.Z * emitterAnimColor.Z * colorScale;
        c.W *= emitterColor.W * emitterAnimAlpha;
        if (b[o.WaveAlpha] != 0) c.W = Math.Clamp(c.W * Wave(o, b, time, 0, random), 0, 1);
        return c;
    }

    public static Vector4 Color0(EmitterResource r, Vector4 random, Vector4 emitterColor, Vector3 emitterAnimColor, float emitterAnimAlpha, float life, float time)
        => Color(r, r.Curves.Color0, random, emitterColor, emitterAnimColor, emitterAnimAlpha, life, time, true);

    /// <summary>Colour 1 without the colour scale, except in TotK, whose evaluator scales both.</summary>
    public static Vector4 Color1(EmitterResource r, Vector4 random, Vector4 emitterColor, Vector3 emitterAnimColor, float emitterAnimAlpha, float life, float time)
        => Color(r, r.Curves.Color1, random, emitterColor, emitterAnimColor, emitterAnimAlpha, life, time, r.Curves.ScalesColor1);

    /// <summary>CalculateRotationMatrix (the Euler angles; the matrix itself is built where it is used).</summary>
    public static Vector3 Rotation(EmitterResource r, Vector3 initial, Vector4 random, float time)
    {
        Vector3 rAdd = r.RotAdd, rAddRand = r.RotAddRand;
        float pr = random.X, pg = random.Y, pb = random.Z;
        float tx = (pr + pg) / 2, ty = (pg + pb) / 2, tz = (pb + pr) / 2;
        float vx = rAdd.X + (tx * rAddRand.X), vy = rAdd.Y + (ty * rAddRand.Y), vz = rAdd.Z + (tz * rAddRand.Z);
        float ix = initial.X, iy = initial.Y, iz = initial.Z;
        if (r.RotRevRandX && pg >= 0.5f) { vx = -vx; ix = -ix; }
        if (r.RotRevRandY && pb >= 0.5f) { vy = -vy; iy = -iy; }
        if (r.RotRevRandZ && pr >= 0.5f) { vz = -vz; iz = -iz; }
        float rotX = ix + (pr * r.RotInitRand.X), rotY = iy + (pg * r.RotInitRand.Y), rotZ = iz + (pb * r.RotInitRand.Z);
        float regist = r.RotRegist;
        float rotTime = regist == 1f ? time : (1f - MathF.Pow(regist, time)) / (1f - regist);
        return new Vector3((vx * rotTime) + rotX, (vy * rotTime) + rotY, (vz * rotTime) + rotZ);
    }
}
