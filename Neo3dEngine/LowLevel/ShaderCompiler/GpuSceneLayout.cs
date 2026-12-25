namespace Neo3dEngine.LowLevel;

/// <summary>
/// Word offsets of the two buffers generated shaders read (all values are 32-bit words, see <see cref="GpuStructLayout"/>).
/// Written by <see cref="GpuSceneData"/> on the CPU, read by <see cref="GpuShadingProgram"/> / <see cref="GpuShaderRuntime"/>.
/// <para>Scene buffer (binding 2, rewritten every frame): header, display records, shader parameters, lights.</para>
/// <para>Geometry buffer (binding 3, rewritten when meshes or textures change): header, mesh faces, texture table and texels.</para>
/// </summary>
internal static class GpuSceneLayout
{
    // ---- Scene buffer header ----
    public const int HeaderTime = 0, HeaderMaxBounces = 1, HeaderLightCount = 2, HeaderLights = 3, HeaderDisplays = 4,
        HeaderLighting = 5, HeaderBackground = 6, HeaderWords = 8;

    // ---- Display record: one per TLAS instance ----
    public const int DisplayMaterial = 0;   // word index of the surface shader parameters (scene buffer)
    public const int DisplayMesh = 1;       // word index of the mesh's first face record (geometry buffer)
    public const int DisplayRotation = 2;   // Matrix3, 9 words
    public const int DisplayPosition = 11;  // Vector3
    public const int DisplayRadius = 14;    // Sphere.R
    public const int DisplayWords = 16;

    /// <summary><see cref="LightData"/> in <see cref="GpuStructLayout"/> form (checked at startup).</summary>
    public const int LightWords = 15;

    // ---- Geometry buffer ----
    public const int GeometryTextureTable = 0, GeometryTextureCount = 1, GeometryHeaderWords = 4;

    /// <summary>Per mesh face: geometric normal, 3 corner normals, 3 UVs, tangent, bitangent (local space).</summary>
    public const int FaceNormal = 0, FaceCornerNormals = 3, FaceUvs = 12, FaceTangent = 18, FaceBitangent = 21, FaceWords = 24;

    /// <summary>Texture table entry per texture id: first texel word, width, height (texels are 3 floats, row-major).</summary>
    public const int TextureEntryWords = 3;

    /// <summary>Ray length used for "infinite" GPU rays.</summary>
    public const float MaxRayDistance = 1e30f;
}
