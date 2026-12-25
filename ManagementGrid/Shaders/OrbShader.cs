using Neo3dEngine;
using static Neo3dEngine.ShaderMath;

namespace ManagementGrid.Shaders;

/// <summary>Шар-фигура (сотрудник или руководитель): цвет, пульсирующее свечение, блеск.</summary>
public struct OrbShader() : ISurfaceShader
{
    public ColorF Color = new(0.6f, 0.8f, 1f);
    /// <summary>Сила свечения (0 = не светится).</summary>
    public float Glow;
    /// <summary>Сдвиг фазы пульсации, чтобы шары светились не синхронно.</summary>
    public float Phase;
    public float Reflectivity = 0.1f;
    public float Metallic;

    public readonly void Surface(in SurfaceInput input, ref SurfaceData surface)
    {
        surface.Albedo = Color;
        surface.Emission = Color * (Glow * (0.75f + 0.25f * Sin(input.Time * 2.2f + Phase)));
        surface.Reflectivity = Reflectivity;
        surface.Metallic = Metallic;
        surface.Roughness = 0.15f;
    }
}
