using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Neo3dEngine;

/// <summary>
/// A lighting shader bound to a scene. Create with <see cref="From{T}"/>:
/// <c>Lighting = LightingModel.From(new LambertLighting());</c>
/// </summary>
public abstract class LightingModel : ShaderBinding
{
    internal abstract ColorF Ambient(in SurfaceData surface);
    internal abstract ColorF Direct(in SurfaceData surface, in LightSample light);

    public static LightingModel<T> From<T>(T shader) where T : unmanaged, ILightingShader => new(shader);
}

public sealed class LightingModel<T>(T shader) : LightingModel where T : unmanaged, ILightingShader
{
    public T Shader = shader;

    public override Type ShaderType => typeof(T);
    public override int ParameterSize => Unsafe.SizeOf<T>();
    public override void WriteParameters(Span<byte> destination) => Write(destination, in Shader);

    internal override ColorF Ambient(in SurfaceData surface) => Shader.Ambient(in surface);

    internal override ColorF Direct(in SurfaceData surface, in LightSample light)
        => Shader.Direct(in surface, in light);
}
