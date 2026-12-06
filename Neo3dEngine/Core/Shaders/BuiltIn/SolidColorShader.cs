namespace Neo3dEngine;

public struct SolidColorShader(ColorF color) : ISurfaceShader
{
    public ColorF Color = color;

    public readonly void Surface(in SurfaceInput input, ref SurfaceData surface)
    {
        surface.Albedo = Color;
    }
}
