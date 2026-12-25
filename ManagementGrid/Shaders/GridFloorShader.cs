using Neo3dEngine;
using static Neo3dEngine.ShaderMath;

namespace ManagementGrid.Shaders;

/// <summary>
/// Пол-решётка 9×9 на плоскости XZ: мировой X = «забота о людях» (0..9), Z = «забота о производстве» (0..9).
/// Пять ключевых клеток подкрашены цветом своего стиля, активная пульсирует; вдоль краёв — светящиеся
/// шкалы осей, яркость растёт с номером деления.
/// </summary>
public struct GridFloorShader() : ISurfaceShader
{
    /// <summary>Активная клетка: забота о производстве (1..9).</summary>
    public float ActiveProduction = 9f;
    /// <summary>Активная клетка: забота о людях (1..9).</summary>
    public float ActivePeople = 9f;
    public float Reflectivity = 0.18f;
    /// <summary>1 — ключевые клетки светятся по весам <c>Weight0..4</c> (страницы методов и стилей), 0 — пульсирует активная.</summary>
    public float UseWeights;
    /// <summary>Веса ключевых клеток 0..1 в порядке 1.1, 1.9, 5.5, 9.1, 9.9.</summary>
    public float Weight0, Weight1, Weight2, Weight3, Weight4;

    private static readonly ColorF Base = new(0.11f, 0.11f, 0.11f);
    private static readonly ColorF Line = new(0.42f, 0.42f, 0.42f);
    private static readonly ColorF ProductionAxis = new(1f, 0.45f, 0.1f);
    private static readonly ColorF PeopleAxis = new(0.2f, 0.85f, 1f);

    public readonly void Surface(in SurfaceInput input, ref SurfaceData surface)
    {
        float x = input.Position.X;
        float z = input.Position.Z;
        surface.Reflectivity = Reflectivity;
        surface.Roughness = 0.1f;

        bool insideX = x >= 0f && x <= 9f;
        bool insideZ = z >= 0f && z <= 9f;

        if (insideX && insideZ)
        {
            int production = (int)Floor(z) + 1;
            int people = (int)Floor(x) + 1;
            int keyIndex = KeyIndex(production, people);

            surface.Albedo = Base;
            if (keyIndex >= 0)
            {
                ColorF key = KeyColor(keyIndex);
                if (UseWeights > 0.5f)
                {
                    float weight = keyIndex switch { 0 => Weight0, 1 => Weight1, 2 => Weight2, 3 => Weight3, _ => Weight4 };
                    surface.Albedo = key * (0.35f * (0.25f + 0.75f * weight));
                    surface.Emission = key * (0.03f + 0.65f * weight * (0.85f + 0.15f * Sin(input.Time * 3f)));
                }
                else
                {
                    bool active = production == (int)ActiveProduction && people == (int)ActivePeople;
                    float glow = active ? 0.45f + 0.25f * Sin(input.Time * 3f) : 0.12f;
                    surface.Albedo = key * 0.35f;
                    surface.Emission = key * glow;
                }
            }

            // Линии сетки поверх клеток.
            float fx = Fract(x), fz = Fract(z);
            float edge = Min(Min(fx, 1f - fx), Min(fz, 1f - fz));
            if (edge < 0.035f)
            {
                surface.Albedo = Line;
                surface.Emission = Line * 0.12f;
            }
            return;
        }

        // Шкалы осей вдоль ближних краёв решётки.
        if (insideZ && x > -0.5f && x < -0.12f)
        {
            surface.Albedo = ProductionAxis * 0.3f;
            surface.Emission = ProductionAxis * AxisBrightness(z);
            return;
        }
        if (insideX && z > -0.5f && z < -0.12f)
        {
            surface.Albedo = PeopleAxis * 0.3f;
            surface.Emission = PeopleAxis * AxisBrightness(x);
            return;
        }

        surface.Albedo = new ColorF(0.015f);
        surface.Reflectivity = 0f;
    }

    /// <summary>Ступенчатая шкала 1..9 с тёмными зазорами между делениями.</summary>
    private static float AxisBrightness(float t)
    {
        float gap = Fract(t) < 0.08f ? 0.2f : 1f;
        return (0.08f + 0.5f * (Floor(t) + 1f) / 9f) * gap;
    }

    /// <summary>Индекс ключевой клетки (1.1, 1.9, 5.5, 9.1, 9.9) или -1.</summary>
    private static int KeyIndex(int production, int people)
    {
        if (production == 1 && people == 1) return 0;
        if (production == 1 && people == 9) return 1;
        if (production == 5 && people == 5) return 2;
        if (production == 9 && people == 1) return 3;
        if (production == 9 && people == 9) return 4;
        return -1;
    }

    private static ColorF KeyColor(int index) => index switch
    {
        0 => new ColorF(0.55f, 0.55f, 0.62f),
        1 => new ColorF(0.3f, 0.55f, 1f),
        2 => new ColorF(1f, 0.8f, 0.2f),
        3 => new ColorF(1f, 0.25f, 0.2f),
        _ => new ColorF(0.3f, 0.9f, 0.45f),
    };
}
