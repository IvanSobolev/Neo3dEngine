using System.Collections.Concurrent;
using System.Reflection;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// How a C# struct crosses to the GPU: its instance value-type fields in declaration order (reference-type fields,
/// such as the CPU tracer in <see cref="SurfaceData"/>, do not exist on the GPU), each scalar leaf in one 32-bit word
/// (float bits; int, uint and enums as is; bool as 0/1). The CPU writes parameter words with <see cref="Write"/>,
/// generated shaders read them back with the same layout, and the shader translator uses <see cref="Fields"/> as the
/// member list of the struct's SPIR-V type.
/// </summary>
internal sealed class GpuStructLayout
{
    private static readonly ConcurrentDictionary<Type, GpuStructLayout> Cache = new();

    public Type Type { get; }
    /// <summary>Fields that exist on the GPU, in member order.</summary>
    public FieldInfo[] Fields { get; }
    /// <summary>First word of each field, relative to the struct.</summary>
    public int[] FieldWords { get; }
    public int WordCount { get; }

    private GpuStructLayout(Type type)
    {
        Type = type;
        Fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(f => f.FieldType.IsValueType)
            .OrderBy(f => f.MetadataToken)
            .ToArray();
        FieldWords = new int[Fields.Length];
        int words = 0;
        for (int i = 0; i < Fields.Length; i++)
        {
            FieldWords[i] = words;
            words += WordsOf(Fields[i].FieldType);
        }
        WordCount = words;
    }

    public static GpuStructLayout Of(Type type)
    {
        if (!IsStruct(type)) throw new NotSupportedException($"{type.Name} is not a struct the GPU can hold");
        return Cache.GetOrAdd(type, t => new GpuStructLayout(t));
    }

    /// <summary>float, int, uint, bool and 32-bit enums: one word each.</summary>
    public static bool IsScalar(Type type)
        => type == typeof(float) || type == typeof(int) || type == typeof(uint) || type == typeof(bool)
           || (type.IsEnum && (Enum.GetUnderlyingType(type) == typeof(int) || Enum.GetUnderlyingType(type) == typeof(uint)));

    public static bool IsStruct(Type type) => type.IsValueType && !type.IsPrimitive && !type.IsEnum && !type.IsPointer;

    public static int WordsOf(Type type)
    {
        if (IsScalar(type)) return 1;
        if (IsStruct(type)) return Of(type).WordCount;
        throw new NotSupportedException($"{type.Name} has no GPU form (allowed: float, int, uint, bool, enums and structs of them)");
    }

    /// <summary>Writes <paramref name="value"/> (a boxed struct of this layout) into <paramref name="destination"/>.</summary>
    public void Write(object value, Span<uint> destination)
    {
        for (int i = 0; i < Fields.Length; i++)
        {
            FieldInfo field = Fields[i];
            object fieldValue = field.GetValue(value)!;
            Span<uint> target = destination[FieldWords[i]..];
            if (IsScalar(field.FieldType)) target[0] = ScalarWord(fieldValue);
            else Of(field.FieldType).Write(fieldValue, target);
        }
    }

    public static uint ScalarWord(object value) => value switch
    {
        float f => BitConverter.SingleToUInt32Bits(f),
        int i => (uint)i,
        uint u => u,
        bool b => b ? 1u : 0u,
        Enum e => Convert.ToUInt32(Convert.ToInt64(e) & 0xFFFFFFFF),
        _ => throw new NotSupportedException($"{value.GetType().Name} is not a GPU scalar"),
    };
}
