using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Neo3dEngine;

/// <summary>
/// A shader struct bound to the engine. Besides running the shader on the CPU it exposes what a GPU
/// backend needs: which shader it is (<see cref="ShaderType"/>, to pick the compiled GLSL function)
/// and its parameters as raw bytes (<see cref="WriteParameters"/>, to fill a uniform/storage buffer).
/// </summary>
public abstract class ShaderBinding
{
    public abstract Type ShaderType { get; }

    /// <summary>Size of the shader struct in bytes (C# layout).</summary>
    public abstract int ParameterSize { get; }

    /// <summary>Copies the shader's current parameters (its fields) into <paramref name="destination"/>.</summary>
    public abstract void WriteParameters(Span<byte> destination);

    private protected static void Write<T>(Span<byte> destination, in T value) where T : unmanaged
    {
        if (destination.Length < Unsafe.SizeOf<T>())
            throw new ArgumentException($"Need {Unsafe.SizeOf<T>()} bytes for {typeof(T).Name}.", nameof(destination));
        MemoryMarshal.Write(destination, in value);
    }
}
