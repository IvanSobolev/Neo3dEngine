using System.Runtime.InteropServices;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// The Vulkan loader (<c>vulkan-1.dll</c> / <c>libvulkan.so.1</c> / <c>libvulkan.1.dylib</c>) and its global entry points.
/// Loaded once per process; everything else is resolved through <see cref="GetInstanceProcAddr"/>.
/// </summary>
internal static unsafe class VulkanLibrary
{
    private static readonly object Sync = new();
    private static bool _loadAttempted;
    private static nint _handle;
    private static string? _loadError;

    public static delegate* unmanaged<nint, byte*, nint> GetInstanceProcAddr { get; private set; }
    public static delegate* unmanaged<Vk.InstanceCreateInfo*, void*, nint*, int> CreateInstance { get; private set; }
    public static delegate* unmanaged<byte*, uint*, Vk.ExtensionProperties*, int> EnumerateInstanceExtensionProperties { get; private set; }
    public static delegate* unmanaged<uint*, Vk.LayerProperties*, int> EnumerateInstanceLayerProperties { get; private set; }
    /// <summary>Null on a Vulkan 1.0 loader (which then only supports instance version 1.0).</summary>
    public static delegate* unmanaged<uint*, int> EnumerateInstanceVersion { get; private set; }

    /// <summary>Loads the loader if not done yet. Returns false (and the reason) when Vulkan is not installed.</summary>
    public static bool TryLoad(out string? error)
    {
        lock (Sync)
        {
            if (!_loadAttempted)
            {
                _loadAttempted = true;
                _loadError = Load();
                if (_loadError != null) Log.Warning($"Vulkan loader unavailable: {_loadError}");
            }
            error = _loadError;
            return _loadError == null;
        }
    }

    private static string? Load()
    {
        string[] names = OperatingSystem.IsWindows() ? ["vulkan-1.dll"]
            : OperatingSystem.IsMacOS() ? ["libvulkan.1.dylib", "libvulkan.dylib", "libMoltenVK.dylib"]
            : ["libvulkan.so.1", "libvulkan.so"];

        foreach (string name in names)
        {
            if (NativeLibrary.TryLoad(name, typeof(VulkanLibrary).Assembly, null, out _handle))
            {
                Log.Debug($"Vulkan loader: {name}");
                break;
            }
        }
        if (_handle == 0) return $"none of [{string.Join(", ", names)}] could be loaded (no Vulkan driver/runtime installed?)";

        if (!NativeLibrary.TryGetExport(_handle, "vkGetInstanceProcAddr", out nint getProc))
            return "the loader does not export vkGetInstanceProcAddr";
        GetInstanceProcAddr = (delegate* unmanaged<nint, byte*, nint>)getProc;

        CreateInstance = (delegate* unmanaged<Vk.InstanceCreateInfo*, void*, nint*, int>)GetGlobal("vkCreateInstance");
        EnumerateInstanceExtensionProperties = (delegate* unmanaged<byte*, uint*, Vk.ExtensionProperties*, int>)GetGlobal("vkEnumerateInstanceExtensionProperties");
        EnumerateInstanceLayerProperties = (delegate* unmanaged<uint*, Vk.LayerProperties*, int>)GetGlobal("vkEnumerateInstanceLayerProperties");
        EnumerateInstanceVersion = (delegate* unmanaged<uint*, int>)GetGlobal("vkEnumerateInstanceVersion");

        if (CreateInstance == null || EnumerateInstanceExtensionProperties == null || EnumerateInstanceLayerProperties == null)
            return "the loader is missing global entry points (vkCreateInstance, vkEnumerateInstance*)";
        return null;
    }

    private static nint GetGlobal(string name) => GetProcAddress(0, name);

    /// <summary><c>vkGetInstanceProcAddr(instance, name)</c>; 0 when the function is not available.</summary>
    public static nint GetProcAddress(nint instance, string name)
    {
        byte* utf8 = (byte*)Marshal.StringToCoTaskMemUTF8(name);
        try { return GetInstanceProcAddr(instance, utf8); }
        finally { Marshal.FreeCoTaskMem((nint)utf8); }
    }

    /// <summary>Highest instance-level API version the loader supports.</summary>
    public static uint GetInstanceVersion()
    {
        if (EnumerateInstanceVersion == null) return Vk.MakeApiVersion(1, 0, 0);
        uint version;
        return EnumerateInstanceVersion(&version) == Vk.Success ? version : Vk.MakeApiVersion(1, 0, 0);
    }

    public static HashSet<string> GetInstanceExtensions()
    {
        uint count;
        Vk.Check(EnumerateInstanceExtensionProperties(null, &count, null), "vkEnumerateInstanceExtensionProperties");
        var props = new Vk.ExtensionProperties[count];
        fixed (Vk.ExtensionProperties* p = props)
            Vk.Check(EnumerateInstanceExtensionProperties(null, &count, p), "vkEnumerateInstanceExtensionProperties");

        var result = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
            fixed (byte* name = props[i].ExtensionName) result.Add(Vk.ReadFixedString(name, Vk.MaxExtensionNameSize));
        return result;
    }

    public static HashSet<string> GetInstanceLayers()
    {
        uint count;
        Vk.Check(EnumerateInstanceLayerProperties(&count, null), "vkEnumerateInstanceLayerProperties");
        var props = new Vk.LayerProperties[count];
        fixed (Vk.LayerProperties* p = props)
            Vk.Check(EnumerateInstanceLayerProperties(&count, p), "vkEnumerateInstanceLayerProperties");

        var result = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
            fixed (byte* name = props[i].LayerName) result.Add(Vk.ReadFixedString(name, Vk.MaxExtensionNameSize));
        return result;
    }
}
