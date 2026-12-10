using Neo3dEngine;
using static Neo3dEngine.ShaderMath;

namespace SampleGame.Shaders;

/// <summary>Night sky: dark gradient with procedural twinkling stars (background / miss shader).</summary>
public struct StarfieldSky() : IBackgroundShader
{
    public ColorF Top = new(0.01f, 0.01f, 0.05f);
    public ColorF Horizon = new(0.06f, 0.04f, 0.14f);
    public float Density = 60f;
    /// <summary>Fraction of sky cells that hold a star.</summary>
    public float StarAmount = 0.02f;

    public readonly ColorF Background(Vector3 direction, float time)
    {
        ColorF sky = Mix(Horizon, Top, Saturate(direction.Y * 1.5f));

        // One star candidate per cell of a grid over the direction.
        Vector3 cell = new Vector3(Floor(direction.X * Density), Floor(direction.Y * Density), Floor(direction.Z * Density));
        uint h = Hash(FloatBits(cell.X) ^ Hash(FloatBits(cell.Y) ^ Hash(FloatBits(cell.Z))));
        float pick = (h >> 8) * (1f / 16777216f);
        if (pick < StarAmount)
        {
            float twinkle = 0.6f + 0.4f * Sin(time * (2f + pick * 300f) + pick * 1000f);
            sky += new ColorF(0.9f, 0.9f, 1f) * twinkle;
        }
        return sky;
    }
}
