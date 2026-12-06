namespace Neo3dEngine;

/// <summary>
/// A surface shader bound to an object. Create with <see cref="From{T}"/>:
/// <c>obj.Material = Material.From(new ChessShader());</c>
/// </summary>
public abstract class Material
{
    internal abstract void Evaluate(in SurfaceInput input, ref SurfaceData surface);

    public static Material<T> From<T>(T shader) where T : struct, ISurfaceShader => new(shader);
}

/// <summary>
/// Typed material. Generic over the shader struct, so the shader call is devirtualized and inlined.
/// Change parameters through <see cref="Shader"/> (e.g. <c>material.Shader.Color = ...</c>) from <c>Update</c>.
/// </summary>
public sealed class Material<T>(T shader) : Material where T : struct, ISurfaceShader
{
    public T Shader = shader;

    internal override void Evaluate(in SurfaceInput input, ref SurfaceData surface)
        => Shader.Surface(in input, ref surface);
}

/// <summary>
/// A lighting shader bound to a scene. Create with <see cref="From{T}"/>:
/// <c>Lighting = LightingModel.From(new LambertLighting());</c>
/// </summary>
public abstract class LightingModel
{
    internal abstract ColorF Ambient(in SurfaceData surface);
    internal abstract ColorF Direct(in SurfaceData surface, in LightSample light);

    public static LightingModel<T> From<T>(T shader) where T : struct, ILightingShader => new(shader);
}

public sealed class LightingModel<T>(T shader) : LightingModel where T : struct, ILightingShader
{
    public T Shader = shader;

    internal override ColorF Ambient(in SurfaceData surface) => Shader.Ambient(in surface);

    internal override ColorF Direct(in SurfaceData surface, in LightSample light)
        => Shader.Direct(in surface, in light);
}
