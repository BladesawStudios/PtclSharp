using System.Numerics;

namespace PtclSharp.Rendering.Drawing;

/// <summary>
/// The view uniform block (<c>sysViewUniformBlock</c>) the particle shaders read: view, projection, view-projection and billboard matrices stored as
/// column-vector rows, the eye, the depth constants and the viewport.
/// </summary>
internal static class ViewBlock
{
    /// <summary>Distance a scene with no depth is treated as being at, so the soft fade never touches a particle.</summary>
    const float NoSceneDepth = 1000f;

    public const int Rows = 32;

    /// <summary>Fills the block for <paramref name="view"/>; <paramref name="eye"/> and <paramref name="billboard"/> are what the area loop plugin needs too.</summary>
    public static Vector4[] Build(in ParticleView view, out Vector3 eye, out Matrix4x4 billboard)
    {
        Matrix4x4 viewProjection = view.View * view.Projection;
        Matrix4x4.Invert(view.View, out Matrix4x4 world);
        eye = world.Translation;
        billboard = world;
        billboard.Translation = Vector3.Zero;

        var block = new Vector4[Rows];
        StoreRows(block, 0, view.View);
        StoreRows(block, 4, view.Projection);
        StoreRows(block, 8, viewProjection);
        StoreRows(block, 12, billboard);
        block[16] = new Vector4(-new Vector3(world.M31, world.M32, world.M33), 0f);
        block[17] = new Vector4(eye, 0f);

        // Row 18: w converts a depth value to inverse view distance (1 / (depth * w - y) is a fragment's distance, which is how the shaders read it), z turns
        // the scene minus fragment distance into a difference, and x offsets the scene distance, which is the texel times w when there is a scene.
        float inverseNear = 1f / view.Near, inverseFar = 1f / view.Far;
        block[18] = new Vector4(view.SceneLinearDepth != 0 ? 0f : NoSceneDepth, -inverseNear, -1f, -(inverseNear - inverseFar));
        block[19] = new Vector4(view.Width, view.Height, 1f / view.Width, 1f / view.Height);
        return block;
    }

    /// <summary>
    /// TotK's block (<c>NnVfx2ViewParam</c>, 0x250 bytes), as TotK 1.2.1 fills it (0x7100a49618): view, projection, view-projection, the inverses
    /// of view and projection, one matrix at rows 20-23 that is not decoded (left zero), the billboard matrix, the camera's back axis, the eye,
    /// and (near, far, near*far, far-near). The rows after that are system values no decoded shader reads yet.
    /// </summary>
    public static Vector4[] BuildTotk(in ParticleView view)
    {
        Matrix4x4.Invert(view.View, out Matrix4x4 world);
        Matrix4x4.Invert(view.Projection, out Matrix4x4 inverseProjection);
        Matrix4x4 billboard = world;
        billboard.Translation = Vector3.Zero;

        var block = new Vector4[37];
        StoreRows(block, 0, view.View);
        StoreRows(block, 4, view.Projection);
        StoreRows(block, 8, view.View * view.Projection);
        StoreRows(block, 12, world);
        StoreRows(block, 16, inverseProjection);
        StoreRows(block, 24, billboard);
        block[28] = new Vector4(world.M31, world.M32, world.M33, 0f);
        block[29] = new Vector4(world.Translation, 0f);
        block[30] = new Vector4(view.Near, view.Far, view.Near * view.Far, view.Far - view.Near);
        return block;
    }

    /// <summary>The scale a scene-distance texel is multiplied by in the shaders (row 18, w).</summary>
    public static float DepthScale(in ParticleView view) => -((1f / view.Near) - (1f / view.Far));

    // Row j of a column-vector 4x4 is column j of the engine's row-vector matrix.
    static void StoreRows(Span<Vector4> rows, int at, in Matrix4x4 m)
    {
        rows[at] = new Vector4(m.M11, m.M21, m.M31, m.M41);
        rows[at + 1] = new Vector4(m.M12, m.M22, m.M32, m.M42);
        rows[at + 2] = new Vector4(m.M13, m.M23, m.M33, m.M43);
        rows[at + 3] = new Vector4(m.M14, m.M24, m.M34, m.M44);
    }
}
