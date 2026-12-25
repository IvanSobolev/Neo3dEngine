using System.Text;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// Writes a SPIR-V 1.5 module word by word: ids, deduplicated types and constants, and the module sections in the
/// order the spec requires (capabilities … functions). Only what <see cref="ShaderModuleCompiler"/> needs.
/// </summary>
internal sealed class SpirvBuilder
{
    // ---- Opcodes ----
    public const ushort OpName = 5, OpMemberName = 6, OpExtension = 10, OpExtInstImport = 11, OpExtInst = 12,
        OpMemoryModel = 14, OpEntryPoint = 15, OpExecutionMode = 16, OpCapability = 17,
        OpTypeVoid = 19, OpTypeBool = 20, OpTypeInt = 21, OpTypeFloat = 22, OpTypeVector = 23,
        OpTypeRuntimeArray = 29, OpTypeStruct = 30, OpTypePointer = 32, OpTypeFunction = 33,
        OpConstantTrue = 41, OpConstantFalse = 42, OpConstant = 43, OpConstantComposite = 44, OpConstantNull = 46,
        OpFunction = 54, OpFunctionEnd = 56, OpVariable = 59, OpLoad = 61, OpStore = 62, OpAccessChain = 65,
        OpDecorate = 71, OpMemberDecorate = 72, OpCompositeConstruct = 80, OpCompositeExtract = 81,
        OpConvertFToU = 109, OpConvertFToS = 110, OpConvertSToF = 111, OpConvertUToF = 112, OpBitcast = 124,
        OpSNegate = 126, OpFNegate = 127, OpIAdd = 128, OpFAdd = 129, OpISub = 130, OpFSub = 131, OpIMul = 132,
        OpFMul = 133, OpUDiv = 134, OpSDiv = 135, OpFDiv = 136, OpUMod = 137, OpSRem = 138, OpFRem = 140,
        OpIsNan = 156, OpIsInf = 157, OpLogicalEqual = 164, OpLogicalNotEqual = 165, OpLogicalOr = 166,
        OpLogicalAnd = 167, OpLogicalNot = 168, OpSelect = 169, OpIEqual = 170, OpINotEqual = 171,
        OpUGreaterThan = 172, OpSGreaterThan = 173, OpUGreaterThanEqual = 174, OpSGreaterThanEqual = 175,
        OpULessThan = 176, OpSLessThan = 177, OpULessThanEqual = 178, OpSLessThanEqual = 179,
        OpFOrdEqual = 180, OpFUnordEqual = 181, OpFOrdNotEqual = 182, OpFUnordNotEqual = 183,
        OpFOrdLessThan = 184, OpFUnordLessThan = 185, OpFOrdGreaterThan = 186, OpFUnordGreaterThan = 187,
        OpFOrdLessThanEqual = 188, OpFUnordLessThanEqual = 189, OpFOrdGreaterThanEqual = 190, OpFUnordGreaterThanEqual = 191,
        OpShiftRightLogical = 194, OpShiftRightArithmetic = 195, OpShiftLeftLogical = 196,
        OpBitwiseOr = 197, OpBitwiseXor = 198, OpBitwiseAnd = 199, OpNot = 200,
        OpLoopMerge = 246, OpSelectionMerge = 247, OpLabel = 248, OpBranch = 249, OpBranchConditional = 250,
        OpReturn = 253, OpUnreachable = 255, OpTraceRayKhr = 4445, OpTypeAccelerationStructureKhr = 5341;

    // ---- Enumerants ----
    public const uint StorageUniformConstant = 0, StorageInput = 1, StorageFunction = 7, StorageStorageBuffer = 12,
        StorageRayPayload = 5338, StorageHitAttribute = 5339, StorageIncomingRayPayload = 5342;
    public const uint DecorationBlock = 2, DecorationArrayStride = 6, DecorationBuiltIn = 11, DecorationNonWritable = 24,
        DecorationLocation = 30, DecorationBinding = 33, DecorationDescriptorSet = 34, DecorationOffset = 35;
    public const uint BuiltInPrimitiveId = 7, BuiltInWorldRayOrigin = 5321, BuiltInWorldRayDirection = 5322,
        BuiltInRayTmax = 5326, BuiltInInstanceCustomIndex = 5327;
    public const uint ExecutionModelClosestHit = 5316, ExecutionModelMiss = 5317;

    private readonly List<uint> _capabilities = [], _extensions = [], _imports = [], _memoryModel = [], _entryPoints = [],
        _executionModes = [], _debug = [], _annotations = [], _globals = [], _functions = [];
    private readonly Dictionary<string, uint> _cache = [];
    private uint _nextId = 1;

    public uint GlslStd { get; }

    public SpirvBuilder()
    {
        Emit(_capabilities, OpCapability, 1);      // Shader
        Emit(_capabilities, OpCapability, 4479);   // RayTracingKHR
        EmitWithString(_extensions, OpExtension, "SPV_KHR_ray_tracing", []);
        GlslStd = NewId();
        EmitWithString(_imports, OpExtInstImport, "GLSL.std.450", [GlslStd], prefix: true);
        Emit(_memoryModel, OpMemoryModel, 0, 1);   // Logical GLSL450
    }

    public uint NewId() => _nextId++;

    // ---- Types ----
    public uint TypeVoid() => Cached("void", id => Emit(_globals, OpTypeVoid, id));
    public uint TypeBool() => Cached("bool", id => Emit(_globals, OpTypeBool, id));
    public uint TypeInt() => Cached("int", id => Emit(_globals, OpTypeInt, id, 32, 1));
    public uint TypeFloat() => Cached("float", id => Emit(_globals, OpTypeFloat, id, 32));
    public uint TypeVector(uint component, int count) => Cached($"vec{component}x{count}", id => Emit(_globals, OpTypeVector, id, component, (uint)count));
    public uint TypeAccelerationStructure() => Cached("tlas", id => Emit(_globals, OpTypeAccelerationStructureKhr, id));
    public uint TypePointer(uint storage, uint type) => Cached($"ptr{storage}:{type}", id => Emit(_globals, OpTypePointer, id, storage, type));
    public uint TypeFunction(uint returnType) => Cached($"fn{returnType}", id => Emit(_globals, OpTypeFunction, id, returnType));

    /// <summary>Struct type; <paramref name="key"/> deduplicates (null = always a new type, e.g. buffer blocks).</summary>
    public uint TypeStruct(string? key, uint[] members)
    {
        if (key != null && _cache.TryGetValue("struct:" + key, out uint cached)) return cached;
        uint id = NewId();
        var words = new uint[members.Length + 1];
        words[0] = id;
        members.CopyTo(words, 1);
        Emit(_globals, OpTypeStruct, words);
        if (key != null) _cache["struct:" + key] = id;
        return id;
    }

    /// <summary><c>struct { int data[]; }</c> decorated as a storage buffer block (scalar words).</summary>
    public uint TypeWordBuffer()
    {
        if (_cache.TryGetValue("wordbuffer", out uint block)) return block;
        uint array = NewId();
        Emit(_globals, OpTypeRuntimeArray, array, TypeInt());
        Decorate(array, DecorationArrayStride, 4);
        block = TypeStruct(null, [array]);
        Decorate(block, DecorationBlock);
        Emit(_annotations, OpMemberDecorate, block, 0, DecorationOffset, 0);
        Emit(_annotations, OpMemberDecorate, block, 0, DecorationNonWritable);
        _cache["wordbuffer"] = block;
        return block;
    }

    // ---- Constants ----
    public uint ConstInt(int value) => Cached($"ci{value}", id => Emit(_globals, OpConstant, TypeInt(), id, (uint)value));
    public uint ConstUInt(uint value) => ConstInt((int)value);
    public uint ConstFloat(float value) => Cached($"cf{BitConverter.SingleToUInt32Bits(value)}",
        id => Emit(_globals, OpConstant, TypeFloat(), id, BitConverter.SingleToUInt32Bits(value)));
    public uint ConstBool(bool value) => Cached(value ? "ctrue" : "cfalse", id => Emit(_globals, value ? OpConstantTrue : OpConstantFalse, TypeBool(), id));
    public uint ConstNull(uint type) => Cached($"cnull{type}", id => Emit(_globals, OpConstantNull, type, id));

    public uint ConstComposite(uint type, uint[] parts)
    {
        string key = $"cc{type}:{string.Join(",", parts)}";
        return Cached(key, id =>
        {
            var words = new uint[parts.Length + 2];
            words[0] = type;
            words[1] = id;
            parts.CopyTo(words, 2);
            Emit(_globals, OpConstantComposite, words);
        });
    }

    // ---- Globals, decorations, entry points ----
    public uint GlobalVariable(uint pointerType, uint storage)
    {
        uint id = NewId();
        Emit(_globals, OpVariable, pointerType, id, storage);
        return id;
    }

    public void Decorate(uint target, uint decoration, params uint[] operands)
    {
        var words = new uint[operands.Length + 2];
        words[0] = target;
        words[1] = decoration;
        operands.CopyTo(words, 2);
        Emit(_annotations, OpDecorate, words);
    }

    public void Name(uint target, string name) => EmitWithString(_debug, OpName, name, [target], prefix: true);

    public void EntryPoint(uint executionModel, uint function, string name, IEnumerable<uint> interfaceIds)
    {
        var words = new List<uint> { executionModel, function };
        words.AddRange(StringWords(name));
        words.AddRange(interfaceIds);
        Emit(_entryPoints, OpEntryPoint, words.ToArray());
    }

    /// <summary>Appends raw function words (OpFunction … OpFunctionEnd) produced by the code generator.</summary>
    public void AddFunction(List<uint> words) => _functions.AddRange(words);

    public byte[] ToBytes()
    {
        var all = new List<uint> { 0x07230203u, 0x00010500u, 0u, _nextId, 0u };
        foreach (var section in new[] { _capabilities, _extensions, _imports, _memoryModel, _entryPoints, _executionModes, _debug, _annotations, _globals, _functions })
            all.AddRange(section);
        var bytes = new byte[all.Count * 4];
        Buffer.BlockCopy(all.ToArray(), 0, bytes, 0, bytes.Length);
        return bytes;
    }

    // ---- Encoding helpers ----
    public static void Emit(List<uint> target, ushort opcode, params uint[] operands)
    {
        target.Add(((uint)(operands.Length + 1) << 16) | opcode);
        target.AddRange(operands);
    }

    private void EmitWithString(List<uint> target, ushort opcode, string text, uint[] ids, bool prefix = false)
    {
        var words = new List<uint>();
        if (prefix) words.AddRange(ids);
        words.AddRange(StringWords(text));
        if (!prefix) words.AddRange(ids);
        Emit(target, opcode, words.ToArray());
    }

    private static uint[] StringWords(string text)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(text);
        var words = new uint[utf8.Length / 4 + 1]; // always room for the terminating zero
        Buffer.BlockCopy(utf8, 0, words, 0, utf8.Length);
        return words;
    }

    private uint Cached(string key, Action<uint> create)
    {
        if (_cache.TryGetValue(key, out uint id)) return id;
        id = NewId();
        create(id);
        _cache[key] = id;
        return id;
    }
}
