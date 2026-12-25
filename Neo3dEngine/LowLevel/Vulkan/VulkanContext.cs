namespace Neo3dEngine.LowLevel;

/// <summary>
/// Everything the GPU backend needs to start: instance, the chosen ray tracing capable adapter and its logical device.
/// A future <c>GpuRayTracer</c> owns one context for its whole life. Not thread-safe; use from the game thread.
/// </summary>
internal sealed class VulkanContext : IDisposable
{
    /// <summary>Environment variable to force an adapter by (case-insensitive) substring of its name, e.g. <c>NVIDIA</c>.</summary>
    public const string DeviceEnvironmentVariable = "NEO3D_VK_DEVICE";

    public VulkanInstance Instance { get; }
    public VulkanDevice Device { get; }
    public IReadOnlyList<VulkanAdapter> Adapters { get; }

    private VulkanContext(VulkanInstance instance, VulkanDevice device, IReadOnlyList<VulkanAdapter> adapters)
    {
        Instance = instance;
        Device = device;
        Adapters = adapters;
    }

    /// <summary>Creates the context or throws with a readable reason (no Vulkan, no RT-capable GPU, …).</summary>
    public static VulkanContext Create(string applicationName = "Neo 3D")
    {
        var instance = new VulkanInstance(applicationName);
        try
        {
            var adapters = instance.EnumerateAdapters();
            foreach (var adapter in adapters) Log.Info($"Vulkan adapter: {adapter}");

            var chosen = ChooseAdapter(adapters);
            var device = new VulkanDevice(instance, chosen);
            return new VulkanContext(instance, device, adapters);
        }
        catch
        {
            instance.Dispose();
            throw;
        }
    }

    private static VulkanAdapter ChooseAdapter(List<VulkanAdapter> adapters)
    {
        if (adapters.Count == 0) throw new InvalidOperationException("no Vulkan devices found");

        string? wanted = Environment.GetEnvironmentVariable(DeviceEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(wanted))
        {
            var match = adapters.FirstOrDefault(a => a.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase));
            if (match == null)
                Log.Warning($"{DeviceEnvironmentVariable}='{wanted}' matches no adapter, picking automatically");
            else if (!match.IsSuitable)
                throw new InvalidOperationException($"{DeviceEnvironmentVariable} selects {match}");
            else return match;
        }

        var best = adapters.OrderByDescending(a => a.Score).First();
        if (!best.IsSuitable)
            throw new InvalidOperationException("no GPU supports Vulkan ray tracing: " + string.Join(" | ", adapters));
        return best;
    }

    public void Dispose()
    {
        Device.Dispose();
        Instance.Dispose();
    }
}
