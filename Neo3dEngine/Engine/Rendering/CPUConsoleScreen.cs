using Neo3dEngine.LowLevel;

namespace Neo3dEngine;

/// <summary>Console screen rendered by the managed, multi-threaded CPU ray tracer.</summary>
public class CPUConsoleScreen() : ConsoleScreen(new CpuRayTracer());
