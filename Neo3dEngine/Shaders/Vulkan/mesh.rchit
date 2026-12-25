#version 460
// Triangle meshes (Object3d): report which triangle was hit and where on it.
#extension GL_EXT_ray_tracing : require
#extension GL_GOOGLE_include_directive : require

#include "neo_visibility.glsl"

layout(location = 0) rayPayloadInEXT HitRecord payload;
hitAttributeEXT vec2 barycentric;

void main()
{
    payload = HitRecord(gl_HitTEXT, uint(gl_InstanceCustomIndexEXT), uint(gl_PrimitiveID), barycentric);
}
