using System.Runtime.CompilerServices;

namespace Neo3dEngine;

/// <summary>Result of <see cref="SurfaceData.TraceRay"/>.</summary>
public readonly struct TraceResult(bool hit, float distance, ColorF color)
{
    /// <summary>True if the ray hit geometry within the max distance.</summary>
    public readonly bool Hit = hit;
    /// <summary>Distance to the hit; +∞ on a miss.</summary>
    public readonly float Distance = distance;
    /// <summary>Shaded color of what the ray hit, or the background on a miss.</summary>
    public readonly ColorF Color = color;
}
