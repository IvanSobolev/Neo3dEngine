// Neo 3D: visibility pass shared declarations (GpuRayTracer stage 1: the GPU finds the closest hit of every
// camera ray, the CPU shades it with the C# shaders). Must match GpuRayTracer.HitRecord / FrameConstants.
#ifndef NEO_VISIBILITY_GLSL
#define NEO_VISIBILITY_GLSL

#define NEO_NO_HIT 0xFFFFFFFFu

// One per pixel, 20 bytes (scalar layout). instance = index into the frame's GPU display list, or NEO_NO_HIT.
// barycentric = (weight of vertex 1, weight of vertex 2) for triangles, the same convention as RayHit.Barycentric.
struct HitRecord
{
    float t;
    uint instance;
    uint primitive;
    vec2 barycentric;
};

#endif
