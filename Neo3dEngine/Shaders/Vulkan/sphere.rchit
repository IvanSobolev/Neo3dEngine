#version 460
#extension GL_EXT_ray_tracing : require
#extension GL_GOOGLE_include_directive : require

#include "neo_visibility.glsl"

layout(location = 0) rayPayloadInEXT HitRecord payload;

void main()
{
    payload = HitRecord(gl_HitTEXT, uint(gl_InstanceCustomIndexEXT), 0u, vec2(0.0));
}
