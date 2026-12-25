using System.Reflection;
using static Neo3dEngine.LowLevel.GpuSceneLayout;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// Writes the two word buffers the generated shaders read (layout in <see cref="GpuSceneLayout"/>):
/// the scene buffer every frame (time, display records, shader parameters, lights) and the geometry buffer
/// (mesh face attributes, textures) whenever the set of meshes or textures changes — meshes are treated as immutable,
/// like their BLAS. Game thread only.
/// </summary>
internal sealed class GpuSceneData(VulkanDevice device) : IDisposable
{
    private static readonly Dictionary<Type, FieldInfo> ShaderFields = [];

    private readonly Dictionary<Object3d, int> _meshOffsets = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, int> _parameterOffsets = new(ReferenceEqualityComparer.Instance);
    private readonly List<Object3d> _meshes = [];
    private uint[] _scene = new uint[256];
    private int _textureCount = -1;

    public VulkanBuffer? SceneBuffer { get; private set; }
    public VulkanBuffer? GeometryBuffer { get; private set; }

    /// <summary>True when a buffer was recreated since the last call: rebind the descriptors.</summary>
    public bool BuffersChanged { get; private set; }

    /// <summary>Writes this frame's data for the traced <paramref name="displays"/> (index = instance custom index).</summary>
    public void Update(Scene scene, ReadOnlySpan<IDisplays> displays, int maxBounces)
    {
        BuffersChanged = false;
        UpdateGeometry(displays);

        // Layout: header, display records, lights, then shader parameters (each distinct binding once).
        List<Light> lights = scene.LightList;
        int displaysAt = HeaderWords;
        int lightsAt = displaysAt + displays.Length * DisplayWords;
        int cursor = lightsAt + lights.Count * LightWords;

        _parameterOffsets.Clear();
        int lightingAt = Reserve(scene.Lighting, ref cursor);
        int backgroundAt = Reserve(scene.Background, ref cursor);
        foreach (IDisplays display in displays) Reserve(display.Material, ref cursor);

        if (_scene.Length < cursor) _scene = new uint[Math.Max(cursor, _scene.Length * 2)];
        uint[] w = _scene;
        Array.Clear(w, 0, cursor);

        w[HeaderTime] = BitConverter.SingleToUInt32Bits(scene.Time);
        w[HeaderMaxBounces] = (uint)maxBounces;
        w[HeaderLightCount] = (uint)lights.Count;
        w[HeaderLights] = (uint)lightsAt;
        w[HeaderDisplays] = (uint)displaysAt;
        w[HeaderLighting] = (uint)lightingAt;
        w[HeaderBackground] = (uint)backgroundAt;

        GpuStructLayout lightLayout = GpuStructLayout.Of(typeof(LightData));
        for (int i = 0; i < lights.Count; i++)
            lightLayout.Write(new LightData(lights[i]), w.AsSpan(lightsAt + i * LightWords, LightWords));

        foreach ((object binding, int offset) in _parameterOffsets) WriteParameters((ShaderBinding)binding, w.AsSpan(offset));

        GpuStructLayout matrix = GpuStructLayout.Of(typeof(Matrix3));
        for (int i = 0; i < displays.Length; i++)
        {
            IDisplays display = displays[i];
            Span<uint> record = w.AsSpan(displaysAt + i * DisplayWords, DisplayWords);
            record[DisplayMaterial] = (uint)_parameterOffsets[display.Material];
            var body = (GameObject)display;
            matrix.Write(body.Rotation, record[DisplayRotation..]);
            Vector3 p = body.Position;
            record[DisplayPosition] = BitConverter.SingleToUInt32Bits(p.X);
            record[DisplayPosition + 1] = BitConverter.SingleToUInt32Bits(p.Y);
            record[DisplayPosition + 2] = BitConverter.SingleToUInt32Bits(p.Z);
            if (display is Object3d mesh) record[DisplayMesh] = (uint)_meshOffsets[mesh];
            else if (display is Sphere sphere) record[DisplayRadius] = BitConverter.SingleToUInt32Bits(sphere.R);
        }

        SceneBuffer = Upload(SceneBuffer, w.AsSpan(0, cursor), "scene");
    }

    private int Reserve(ShaderBinding binding, ref int cursor)
    {
        if (_parameterOffsets.TryGetValue(binding, out int offset)) return offset;
        offset = cursor;
        cursor += Math.Max(GpuStructLayout.WordsOf(binding.ShaderType), 1);
        _parameterOffsets[binding] = offset;
        return offset;
    }

    /// <summary>The binding's shader struct (Material&lt;T&gt;.Shader etc.) in <see cref="GpuStructLayout"/> form.</summary>
    private static void WriteParameters(ShaderBinding binding, Span<uint> destination)
    {
        Type type = binding.GetType();
        if (!ShaderFields.TryGetValue(type, out FieldInfo? field))
        {
            field = type.GetField("Shader", BindingFlags.Public | BindingFlags.Instance)
                    ?? throw new NotSupportedException($"{type.Name} has no Shader field");
            ShaderFields[type] = field;
        }
        GpuStructLayout.Of(binding.ShaderType).Write(field.GetValue(binding)!, destination);
    }

    private void UpdateGeometry(ReadOnlySpan<IDisplays> displays)
    {
        bool changed = TextureStorage.Count != _textureCount;
        int meshCount = 0;
        foreach (IDisplays display in displays)
        {
            if (display is not Object3d mesh) continue;
            if (!_meshOffsets.ContainsKey(mesh)) changed = true;
            meshCount++;
        }
        if (!changed && GeometryBuffer != null) return;

        _meshOffsets.Clear();
        _meshes.Clear();
        foreach (IDisplays display in displays)
            if (display is Object3d mesh && !_meshOffsets.ContainsKey(mesh)) { _meshOffsets[mesh] = 0; _meshes.Add(mesh); }

        // Size: header + faces + texture table + texels.
        int textureCount = TextureStorage.Count;
        int size = GeometryHeaderWords;
        foreach (Object3d mesh in _meshes) size += mesh.TriangleCount * FaceWords;
        int tableAt = size;
        size += textureCount * TextureEntryWords;
        for (int id = 1; id < textureCount; id++)
            if (TextureStorage.Get(id) is { } texture) size += texture.Width * texture.Height * 3;

        var w = new uint[size];
        w[GeometryTextureTable] = (uint)tableAt;
        w[GeometryTextureCount] = (uint)textureCount;

        int cursor = GeometryHeaderWords;
        foreach (Object3d mesh in _meshes)
        {
            _meshOffsets[mesh] = cursor;
            ReadOnlySpan<Vector3> faceNormals = mesh.FaceNormals, cornerNormals = mesh.CornerNormals;
            ReadOnlySpan<Vector3> tangents = mesh.FaceTangents, bitangents = mesh.FaceBitangents;
            ReadOnlySpan<Vector2> uvs = mesh.FaceUVs;
            for (int f = 0; f < mesh.TriangleCount; f++, cursor += FaceWords)
            {
                Span<uint> face = w.AsSpan(cursor, FaceWords);
                Put(face, FaceNormal, faceNormals[f]);
                for (int c = 0; c < 3; c++)
                {
                    Put(face, FaceCornerNormals + c * 3, cornerNormals[f * 3 + c]);
                    face[FaceUvs + c * 2] = BitConverter.SingleToUInt32Bits(uvs[f * 3 + c].X);
                    face[FaceUvs + c * 2 + 1] = BitConverter.SingleToUInt32Bits(uvs[f * 3 + c].Y);
                }
                Put(face, FaceTangent, tangents[f]);
                Put(face, FaceBitangent, bitangents[f]);
            }
        }

        cursor = tableAt + textureCount * TextureEntryWords;
        for (int id = 1; id < textureCount; id++)
        {
            if (TextureStorage.Get(id) is not { } texture) continue;
            int entry = tableAt + id * TextureEntryWords;
            w[entry] = (uint)cursor;
            w[entry + 1] = (uint)texture.Width;
            w[entry + 2] = (uint)texture.Height;
            foreach (ColorF c in texture.Pixels.AsSpan(0, texture.Width * texture.Height))
            {
                w[cursor++] = BitConverter.SingleToUInt32Bits(c.R);
                w[cursor++] = BitConverter.SingleToUInt32Bits(c.G);
                w[cursor++] = BitConverter.SingleToUInt32Bits(c.B);
            }
        }

        _textureCount = textureCount;
        GeometryBuffer?.Dispose();
        GeometryBuffer = null;
        GeometryBuffer = Upload(null, w, "geometry");
        Log.Debug($"GPU geometry buffer: {meshCount} meshes, {textureCount - 1} textures, {size * 4} bytes");
    }

    private static void Put(Span<uint> words, int at, Vector3 v)
    {
        words[at] = BitConverter.SingleToUInt32Bits(v.X);
        words[at + 1] = BitConverter.SingleToUInt32Bits(v.Y);
        words[at + 2] = BitConverter.SingleToUInt32Bits(v.Z);
    }

    /// <summary>Copies <paramref name="words"/> into <paramref name="buffer"/>, recreating it (doubled) when too small.</summary>
    private unsafe VulkanBuffer Upload(VulkanBuffer? buffer, ReadOnlySpan<uint> words, string name)
    {
        ulong bytes = (ulong)Math.Max(words.Length, 1) * 4;
        if (buffer == null || buffer.Size < bytes)
        {
            ulong size = buffer == null ? bytes : Math.Max(bytes, buffer.Size * 2);
            buffer?.Dispose();
            // Device-local + host-visible (resizable BAR) when the GPU has it, plain host-visible otherwise.
            buffer = new VulkanBuffer(device, size, Vk.BufferUsageStorageBuffer,
                Vk.MemoryPropertyHostVisible | Vk.MemoryPropertyHostCoherent, Vk.MemoryPropertyDeviceLocal);
            BuffersChanged = true;
            Log.Debug($"GPU {name} buffer: {size} bytes, device-local={buffer.IsDeviceLocal}");
        }
        words.CopyTo(new Span<uint>(buffer.Mapped, words.Length));
        return buffer;
    }

    public void Dispose()
    {
        SceneBuffer?.Dispose();
        SceneBuffer = null;
        GeometryBuffer?.Dispose();
        GeometryBuffer = null;
    }
}
