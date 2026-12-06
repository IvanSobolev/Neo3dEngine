using static Neo3dEngine.ShaderMath;

namespace Neo3dEngine;

/// <summary>Sky: ground → horizon → zenith gradient with a sun disc.</summary>
public struct GradientSky() : IBackgroundShader
{
    public ColorF Zenith = new(0.10f, 0.25f, 0.65f);
    public ColorF Horizon = new(0.65f, 0.75f, 0.90f);
    public ColorF Ground = new(0.12f, 0.10f, 0.09f);
    /// <summary>Unit direction towards the sun.</summary>
    public Vector3 SunDirection = Normalize(new Vector3(0.6f, 0.45f, 0.35f));
    public ColorF SunColor = new(1.0f, 0.85f, 0.6f);
    /// <summary>Higher = smaller sun disc.</summary>
    public float SunSharpness = 400f;

    public readonly ColorF Background(Vector3 direction, float time)
    {
        float y = direction.Y;
        ColorF sky = y >= 0f
            ? Mix(Horizon, Zenith, Sqrt(y))
            : Mix(Horizon, Ground, Saturate(-y * 4f));

        float sun = Pow(Max(Dot(direction, SunDirection), 0f), SunSharpness);
        return sky + SunColor * sun;
    }
}
