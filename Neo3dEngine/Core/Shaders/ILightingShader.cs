namespace Neo3dEngine;

/// <summary>
/// Lighting model of a scene (GPU: closest-hit, second half): turns surface data and lights into color.
/// Final color = <see cref="Ambient"/> + sum of <see cref="Direct"/> over all lights.
/// Reflections, refraction, AO etc. are done here with <see cref="SurfaceData.TraceRay"/>.
/// Wrap it with <see cref="LightingModel.From{T}"/> and assign to <see cref="Scene.Lighting"/>.
/// </summary>
public interface ILightingShader
{
    /// <summary>Light that does not come from scene lights (ambient, emission, reflections). Called once per hit.</summary>
    ColorF Ambient(in SurfaceData surface);

    /// <summary>Contribution of one light. Called once per light per hit.</summary>
    ColorF Direct(in SurfaceData surface, in LightSample light);
}
