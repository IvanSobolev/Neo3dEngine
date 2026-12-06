namespace Neo3dEngine;

/// <summary>
/// Background (GPU: miss shader): color seen by rays that hit nothing — directly by the camera,
/// and in reflections/refractions through <see cref="SurfaceData.TraceRay"/>.
/// Wrap it with <see cref="BackgroundModel.From{T}"/> and assign to <see cref="Scene.Background"/>.
/// </summary>
public interface IBackgroundShader
{
    ColorF Background(Vector3 direction, float time);
}
