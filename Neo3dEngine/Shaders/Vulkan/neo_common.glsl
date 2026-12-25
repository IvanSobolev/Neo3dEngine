// Neo 3D: helpers shared by all Vulkan shaders.
// Everything here must match the C# side bit-for-bit, or the two backends drift apart:
//   neo_hash / neo_random01  <->  ShaderMath.Hash / ShaderMath.Random01
//   neo_get_uv               <->  RenderView.GetUV
//   neo_pixel_seed           <->  CpuRayTracer.Render (per-pixel seed)
#ifndef NEO_COMMON_GLSL
#define NEO_COMMON_GLSL

// lowbias32 integer hash.
uint neo_hash(uint x)
{
    x ^= x >> 16;
    x *= 0x7feb352du;
    x ^= x >> 15;
    x *= 0x846ca68bu;
    x ^= x >> 16;
    return x;
}

// Random number in [0, 1) for a seed and a sample index (stateless).
float neo_random01(uint seed, int index)
{
    return float(neo_hash(seed + uint(index) * 0x9E3779B9u) >> 8) * (1.0 / 16777216.0);
}

// Camera UV for a pixel: [-1, 1] vertically, aspect-corrected horizontally, +Y up. Row 0 is the top row.
vec2 neo_get_uv(ivec2 pixel, ivec2 size, float pixelAspect)
{
    float aspect = float(size.x) / float(size.y) * pixelAspect;
    float u = (float(pixel.x) / float(size.x - 1) * 2.0 - 1.0) * aspect;
    float v = -(float(pixel.y) / float(size.y - 1) * 2.0 - 1.0);
    return vec2(u, v);
}

// Per-pixel seed: hash(pixelIndex ^ hash(frameIndex * golden + 1)).
uint neo_pixel_seed(uint pixelIndex, int frameIndex)
{
    uint frameSeed = neo_hash(uint(frameIndex) * 0x9E3779B9u + 1u);
    return neo_hash(pixelIndex ^ frameSeed);
}

#endif
