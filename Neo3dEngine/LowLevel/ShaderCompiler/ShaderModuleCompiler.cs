using System.Collections.Concurrent;
using System.Reflection;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// Builds SPIR-V modules for the GPU ray tracing pipeline from C# shader types at run time (no glslc needed):
/// <see cref="GpuShadingProgram"/>'s entry points instantiated for the given shader structs, translated by
/// <see cref="IlShaderTranslator"/>. Modules are cached per shader combination for the life of the process.
/// </summary>
internal static class ShaderModuleCompiler
{
    private static readonly ConcurrentDictionary<(string Entry, Type A, Type? B), byte[]> Cache = new();

    /// <summary>Closest-hit shader for <paramref name="surface"/> on a mesh (triangles) or a sphere (procedural).</summary>
    public static byte[] ClosestHit(bool sphere, Type surface, Type lighting)
        => Cache.GetOrAdd((sphere ? "sphere" : "mesh", surface, lighting), key => Compile(
            Entry(sphere ? nameof(GpuShadingProgram.SphereClosestHit) : nameof(GpuShadingProgram.MeshClosestHit), key.A, key.B!),
            SpirvBuilder.ExecutionModelClosestHit));

    /// <summary>Radiance miss shader running <paramref name="background"/>.</summary>
    public static byte[] Miss(Type background)
        => Cache.GetOrAdd(("miss", background, null), key => Compile(
            Entry(nameof(GpuShadingProgram.BackgroundMiss), key.A), SpirvBuilder.ExecutionModelMiss));

    private static MethodInfo Entry(string name, params Type[] types)
        => typeof(GpuShadingProgram).GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.MakeGenericMethod(types);

    private static byte[] Compile(MethodInfo entry, uint executionModel)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var builder = new SpirvBuilder();
        var translator = new IlShaderTranslator(builder);
        uint function = translator.CompileEntry(entry);
        builder.EntryPoint(executionModel, function, "main", translator.Interface);
        byte[] code = builder.ToBytes();
        Log.Debug($"Translated {entry.Name}<{string.Join(", ", entry.GetGenericArguments().Select(t => t.Name))}> to SPIR-V: " +
                  $"{code.Length} bytes in {watch.Elapsed.TotalMilliseconds:F1} ms");
        return code;
    }
}
