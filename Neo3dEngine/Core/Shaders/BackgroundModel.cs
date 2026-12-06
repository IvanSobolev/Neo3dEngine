using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Neo3dEngine;

/// <summary>
/// A background (miss) shader bound to a scene. Create with <see cref="From{T}"/>:
/// <c>Background = BackgroundModel.From(new GradientSky());</c>
/// </summary>
public abstract class BackgroundModel : ShaderBinding
{
    internal abstract ColorF Evaluate(Vector3 direction, float time);

    public static BackgroundModel<T> From<T>(T shader) where T : unmanaged, IBackgroundShader => new(shader);
}

public sealed class BackgroundModel<T>(T shader) : BackgroundModel where T : unmanaged, IBackgroundShader
{
    public T Shader = shader;

    public override Type ShaderType => typeof(T);
    public override int ParameterSize => Unsafe.SizeOf<T>();
    public override void WriteParameters(Span<byte> destination) => Write(destination, in Shader);

    internal override ColorF Evaluate(Vector3 direction, float time) => Shader.Background(direction, time);
}
