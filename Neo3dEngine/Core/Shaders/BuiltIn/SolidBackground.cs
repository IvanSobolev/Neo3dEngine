using static Neo3dEngine.ShaderMath;

namespace Neo3dEngine;

/// <summary>Single-color background. The default is black.</summary>
public struct SolidBackground(ColorF color) : IBackgroundShader
{
    public ColorF Color = color;

    public readonly ColorF Background(Vector3 direction, float time) => Color;
}
