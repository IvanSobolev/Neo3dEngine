#version 460
#extension GL_EXT_ray_tracing : require
#extension GL_GOOGLE_include_directive : require

#include "neo_visibility.glsl"

layout(location = 0) rayPayloadInEXT HitRecord payload;

void main()
{
    payload = HitRecord(-1.0, NEO_NO_HIT, 0u, vec2(0.0));
}
