using System.Numerics;

namespace PtclSharp.Rendering.Lighting;

/// <summary>
/// What TotK's <c>SceneShadingInfo</c> holds of the sky: the light from straight up and down (vec4 7 and 8), and from above and below
/// the horizon behind the camera (vec4 11 and 12).
/// </summary>
public readonly record struct SkyLightColors(Vector3 Zenith, Vector3 Nadir, Vector3 Above, Vector3 Below);
