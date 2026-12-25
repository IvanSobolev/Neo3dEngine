namespace Neo3dEngine.LowLevel;

/// <summary>
/// A value on the translator's simulated IL stack: a SPIR-V id with its C# and SPIR-V types. A pointer (managed
/// reference: <c>ref</c>/<c>in</c> arguments, <c>this</c> of struct methods, <c>ldloca</c>, <c>ldflda</c>) carries the
/// pointee types and its storage class. <see cref="Null"/> stands for a <c>null</c> class reference (the CPU tracer
/// fields that do not exist on the GPU).
/// </summary>
internal readonly record struct IrValue(uint Id, Type ClrType, uint SpirvType, bool IsPointer = false, uint Storage = 0)
{
    public static readonly IrValue Null = new(0, typeof(object), 0);

    public bool IsNull => Id == 0;
}
