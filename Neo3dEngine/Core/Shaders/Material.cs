using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Neo3dEngine;

/// <summary>
/// A surface shader bound to an object. Create with <see cref="From{T}"/>:
/// <c>obj.Material = Material.From(new ChessShader());</c>
/// </summary>
public abstract class Material : ShaderBinding
{
    internal abstract void Evaluate(in SurfaceInput input, ref SurfaceData surface);

    public static Material<T> From<T>(T shader) where T : unmanaged, ISurfaceShader => new(shader);
}

/// <summary>
/// Typed material. Generic over the shader struct, so the shader call is devirtualized and inlined.
/// Change parameters through <see cref="Shader"/> (e.g. <c>material.Shader.Color = ...</c>) from <c>Update</c>.
/// </summary>
public sealed class Material<T>(T shader) : Material where T : unmanaged, ISurfaceShader
{
    public T Shader = shader;

    public override Type ShaderType => typeof(T);
    public override int ParameterSize => Unsafe.SizeOf<T>();
    public override void WriteParameters(Span<byte> destination) => Write(destination, in Shader);

    internal override void Evaluate(in SurfaceInput input, ref SurfaceData surface)
        => Shader.Surface(in input, ref surface);
}
