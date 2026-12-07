using System.Buffers.Binary;
using System.Numerics;
using PtclSharp.Layout;

namespace PtclSharp.Simulation.Resources;

/// <summary>
/// Reads TotK (nn::vfx2 15.3.1) emitters. Offsets come from the named EMTR layout in PtclSharp; the static-block fix-ups follow
/// EmitterResource::UpdateParams (0x710000BBE4) and detail::ShaderFlag::Initialize (0x710000E388). The force-field, animation and
/// plugin chunks have the same member names as BotW's, so they are read by the same code.
/// </summary>
public sealed class TotkEmitterResourceReader : IEmitterResourceReader
{
    public PtclVersion Version => PtclVersion.TotK_NintendoWareVfx2_15_3_1;

    /// <summary>The size of sysEmitterStaticUniformBlock (EmitterResource::InitializeConstantBuffer 0x710000AB94).</summary>
    public const int StaticBlockSize = 0xCA0;

    private const int TextureSlots = 6;

    public EmitterSetResource ReadSet(VfxbFile file, VfxbEmitterSet set)
    {
        var result = new EmitterSetResource { Name = set.Name };
        // The flat list is depth-first; Depth 0 entries are parents, Depth 1 entries belong to the nearest preceding parent.
        EmitterResource? parent = null;
        foreach (VfxbEmitter e in set.Emitters)
        {
            EmitterResource res = ReadEmitter(file, e);
            res.Set = result;
            if (e.Depth == 0) { result.Emitters.Add(res); parent = res; }
            else if (parent is not null) { res.Parent = parent; parent.Children.Add(res); }
        }
        return result;
    }

    private static bool B(in StructView v, string f) => v.GetByte(f) != 0;
    private static Vector3 V3(in StructView v, string f) => new(v.GetSingle(f, 0), v.GetSingle(f, 1), v.GetSingle(f, 2));

    public EmitterResource ReadEmitter(VfxbFile file, VfxbEmitter emitter)
    {
        int dataOffset = emitter.Node.DataOffset!.Value;
        byte[] copy = file.Data.AsSpan(dataOffset, file.Layout.EmitterFixedDataSize).ToArray();
        var v = new StructView(file.Layouts.Emitter, copy);

        var r = new EmitterResource { Name = emitter.Name };

        // attribute chunks first: the shader-flag words depend on which fields exist
        var chunks = new Dictionary<string, VfxbNode>();
        foreach (VfxbNode a in emitter.Node.Attributes) chunks.TryAdd(a.Kind, a);
        BotwEmitterResourceReader.ReadChunks(file, r, chunks);
        if (r.Plugin is not null) r.Plugin.Totk = true;
        r.Curves = CurveLayout.Totk;
        r.IsTotk = true;
        r.FadeInCurve = copy[0xCA9];
        r.FadeOutCurve = copy[0xCAB];

        // The load-time fix-ups come before the values are read: some of them change what the CPU sees too (the emit rate of divided shapes).
        ApplyUpdateParams(copy, chunks, file);

        // ----- emitter -----
        r.Calc = (CalcType)v.GetByte("emitter_calc_type");
        r.Follow = (FollowType)v.GetByte("velocity_coord");
        r.SortType = v.GetByte("particle_sort_mode_index");
        r.DrawPath = v.GetUInt32("draw_path");
        r.CustomActionIndex = v.GetInt32("custom_action_index");
        r.CustomShaderIndex = v.GetInt32("custom_shader_index");
        r.IsFadeEmit = B(v, "fade_emit_stop");
        r.IsAlphaFadeOut = B(v, "fade_out_curve");
        r.IsScaleFadeOut = B(v, "fade_out_scale");
        r.IsAlphaFadeIn = B(v, "fade_in_curve");
        r.IsScaleFadeIn = B(v, "fade_in_scale");
        r.FadeOutTime = v.GetInt32("fade_out_time");
        r.FadeInTime = v.GetInt32("fade_in_time");
        r.RandomSeedType = v.GetByte("seed_source");
        r.FixedSeed = v.GetUInt32("fixed_seed");
        r.IsUpdateMatrixByEmit = B(v, "update_matrix_by_emit");
        r.Trans = V3(v, "emitter_trans_xyz"); r.TransRand = V3(v, "emitter_trans_rnd");
        r.Rotate = V3(v, "emitter_rot_xyz"); r.RotateRand = V3(v, "emitter_rot_rnd");
        r.Scale = V3(v, "emitter_scale_xyz");
        r.EmitterColor0 = new Vector4(V3(v, "emitter_color0_rgb"), v.GetSingle("emitter_color0_alpha"));
        r.EmitterColor1 = new Vector4(V3(v, "emitter_color1_rgb"), v.GetSingle("emitter_color1_alpha"));

        // ----- emission -----
        r.IsOneTime = B(v, "emit_loop_mode");
        r.IsWorldGravity = B(v, "gravity_coord");
        r.IsEmitDistEnabled = B(v, "emit_dist_enable");
        r.IsWorldOrientedVelocity = B(v, "designated_direction_transform_enable");
        r.Start = (int)v.GetUInt32("emit_start_delay");
        r.EmitTiming = (int)v.GetUInt32("child_emit_timing");
        r.EmitDuration = (int)v.GetUInt32("emit_duration");
        r.Rate = v.GetSingle("emit_rate");
        r.RateRandomPercent = v.GetByte("emit_rate_random_percent");
        r.Interval = v.GetInt32("emit_interval");
        r.IntervalRandom = v.GetInt32("emit_interval_random");
        r.PosRand = v.GetSingle("emission_direction_table_offset_scale");
        r.GravityScale = v.GetSingle("gravity_scale");
        r.GravityDir = V3(v, "gravity_xyz");
        r.EmitDistUnit = v.GetSingle("emit_dist_unit");
        r.EmitDistMin = v.GetSingle("emit_dist_min");
        r.EmitDistMax = v.GetSingle("emit_dist_max");
        r.EmitDistMargin = v.GetSingle("emit_dist_margin");
        r.EmitDistParticleMax = v.GetInt32("emit_dist_particle_max");

        // ----- volume -----
        r.Volume = (VolumeType)v.GetByte("shape_type");
        r.SweepStartRandom = B(v, "shape_angle_mode");
        r.ArcType = v.GetByte("shape_rot_mode");
        r.SweepLongitude = v.GetSingle("shape_angle_b");
        r.SweepLatitude = v.GetSingle("shape_angle_c");
        r.SweepStart = v.GetSingle("shape_angle_d");
        r.SurfacePosRand = BinaryPrimitives.ReadSingleLittleEndian(copy.AsSpan(0xDA4));
        r.CaliberRatio = v.GetSingle("shape_fill_ratio");
        r.LineCenter = v.GetSingle("line_center_bias");
        r.LineLength = v.GetSingle("line_length");
        r.VolumeRadius = V3(v, "shape_radius_xyz");
        r.VolumeFormScale = V3(v, "emitter_volume_scale_xyz");
        r.PrimEmit = (PrimEmitType)Math.Clamp(v.GetInt32("primitive_dist_mode"), 0, 2);
        r.NumDivideCircle = v.GetInt32("shape_divisions");
        r.NumDivideCircleRandom = (int)v.GetUInt32("circle_division_random_reduction_percent");
        r.NumDivideLine = (int)v.GetUInt32("line_division_count");
        r.NumDivideLineRandom = (int)v.GetUInt32("line_division_reduction_percent");
        r.VolumeTblIndex = v.GetByte("sphere_direction_table_index");
        r.VolumeTblIndex64 = v.GetByte("sphere64_division_count");
        r.LatitudeDir = v.GetByte("shape_rot_variant");
        r.VolumePrimitiveId = v.GetUInt64("mesh_primitive_idx");

        // ----- velocity -----
        r.AllDirection = v.GetSingle("all_directional_speed");
        r.DesignatedDirScale = v.GetSingle("designated_direction_speed");
        r.DesignatedDir = V3(v, "designated_direction_xyz");
        r.DiffusionDirAngle = v.GetSingle("emission_direction_spread_degrees");
        r.XzDiffusion = v.GetSingle("emission_tangent_amount");
        r.Diffusion = new Vector3(v.GetSingle("emission_direction_random_x"), v.GetSingle("emission_direction_random_y"), v.GetSingle("emission_direction_random_z"));
        r.VelRandomPercent = v.GetSingle("initial_speed_random_percent");
        r.EmVelInherit = v.GetSingle("emitter_motion_inherit_scale");

        // ----- particle -----
        r.Life = (int)v.GetUInt32("particle_lifespan");
        r.LifeRandomPercent = v.GetByte("particle_lifespan_random_percent");
        r.IsLifeInfinity = B(v, "emit_infinite_flag");
        r.DynamicsRand = v.GetSingle("particle_attribute_w_random_amplitude");
        r.PtclScale = V3(v, "particle_scale_xyz");
        r.PtclScaleRandom = V3(v, "particle_scale_rnd");
        r.RotInit = V3(v, "rotation_initial_xyz");
        r.RotInitRand = V3(v, "rotation_initial_random_xyz");
        r.RotAdd = V3(v, "rotation_add_xyz");
        r.RotAddRand = V3(v, "rotation_add_random_xyz");
        r.RotRegist = v.GetSingle("rotation_add_attenuation");
        r.RotRevRandX = B(v, "rotation_random_sign_x_enable");
        r.RotRevRandY = B(v, "rotation_random_sign_y_enable");
        r.RotRevRandZ = B(v, "rotation_random_sign_z_enable");
        r.AirRegist = v.GetSingle("velocity_attenuation_per_frame");

        // ----- inherit -----
        r.InheritVelocity = B(v, "inherit_parent_velocity"); r.InheritScale = B(v, "inherit_parent_scale");
        r.InheritRotate = B(v, "inherit_parent_rotation");
        r.InheritColor0 = B(v, "inherit_parent_color0_rgb"); r.InheritColor1 = B(v, "inherit_parent_color1_rgb");
        r.InheritAlpha0 = B(v, "inherit_parent_alpha0"); r.InheritAlpha1 = B(v, "inherit_parent_alpha1");
        r.InheritAlpha0EachFrame = B(v, "inherit_parent_alpha0_each_frame"); r.InheritAlpha1EachFrame = B(v, "inherit_parent_alpha1_each_frame");
        r.EnableEmitterParticle = B(v, "inherit_enable_emitter_particle");
        r.ChildPreDraw = B(v, "child_pre_draw");
        r.InheritVelocityRate = v.GetSingle("inherit_parent_velocity_rate");
        r.InheritScaleRate = v.GetSingle("inherit_parent_scale_rate");

        // ----- shading / render -----
        r.ShaderIndex = v.GetInt32("shader_idx_normal");
        r.ShaderIndexPass1 = v.GetInt32("shader_idx_pass1");
        r.ShaderIndexPass2 = v.GetInt32("shader_idx_pass2");
        r.ComputeShader0 = v.GetInt32("compute_shader0");
        r.ComputeShader1 = v.GetInt32("compute_shader1");
        r.ComputeShader2 = v.GetInt32("compute_shader2");
        r.G3dPrimitiveId = v.GetUInt64("g3d_primitive_idx");
        // Rendercontext::Initialize (0x710001C148): 0xDE9 enables the depth test, 0xDEA is nn::gfx's comparison function and 0xDEB enables
        // depth writes.
        r.Render = new RenderState
        {
            BlendEnable = B(v, "blend_target_enable"), DepthTest = copy[0xDE9] != 0, DepthWrite = copy[0xDEB] != 0,
            DepthFunc = copy[0xDEA], BlendMode = v.GetByte("blend_mode_index"), CullMode = v.GetByte("cull_mode_index")
        };
        r.Textures = new TextureSlot[TextureSlots];
        for (int i = 0; i < TextureSlots; i++)
        {
            // The 0x10 bytes after each id are read by the game's texture resolver, not by nn::vfx2; wrap and filter are taken to sit where BotW keeps them.
            int at = 0xF98 + (i * 0x18);
            r.Textures[i] = new TextureSlot { Guid = BinaryPrimitives.ReadUInt64LittleEndian(copy.AsSpan(at)), WrapU = copy[at + 8], WrapV = copy[at + 9], Filter = copy[at + 10] };
        }

        foreach (var track in r.EmitterAnims)
            if (track is { Enabled: true }) r.IsUseEmitterAnim = true;
        r.IsEmitterSrtAnim = (r.EmitterAnims[(int)EmitterAnimType.Scale]?.Enabled ?? false)
            || (r.EmitterAnims[(int)EmitterAnimType.Rotate]?.Enabled ?? false)
            || (r.EmitterAnims[(int)EmitterAnimType.Translate]?.Enabled ?? false);

        r.StaticBlock = copy.AsSpan(0, StaticBlockSize).ToArray();
        r.FullData = copy;
        return r;
    }

    // ------------------------------------------------------------------ static block (UpdateParams, ShaderFlag::Initialize)

    private static void SetF(byte[] d, int at, float value) => BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(at), value);
    private static float GetF(byte[] d, int at) => BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(at));
    private static int GetI(byte[] d, int at) => BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(at));
    private static void Copy4(byte[] d, int to, int from) => d.AsSpan(from, 4).CopyTo(d.AsSpan(to));

    private static void ApplyUpdateParams(byte[] d, Dictionary<string, VfxbNode> chunks, VfxbFile file)
    {
        // constant colours when the mode byte says "constant"
        if (d[0xF44] == 0) { Copy4(d, 0x690, 0xF48); Copy4(d, 0x694, 0xF4C); Copy4(d, 0x698, 0xF50); }
        if (d[0xF46] == 0) Copy4(d, 0x710, 0xF54);
        if (d[0xF45] == 0) { Copy4(d, 0x790, 0xF58); Copy4(d, 0x794, 0xF5C); Copy4(d, 0x798, 0xF60); }
        if (d[0xF47] == 0) Copy4(d, 0x810, 0xF64);

        // the six per-texture uniform blocks: switched-off scroll, scale and rotation are neutralised, and the UV domain scale is written
        for (int slot = 0; slot < TextureSlots; slot++)
        {
            int block = 0x4A0 + (slot * 0x50), mode = 0x1028 + (slot * 0x10);
            if (d[mode + 1] == 0) for (int k = 0; k < 6; k++) SetF(d, block + (k * 4), 0f);
            if (d[mode + 2] == 0) for (int k = 0; k < 3; k++) SetF(d, block + 0x30 + (k * 4), 0f);
            if (d[mode + 3] == 0)
            {
                SetF(d, block + 0x18, 0f); SetF(d, block + 0x1C, 0f); SetF(d, block + 0x20, 1f); SetF(d, block + 0x24, 1f);
                SetF(d, block + 0x28, 0f); SetF(d, block + 0x2C, 0f);
            }
            if (d[mode + 4] < 4) { SetF(d, block + 0x40, d[mode + 4] < 2 ? 1f : 2f); SetF(d, block + 0x44, (d[mode + 4] & 1) != 0 ? 2f : 1f); }
        }

        // switched-off rotation axes
        for (int axis = 0; axis < 3; axis++)
        {
            if (d[0xE00 + axis] != 0) continue;
            foreach (int row in new[] { 0xC10, 0xC20, 0xC30, 0xC40, 0xC60, 0xC80, 0xC90 }) SetF(d, row + (axis * 4), 0f);
            SetF(d, 0xC70 + (axis * 4), 1f);   // the wave period
        }

        // ten key tables: keys past the count repeat the last one, with the index added to the time
        for (int track = 0; track < 10; track++)
        {
            int n = GetI(d, 0x80 + (track * 4));
            int table = track < 4 ? 0x690 + (track * 0x80) : 0x8D0 + ((track - 4) * 0x80);
            if (n < 1 || n > 7) continue;
            for (int k = n; k < 8; k++)
            {
                d.AsSpan(table + ((n - 1) * 16), 16).CopyTo(d.AsSpan(table + (k * 16)));
                SetF(d, table + (k * 16) + 12, GetF(d, table + (k * 16) + 12) + k);
            }
        }

        // loop periods and random-phase switches
        for (int i = 0; i < 5; i++)
        {
            float period = i < 4 ? BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(0xE34 + (i * 2))) : GetI(d, 0xE3C);
            SetF(d, 0xB0 + (i * 4), d[0xE28 + i] != 0 ? period : 0f);
            SetF(d, 0xC4 + (i * 4), d[0xE2D + i] != 0 ? 1f : 0f);
        }

        // emission rate of equally divided shapes
        byte shape = d[0xD90];
        if (shape > 0xF || ((1 << shape) & 0xA064) == 0) BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(0xDCC), -1);
        if (GetI(d, 0xDCC) == 0)
        {
            float[] sphere32 = [2, 3, 4, 6, 8, 12, 20, 32];
            switch (shape)
            {
                case 2: case 0xD: SetF(d, 0xD58, 1f); break;
                case 5: SetF(d, 0xD58, sphere32[Math.Min((int)d[0xD93], 7)]); break;
                case 6: SetF(d, 0xD58, d[0xD94]); break;
            }
        }

        ShaderFlags(d, chunks);
        if (chunks.TryGetValue("FCSF", out VfxbNode? fcsf))
            file.Data.AsSpan(fcsf.DataOffset!.Value, 4).CopyTo(d.AsSpan(0x7C));
    }

    private static void ShaderFlags(byte[] d, Dictionary<string, VfxbNode> chunks)
    {
        uint w0 = 0, w1 = 0, w2 = 0;
        if (d[0xD49] != 0) w0 |= 8;
        if (d[0xF8F] < 0x10) w0 |= 1;
        if (d[0xF8F] >> 4 == 1) w0 |= 2;
        if (d[0xF8F] >> 4 == 2) w0 |= 4;

        // rotation waveforms, three bits an axis
        for (int axis = 0; axis < 3; axis++)
        {
            byte wave = d[0xE49 + axis];
            if (wave < 0x10) w2 |= 0x1000u << (axis * 3);
            if (wave >> 4 == 2) w2 |= 0x2000u << (axis * 3);
            if (wave >> 4 == 4) w2 |= 0x4000u << (axis * 3);
        }

        // texture slots: modes 1..4 are bits of word 0 (four a slot), mode 6 a bit of word 1
        for (int slot = 0; slot < TextureSlots; slot++)
        {
            byte mode = d[0x1028 + (slot * 0x10)];
            if (mode is >= 1 and <= 3) w0 |= 0x10u << ((slot * 4) + mode - 1);
            if (mode == 6) w1 |= 0x200000u << slot;
            if (mode != 4) continue;
            int pattern = 0x140 + (slot * 0x90);
            float count = GetF(d, pattern + 8);
            for (int i = 0; i < count && i < 32; i++) BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(pattern + 0x10 + (i * 4)), i);
            SetF(d, pattern, count);
            w0 |= 0x80u << (slot * 4);
        }

        if (d[0xDFD] != 0) w0 |= 0x10000000;
        if (d[0xDFE] != 0) w0 |= 0x20000000;
        if (d[0xDFF] != 0) w0 |= 0x40000000;
        for (int slot = 0; slot < TextureSlots; slot++)
        {
            if (d[0x102D + (slot * 0x10)] != 0) w1 |= 1u << (slot * 2);
            if (d[0x102E + (slot * 0x10)] != 0) w1 |= 2u << (slot * 2);
            if (d[0x102F + (slot * 0x10)] != 0) w1 |= 0x1000u << slot;
        }

        if (d[0xE03] != 0) w1 |= 0x40000;
        if (d[0xDFC] == 1) w1 |= 0x100000;
        if (d[0xDFC] == 0) w1 |= 0x80000;
        if (d[0xE04] != 0) w2 |= 1;
        (string Chunk, uint Bit)[] fields = [("FRND", 2), ("FRN1", 0x100), ("FPAD", 4), ("FMAG", 8), ("FCOV", 0x10), ("FSPN", 0x20), ("FCOL", 0x40), ("FCLN", 0x80)];
        foreach (var (chunk, bit) in fields)
            if (chunks.ContainsKey(chunk)) w2 |= bit;
        if (d[0xCA3] < 3) w2 |= new uint[] { 0x200, 0x800, 0x400 }[d[0xCA3]];

        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(0x70), w0);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(0x74), w1);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(0x78), w2);
    }
}
