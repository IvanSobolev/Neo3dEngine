using System.Runtime.InteropServices;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// <c>VkInstance</c> plus its instance-level entry points and (when available) a debug messenger that forwards
/// validation messages to <see cref="Log"/>. Validation layers are enabled with the environment variable
/// <c>NEO3D_VK_VALIDATION=1</c> and need the Vulkan SDK (or the layer) installed.
/// </summary>
internal sealed unsafe class VulkanInstance : IDisposable
{
    public const string ValidationEnvironmentVariable = "NEO3D_VK_VALIDATION";

    public nint Handle { get; private set; }
    public uint ApiVersion { get; }
    public bool ValidationEnabled { get; }

    private ulong _messenger;

    private readonly delegate* unmanaged<nint, void*, void> _destroyInstance;
    private readonly delegate* unmanaged<nint, uint*, nint*, int> _enumeratePhysicalDevices;
    private readonly delegate* unmanaged<nint, Vk.PhysicalDeviceProperties2*, void> _getPhysicalDeviceProperties2;
    private readonly delegate* unmanaged<nint, Vk.PhysicalDeviceFeatures2*, void> _getPhysicalDeviceFeatures2;
    private readonly delegate* unmanaged<nint, uint*, Vk.QueueFamilyProperties*, void> _getPhysicalDeviceQueueFamilyProperties;
    private readonly delegate* unmanaged<nint, byte*, uint*, Vk.ExtensionProperties*, int> _enumerateDeviceExtensionProperties;
    private readonly delegate* unmanaged<nint, Vk.PhysicalDeviceMemoryProperties*, void> _getPhysicalDeviceMemoryProperties;
    private readonly delegate* unmanaged<nint, Vk.DebugUtilsMessengerCreateInfoExt*, void*, ulong*, int> _createDebugUtilsMessenger;
    private readonly delegate* unmanaged<nint, ulong, void*, void> _destroyDebugUtilsMessenger;

    internal delegate* unmanaged<nint, Vk.DeviceCreateInfo*, void*, nint*, int> CreateDevice { get; }
    internal delegate* unmanaged<nint, byte*, nint> GetDeviceProcAddr { get; }

    public VulkanInstance(string applicationName)
    {
        if (!VulkanLibrary.TryLoad(out string? loadError)) throw new InvalidOperationException(loadError);

        uint loaderVersion = VulkanLibrary.GetInstanceVersion();
        if (loaderVersion < Vk.RequiredApiVersion)
            throw new InvalidOperationException($"the Vulkan loader supports only {Vk.FormatVersion(loaderVersion)}, 1.2+ is required");
        ApiVersion = Vk.RequiredApiVersion;

        var availableExtensions = VulkanLibrary.GetInstanceExtensions();
        var availableLayers = VulkanLibrary.GetInstanceLayers();
        var extensions = new List<string>();
        var layers = new List<string>();

        bool validationRequested = Environment.GetEnvironmentVariable(ValidationEnvironmentVariable) is "1" or "true";
        if (validationRequested)
        {
            if (availableLayers.Contains(Vk.KhronosValidationLayer))
            {
                layers.Add(Vk.KhronosValidationLayer);
                ValidationEnabled = true;
            }
            else Log.Warning($"{ValidationEnvironmentVariable} is set but {Vk.KhronosValidationLayer} is not installed (install the Vulkan SDK)");
        }
        bool debugUtils = availableExtensions.Contains(Vk.ExtDebugUtils) && (ValidationEnabled || Log.IsEnabled(LogLevel.Debug));
        if (debugUtils) extensions.Add(Vk.ExtDebugUtils);

        Log.Info($"Vulkan loader {Vk.FormatVersion(loaderVersion)}, instance extensions: [{string.Join(", ", extensions)}], layers: [{string.Join(", ", layers)}]");

        byte* appName = (byte*)Marshal.StringToCoTaskMemUTF8(applicationName);
        byte* engineName = (byte*)Marshal.StringToCoTaskMemUTF8("Neo 3D");
        using var extensionNames = new Vk.NativeStringArray(extensions);
        using var layerNames = new Vk.NativeStringArray(layers);
        try
        {
            var appInfo = new Vk.ApplicationInfo
            {
                SType = Vk.StructureTypeApplicationInfo,
                PApplicationName = appName,
                ApplicationVersion = Vk.MakeApiVersion(1, 0, 0),
                PEngineName = engineName,
                EngineVersion = Vk.MakeApiVersion(1, 0, 0),
                ApiVersion = ApiVersion,
            };
            // Chained into the create info, the messenger also reports problems inside vkCreateInstance itself.
            var messengerInfo = MessengerCreateInfo();
            var createInfo = new Vk.InstanceCreateInfo
            {
                SType = Vk.StructureTypeInstanceCreateInfo,
                PNext = debugUtils ? &messengerInfo : null,
                PApplicationInfo = &appInfo,
                EnabledLayerCount = layerNames.Count,
                PpEnabledLayerNames = layerNames.Pointers,
                EnabledExtensionCount = extensionNames.Count,
                PpEnabledExtensionNames = extensionNames.Pointers,
            };
            nint instance;
            Vk.Check(VulkanLibrary.CreateInstance(&createInfo, null, &instance), "vkCreateInstance");
            Handle = instance;
        }
        finally
        {
            Marshal.FreeCoTaskMem((nint)appName);
            Marshal.FreeCoTaskMem((nint)engineName);
        }

        _destroyInstance = (delegate* unmanaged<nint, void*, void>)Require("vkDestroyInstance");
        _enumeratePhysicalDevices = (delegate* unmanaged<nint, uint*, nint*, int>)Require("vkEnumeratePhysicalDevices");
        _getPhysicalDeviceProperties2 = (delegate* unmanaged<nint, Vk.PhysicalDeviceProperties2*, void>)Require("vkGetPhysicalDeviceProperties2");
        _getPhysicalDeviceFeatures2 = (delegate* unmanaged<nint, Vk.PhysicalDeviceFeatures2*, void>)Require("vkGetPhysicalDeviceFeatures2");
        _getPhysicalDeviceQueueFamilyProperties = (delegate* unmanaged<nint, uint*, Vk.QueueFamilyProperties*, void>)Require("vkGetPhysicalDeviceQueueFamilyProperties");
        _enumerateDeviceExtensionProperties = (delegate* unmanaged<nint, byte*, uint*, Vk.ExtensionProperties*, int>)Require("vkEnumerateDeviceExtensionProperties");
        _getPhysicalDeviceMemoryProperties = (delegate* unmanaged<nint, Vk.PhysicalDeviceMemoryProperties*, void>)Require("vkGetPhysicalDeviceMemoryProperties");
        CreateDevice = (delegate* unmanaged<nint, Vk.DeviceCreateInfo*, void*, nint*, int>)Require("vkCreateDevice");
        GetDeviceProcAddr = (delegate* unmanaged<nint, byte*, nint>)Require("vkGetDeviceProcAddr");

        if (debugUtils)
        {
            _createDebugUtilsMessenger = (delegate* unmanaged<nint, Vk.DebugUtilsMessengerCreateInfoExt*, void*, ulong*, int>)Require("vkCreateDebugUtilsMessengerEXT");
            _destroyDebugUtilsMessenger = (delegate* unmanaged<nint, ulong, void*, void>)Require("vkDestroyDebugUtilsMessengerEXT");
            var info = MessengerCreateInfo();
            ulong messenger;
            Vk.Check(_createDebugUtilsMessenger(Handle, &info, null, &messenger), "vkCreateDebugUtilsMessengerEXT");
            _messenger = messenger;
        }
    }

    /// <summary>Resolves an instance-level entry point or throws (the instance is destroyed first).</summary>
    private nint Require(string name)
    {
        nint address = VulkanLibrary.GetProcAddress(Handle, name);
        if (address != 0) return address;
        Dispose();
        throw new InvalidOperationException($"Vulkan entry point {name} not found");
    }

    public List<VulkanAdapter> EnumerateAdapters()
    {
        uint count;
        Vk.Check(_enumeratePhysicalDevices(Handle, &count, null), "vkEnumeratePhysicalDevices");
        var handles = new nint[count];
        fixed (nint* p = handles) Vk.Check(_enumeratePhysicalDevices(Handle, &count, p), "vkEnumeratePhysicalDevices");

        var adapters = new List<VulkanAdapter>((int)count);
        for (int i = 0; i < count; i++) adapters.Add(DescribeAdapter(handles[i]));
        return adapters;
    }

    private VulkanAdapter DescribeAdapter(nint physicalDevice)
    {
        var rtProps = new Vk.PhysicalDeviceRayTracingPipelinePropertiesKhr { SType = Vk.StructureTypePhysicalDeviceRayTracingPipelinePropertiesKhr };
        var extensions = GetDeviceExtensions(physicalDevice);
        bool hasRtExtension = extensions.Contains(Vk.KhrRayTracingPipeline);

        var props = new Vk.PhysicalDeviceProperties2
        {
            SType = Vk.StructureTypePhysicalDeviceProperties2,
            PNext = hasRtExtension ? &rtProps : null,
        };
        _getPhysicalDeviceProperties2(physicalDevice, &props);
        var head = props.Head;
        string name = Vk.ReadFixedString(head.DeviceName, Vk.MaxPhysicalDeviceNameSize);

        var missing = new List<string>();
        if (head.ApiVersion < Vk.RequiredApiVersion) missing.Add($"Vulkan {Vk.FormatVersion(head.ApiVersion)} < 1.2");
        foreach (string ext in Vk.RequiredDeviceExtensions)
            if (!extensions.Contains(ext)) missing.Add($"no {ext}");

        int computeFamily = FindComputeQueueFamily(physicalDevice);
        if (computeFamily < 0) missing.Add("no compute queue");

        if (missing.Count == 0)
        {
            var supported = QueryFeatures(physicalDevice);
            if (supported.Vulkan12.BufferDeviceAddress == 0) missing.Add("no bufferDeviceAddress");
            if (supported.Vulkan12.DescriptorIndexing == 0 || supported.Vulkan12.RuntimeDescriptorArray == 0
                || supported.Vulkan12.ShaderSampledImageArrayNonUniformIndexing == 0
                || supported.Vulkan12.DescriptorBindingPartiallyBound == 0
                || supported.Vulkan12.DescriptorBindingVariableDescriptorCount == 0)
                missing.Add("no descriptor indexing (bindless textures)");
            if (supported.Vulkan12.ScalarBlockLayout == 0) missing.Add("no scalarBlockLayout");
            if (supported.AccelerationStructure.AccelerationStructure == 0) missing.Add("accelerationStructure feature off");
            if (supported.RayTracingPipeline.RayTracingPipeline == 0) missing.Add("rayTracingPipeline feature off");
        }

        return new VulkanAdapter
        {
            Handle = physicalDevice,
            Name = name,
            DeviceType = head.DeviceType,
            ApiVersion = head.ApiVersion,
            VendorId = head.VendorId,
            DeviceId = head.DeviceId,
            ComputeQueueFamily = computeFamily,
            Extensions = extensions,
            Missing = missing,
            RayTracingProperties = rtProps,
        };
    }

    /// <summary>Supported ray tracing related features of a device (chain pointers are cleared before returning).</summary>
    internal VulkanDeviceFeatures QueryFeatures(nint physicalDevice)
    {
        var features = VulkanDeviceFeatures.Empty();
        var rt = features.RayTracingPipeline;
        var accel = features.AccelerationStructure;
        var v12 = features.Vulkan12;
        accel.PNext = &rt;
        v12.PNext = &accel;
        var features2 = new Vk.PhysicalDeviceFeatures2 { SType = Vk.StructureTypePhysicalDeviceFeatures2, PNext = &v12 };
        _getPhysicalDeviceFeatures2(physicalDevice, &features2);

        rt.PNext = null;
        accel.PNext = null;
        v12.PNext = null;
        return new VulkanDeviceFeatures { Vulkan12 = v12, AccelerationStructure = accel, RayTracingPipeline = rt };
    }

    internal Vk.PhysicalDeviceMemoryProperties GetMemoryProperties(nint physicalDevice)
    {
        Vk.PhysicalDeviceMemoryProperties props;
        _getPhysicalDeviceMemoryProperties(physicalDevice, &props);
        return props;
    }

    private int FindComputeQueueFamily(nint physicalDevice)
    {
        uint count;
        _getPhysicalDeviceQueueFamilyProperties(physicalDevice, &count, null);
        var families = stackalloc Vk.QueueFamilyProperties[(int)count];
        _getPhysicalDeviceQueueFamilyProperties(physicalDevice, &count, families);

        // Ray tracing commands are recorded on a compute-capable queue. Prefer a family that also does graphics
        // (the "universal" queue: best driver support), else any compute family.
        int fallback = -1;
        for (int i = 0; i < count; i++)
        {
            if ((families[i].QueueFlags & Vk.QueueComputeBit) == 0 || families[i].QueueCount == 0) continue;
            if ((families[i].QueueFlags & Vk.QueueGraphicsBit) != 0) return i;
            if (fallback < 0) fallback = i;
        }
        return fallback;
    }

    private HashSet<string> GetDeviceExtensions(nint physicalDevice)
    {
        uint count;
        Vk.Check(_enumerateDeviceExtensionProperties(physicalDevice, null, &count, null), "vkEnumerateDeviceExtensionProperties");
        var props = new Vk.ExtensionProperties[count];
        fixed (Vk.ExtensionProperties* p = props)
            Vk.Check(_enumerateDeviceExtensionProperties(physicalDevice, null, &count, p), "vkEnumerateDeviceExtensionProperties");

        var result = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
            fixed (byte* name = props[i].ExtensionName) result.Add(Vk.ReadFixedString(name, Vk.MaxExtensionNameSize));
        return result;
    }

    private static Vk.DebugUtilsMessengerCreateInfoExt MessengerCreateInfo() => new()
    {
        SType = Vk.StructureTypeDebugUtilsMessengerCreateInfoExt,
        MessageSeverity = Vk.DebugSeverityVerbose | Vk.DebugSeverityInfo | Vk.DebugSeverityWarning | Vk.DebugSeverityError,
        MessageType = Vk.DebugTypeGeneral | Vk.DebugTypeValidation | Vk.DebugTypePerformance,
        PfnUserCallback = &OnDebugMessage,
    };

    /// <summary>Called by the driver/validation layer on any thread. Must never throw into native code.</summary>
    [UnmanagedCallersOnly]
    private static uint OnDebugMessage(uint severity, uint types, Vk.DebugUtilsMessengerCallbackDataExt* data, void* userData)
    {
        try
        {
            LogLevel level = severity >= Vk.DebugSeverityError ? LogLevel.Error
                : severity >= Vk.DebugSeverityWarning ? LogLevel.Warning
                : severity >= Vk.DebugSeverityInfo ? LogLevel.Debug
                : LogLevel.Trace;
            if (Log.IsEnabled(level) && data != null)
            {
                string message = data->PMessage != null ? Marshal.PtrToStringUTF8((nint)data->PMessage) ?? "" : "";
                Log.Write(level, message, null, "Vulkan");
            }
        }
        catch
        {
            // Nowhere to report: logging itself failed. Swallowing is required, an exception must not cross into the driver.
        }
        return Vk.False; // VK_FALSE: do not abort the call that triggered the message
    }

    public void Dispose()
    {
        if (Handle == 0) return;
        if (_messenger != 0 && _destroyDebugUtilsMessenger != null) _destroyDebugUtilsMessenger(Handle, _messenger, null);
        _messenger = 0;
        if (_destroyInstance != null) _destroyInstance(Handle, null);
        else
        {
            // Failed while resolving entry points: destroy through a fresh lookup.
            var destroy = (delegate* unmanaged<nint, void*, void>)VulkanLibrary.GetProcAddress(Handle, "vkDestroyInstance");
            if (destroy != null) destroy(Handle, null);
        }
        Handle = 0;
    }
}
