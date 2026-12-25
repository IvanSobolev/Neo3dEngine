#version 460
// Shadow rays (GpuIntrinsics.TraceShadow): the payload starts at 1 (occluded); reaching the miss shader clears it.
#extension GL_EXT_ray_tracing : require

layout(location = 1) rayPayloadInEXT int occluded;

void main()
{
    occluded = 0;
}
