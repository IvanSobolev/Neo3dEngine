using System.Reflection;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// SPIR-V shaders embedded into Neo3dEngine.dll by <c>VulkanShaders.targets</c>
/// (sources in <c>Shaders/Vulkan</c>, compiled and committed in <c>Shaders/Vulkan/Compiled</c>).
/// Names are the source file names, e.g. <c>test_pattern.comp</c>. Loaded once and cached.
/// </summary>
internal static class VulkanShaderLibrary
{
    private const string ResourcePrefix = "Neo3dEngine.Shaders.";
    private const string ResourceSuffix = ".spv";
    private const uint SpirvMagic = 0x07230203;

    private static readonly Assembly Assembly = typeof(VulkanShaderLibrary).Assembly;
    private static readonly Dictionary<string, byte[]> Cache = new(StringComparer.Ordinal);
    private static readonly object Sync = new();

    /// <summary>All embedded shader names (<c>test_pattern.comp</c>, <c>raygen.rgen</c>, …).</summary>
    public static IReadOnlyList<string> Names { get; } = Assembly.GetManifestResourceNames()
        .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n.EndsWith(ResourceSuffix, StringComparison.Ordinal))
        .Select(n => n[ResourcePrefix.Length..^ResourceSuffix.Length])
        .Order(StringComparer.Ordinal)
        .ToArray();

    /// <summary>SPIR-V words of shader <paramref name="name"/>; throws if it is not embedded or not valid SPIR-V.</summary>
    public static byte[] Load(string name)
    {
        lock (Sync)
        {
            if (Cache.TryGetValue(name, out byte[]? cached)) return cached;

            using Stream stream = Assembly.GetManifestResourceStream(ResourcePrefix + name + ResourceSuffix)
                ?? throw new InvalidOperationException($"Vulkan shader '{name}' is not embedded (known: {string.Join(", ", Names)})");
            var code = new byte[stream.Length];
            stream.ReadExactly(code);

            if (code.Length < 20 || code.Length % 4 != 0 || BitConverter.ToUInt32(code, 0) != SpirvMagic)
                throw new InvalidOperationException($"Vulkan shader '{name}' is not valid SPIR-V ({code.Length} bytes)");

            Cache[name] = code;
            return code;
        }
    }
}
