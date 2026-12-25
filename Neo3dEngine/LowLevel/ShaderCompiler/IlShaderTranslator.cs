using System.Reflection;
using System.Reflection.Emit;
using static Neo3dEngine.LowLevel.SpirvBuilder;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// Translates a C# entry method (and everything it calls) from IL into one SPIR-V function. Every call is inlined,
/// so the result is a single control flow graph of <see cref="IrBlock"/>s that <see cref="CfgStructurizer"/> turns
/// into structured SPIR-V. Supported: the shader authoring rules of <see cref="ISurfaceShader"/> — float/int/uint/bool
/// math, structs (fields become struct members, <c>ref</c>/<c>in</c>/<c>this</c> become pointers), static readonly
/// struct constants, loops and branches, generic shader structs called through constrained interface calls,
/// <see cref="MathF"/>/<see cref="Math"/>/<see cref="BitConverter"/> and <see cref="GpuIntrinsics"/>. CPU-only engine
/// intrinsics are swapped for their <see cref="GpuShaderRuntime"/> versions. Anything else throws
/// <see cref="NotSupportedException"/> naming the method.
/// </summary>
internal sealed class IlShaderTranslator
{
    private const int MaxInlineDepth = 48;
    private const uint RayFlagOpaque = 1, RayFlagTerminateOnFirstHit = 4, RayFlagSkipClosestHit = 8, RayFlagCullBackFacing = 16;
    private const int SceneBinding = 2, GeometryBinding = 3;

    private static readonly Dictionary<short, OpCode> OpCodeTable = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(o => o.Value);

    private static readonly Lazy<Dictionary<(Module, int), MethodInfo>> Replacements = new(BuildReplacements);

    private readonly SpirvBuilder _b;
    private readonly List<IrBlock> _blocks = [];
    private readonly List<uint> _variables = [];
    private readonly Dictionary<Type, uint> _types = [];
    private readonly Dictionary<(int, uint), IrValue> _spills = [];
    private readonly List<MethodBase> _inlineStack = [];
    private readonly HashSet<uint> _interface = [];
    private readonly Dictionary<uint, uint> _builtins = [];
    private IrBlock _current = null!;
    private uint _sceneBuffer, _geometryBuffer, _tlas, _incoming, _radiance, _shadow, _hitAttribute, _payloadType;

    public IlShaderTranslator(SpirvBuilder builder) => _b = builder;

    /// <summary>Global variables the entry point uses (the <c>OpEntryPoint</c> interface).</summary>
    public IEnumerable<uint> Interface => _interface;

    private uint Int => _b.TypeInt();
    private uint Float => _b.TypeFloat();
    private uint Bool => _b.TypeBool();

    // =====================================================================================================
    // Entry
    // =====================================================================================================

    /// <summary>Translates <paramref name="entry"/> (static, no parameters, void) into a SPIR-V function; returns its id.</summary>
    public uint CompileEntry(MethodInfo entry)
    {
        if (!entry.IsStatic || entry.GetParameters().Length != 0 || entry.ReturnType != typeof(void))
            throw new NotSupportedException($"{entry.Name}: an entry point must be static, parameterless and return void");

        IrBlock first = NewBlock();
        _current = first;
        var frame = new Frame(entry) { IsEntry = true };
        SetupLocals(frame);
        TranslateBody(frame);

        List<IrBlock> order = CfgStructurizer.Run(first, _blocks, NewBlock, NewIntVariable, _b);

        uint function = _b.NewId();
        var words = new List<uint>();
        uint voidType = _b.TypeVoid();
        Emit(words, OpFunction, voidType, function, 0, _b.TypeFunction(voidType));
        foreach (IrBlock block in order)
        {
            Emit(words, OpLabel, block.Label);
            if (block == first) words.AddRange(_variables);
            words.AddRange(block.Body);
            if (block.Continue != null) Emit(words, OpLoopMerge, block.Merge!.Label, block.Continue.Label, 0);
            else if (block.Terminator == IrTerminator.Conditional) Emit(words, OpSelectionMerge, block.Merge!.Label, 0);

            switch (block.Terminator)
            {
                case IrTerminator.Branch: Emit(words, OpBranch, block.Target!.Label); break;
                case IrTerminator.Conditional: Emit(words, OpBranchConditional, block.Condition, block.Target!.Label, block.FalseTarget!.Label); break;
                case IrTerminator.Return: Emit(words, OpReturn); break;
                default: Emit(words, OpUnreachable); break;
            }
        }
        Emit(words, OpFunctionEnd);
        _b.AddFunction(words);
        return function;
    }

    // =====================================================================================================
    // Frames and IL blocks
    // =====================================================================================================

    private sealed class Frame(MethodBase method)
    {
        public MethodBase Method { get; } = method;
        public Type[] TypeArgs { get; } = method.DeclaringType is { IsGenericType: true } t ? t.GetGenericArguments() : [];
        public Type[] MethodArgs { get; } = method is MethodInfo { IsGenericMethod: true } m ? m.GetGenericArguments() : [];
        public IrValue[] Args = [];
        public bool[] ArgByRef = [];
        public IrValue[] Locals = [];
        public IrBlock? Continuation;
        public IrValue ReturnVar;
        public bool IsEntry;
        public Type? Constrained;
    }

    private readonly record struct IlInstruction(int Offset, OpCode Code, long Operand, int[]? Targets, int Next);

    private void SetupLocals(Frame frame)
    {
        MethodBody body = frame.Method.GetMethodBody() ?? throw Unsupported(frame.Method, "has no IL body");
        var locals = new IrValue[body.LocalVariables.Count];
        foreach (LocalVariableInfo local in body.LocalVariables)
        {
            Type type = Substitute(local.LocalType, frame);
            if (type.IsByRef || local.IsPinned) throw Unsupported(frame.Method, "uses ref locals");
            if (!type.IsValueType) { locals[local.LocalIndex] = IrValue.Null; continue; }
            IrValue variable = Variable(type);
            Store(variable, new IrValue(_b.ConstNull(SpirvType(type)), type, SpirvType(type))); // C# zero-initializes locals
            locals[local.LocalIndex] = variable;
        }
        frame.Locals = locals;
    }

    private void TranslateBody(Frame frame)
    {
        MethodBody body = frame.Method.GetMethodBody()!;
        if (body.ExceptionHandlingClauses.Count > 0) throw Unsupported(frame.Method, "uses try/catch/finally");
        List<IlInstruction> code = Decode(body.GetILAsByteArray()!, frame.Method);
        var indexOf = new Dictionary<int, int>();
        for (int i = 0; i < code.Count; i++) indexOf[code[i].Offset] = i;

        var leaders = new HashSet<int> { 0 };
        foreach (IlInstruction ins in code)
        {
            if (ins.Targets != null) foreach (int t in ins.Targets) leaders.Add(t);
            FlowControl flow = ins.Code.FlowControl;
            if (flow is FlowControl.Branch or FlowControl.Cond_Branch or FlowControl.Return or FlowControl.Throw) leaders.Add(ins.Next);
        }

        var blocks = new Dictionary<int, IrBlock>();
        var entryStacks = new Dictionary<int, List<IrValue>>();
        var pending = new Queue<int>();
        var done = new HashSet<int>();
        IrBlock BlockAt(int offset) => blocks.TryGetValue(offset, out IrBlock? b) ? b : blocks[offset] = NewBlock();

        var ctx = new BodyContext(frame, BlockAt, entryStacks, pending);
        entryStacks[0] = [];
        _current.Branch(BlockAt(0));
        pending.Enqueue(0);

        while (pending.Count > 0)
        {
            int start = pending.Dequeue();
            if (!done.Add(start)) continue;
            _current = BlockAt(start);
            var stack = new List<IrValue>();
            List<IrValue> entry = entryStacks[start];
            for (int i = 0; i < entry.Count; i++)
                stack.Add(entry[i].IsNull || entry[i].IsPointer ? entry[i] : Load(SpillVariable(i, entry[i].ClrType)));

            for (int i = indexOf[start]; ; i++)
            {
                if (i >= code.Count) throw Unsupported(frame.Method, "falls off the end of its IL");
                IlInstruction ins = code[i];
                if (ins.Offset != start && leaders.Contains(ins.Offset))
                {
                    Spill(ctx, stack, ins.Offset);
                    _current.Branch(BlockAt(ins.Offset));
                    break;
                }
                if (Execute(ctx, ins, stack)) break;
            }
        }
    }

    private sealed record BodyContext(Frame Frame, Func<int, IrBlock> BlockAt, Dictionary<int, List<IrValue>> EntryStacks, Queue<int> Pending);

    /// <summary>Stores the stack into the spill variables at a block boundary and registers it as the target's entry stack.</summary>
    private void Spill(BodyContext ctx, List<IrValue> stack, params int[] targets)
    {
        var shape = new List<IrValue>(stack.Count);
        for (int i = 0; i < stack.Count; i++)
        {
            IrValue value = stack[i];
            if (value.IsPointer) { shape.Add(value); continue; } // same address on every path (e.g. `this` across a ?:), passed as is
            if (value.IsNull) { shape.Add(IrValue.Null); continue; }
            Type type = value.SpirvType == Bool ? typeof(int) : value.ClrType;
            Store(SpillVariable(i, type), value);
            shape.Add(new IrValue(1, type, SpirvType(type)));
        }
        foreach (int target in targets)
        {
            if (ctx.EntryStacks.TryGetValue(target, out List<IrValue>? existing))
            {
                if (existing.Count != shape.Count) throw Unsupported(ctx.Frame.Method, "has inconsistent stack depths");
                for (int i = 0; i < shape.Count; i++)
                    if ((existing[i].IsPointer || shape[i].IsPointer) && existing[i] != shape[i])
                        throw Unsupported(ctx.Frame.Method, "merges different references on the stack (ref ?: is not supported)");
                continue;
            }
            ctx.EntryStacks[target] = shape;
            ctx.Pending.Enqueue(target);
        }
    }

    private IrValue SpillVariable(int depth, Type type)
    {
        uint spirv = SpirvType(type);
        if (!_spills.TryGetValue((depth, spirv), out IrValue variable)) _spills[(depth, spirv)] = variable = Variable(type);
        return variable;
    }

    // =====================================================================================================
    // Instructions
    // =====================================================================================================

    /// <returns>True when the instruction ends the IL block (branch, return, throw).</returns>
    private bool Execute(BodyContext ctx, IlInstruction ins, List<IrValue> stack)
    {
        Frame frame = ctx.Frame;
        string name = ins.Code.Name!;
        switch (name)
        {
            case "nop": case "readonly.": case "tail.": case "volatile.": case "unaligned.": case "break":
                return false;
            case "constrained.":
                frame.Constrained = frame.Method.Module.ResolveType((int)ins.Operand, frame.TypeArgs, frame.MethodArgs);
                return false;

            // ---- Arguments and locals ----
            case "ldarg.0": case "ldarg.1": case "ldarg.2": case "ldarg.3":
                stack.Add(LoadArg(frame, name[^1] - '0')); return false;
            case "ldarg.s": case "ldarg": stack.Add(LoadArg(frame, (int)ins.Operand)); return false;
            case "ldarga.s": case "ldarga":
            {
                int n = (int)ins.Operand;
                if (frame.ArgByRef[n]) throw Unsupported(frame.Method, "takes the address of a ref parameter");
                stack.Add(frame.Args[n]);
                return false;
            }
            case "starg.s": case "starg":
            {
                int n = (int)ins.Operand;
                IrValue value = Pop(stack);
                if (frame.ArgByRef[n]) throw Unsupported(frame.Method, "assigns a ref parameter");
                if (!frame.Args[n].IsNull) Store(frame.Args[n], value);
                return false;
            }
            case "ldloc.0": case "ldloc.1": case "ldloc.2": case "ldloc.3":
                stack.Add(LoadLocal(frame, name[^1] - '0')); return false;
            case "ldloc.s": case "ldloc": stack.Add(LoadLocal(frame, (int)ins.Operand)); return false;
            case "stloc.0": case "stloc.1": case "stloc.2": case "stloc.3":
                StoreLocal(frame, name[^1] - '0', Pop(stack)); return false;
            case "stloc.s": case "stloc": StoreLocal(frame, (int)ins.Operand, Pop(stack)); return false;
            case "ldloca.s": case "ldloca": stack.Add(frame.Locals[(int)ins.Operand]); return false;

            // ---- Constants ----
            case "ldc.i4.m1": stack.Add(IntConst(-1)); return false;
            case "ldc.i4.0": case "ldc.i4.1": case "ldc.i4.2": case "ldc.i4.3": case "ldc.i4.4":
            case "ldc.i4.5": case "ldc.i4.6": case "ldc.i4.7": case "ldc.i4.8":
                stack.Add(IntConst(name[^1] - '0')); return false;
            case "ldc.i4.s": case "ldc.i4": stack.Add(IntConst((int)ins.Operand)); return false;
            case "ldc.r4": stack.Add(FloatConst(BitConverter.Int32BitsToSingle((int)ins.Operand))); return false;
            case "ldc.r8": stack.Add(FloatConst((float)BitConverter.Int64BitsToDouble(ins.Operand))); return false;
            case "ldnull": stack.Add(IrValue.Null); return false;

            case "dup": stack.Add(stack[^1]); return false;
            case "pop": Pop(stack); return false;

            // ---- Arithmetic ----
            case "add": case "add.ovf": case "add.ovf.un": Binary(stack, OpFAdd, OpIAdd); return false;
            case "sub": case "sub.ovf": case "sub.ovf.un": Binary(stack, OpFSub, OpISub); return false;
            case "mul": case "mul.ovf": case "mul.ovf.un": Binary(stack, OpFMul, OpIMul); return false;
            case "div": Binary(stack, OpFDiv, OpSDiv); return false;
            case "div.un": Binary(stack, OpFDiv, OpUDiv); return false;
            case "rem": Binary(stack, OpFRem, OpSRem); return false;
            case "rem.un": Binary(stack, OpFRem, OpUMod); return false;
            case "and": Bitwise(stack, OpBitwiseAnd, OpLogicalAnd); return false;
            case "or": Bitwise(stack, OpBitwiseOr, OpLogicalOr); return false;
            case "xor": Bitwise(stack, OpBitwiseXor, OpLogicalNotEqual); return false;
            case "shl": Shift(stack, OpShiftLeftLogical); return false;
            case "shr": Shift(stack, OpShiftRightArithmetic); return false;
            case "shr.un": Shift(stack, OpShiftRightLogical); return false;
            case "neg":
            {
                IrValue v = Pop(stack);
                stack.Add(IsFloat(v) ? Value(Op(OpFNegate, Float, v.Id), typeof(float)) : Value(Op(OpSNegate, Int, AsInt(v).Id), typeof(int)));
                return false;
            }
            case "not":
            {
                IrValue v = Pop(stack);
                stack.Add(v.SpirvType == Bool ? Value(Op(OpLogicalNot, Bool, v.Id), typeof(bool)) : Value(Op(OpNot, Int, AsInt(v).Id), v.ClrType));
                return false;
            }

            // ---- Conversions ----
            case "conv.i4": case "conv.i": case "conv.ovf.i4": case "conv.ovf.i": case "conv.ovf.i4.un":
                stack.Add(ToInt(Pop(stack), signed: true)); return false;
            case "conv.u4": case "conv.u": case "conv.ovf.u4": case "conv.ovf.u4.un": case "conv.ovf.u": case "conv.ovf.u.un":
                stack.Add(ToInt(Pop(stack), signed: false)); return false;
            case "conv.r4": case "conv.r8":
            {
                IrValue v = Pop(stack);
                stack.Add(IsFloat(v) ? v : Value(Op(OpConvertSToF, Float, AsInt(v).Id), typeof(float)));
                return false;
            }
            case "conv.r.un":
            {
                IrValue v = Pop(stack);
                stack.Add(IsFloat(v) ? v : Value(Op(OpConvertUToF, Float, AsInt(v).Id), typeof(float)));
                return false;
            }
            case "conv.u1": case "conv.u2":
            {
                IrValue v = ToInt(Pop(stack), signed: false);
                stack.Add(Value(Op(OpBitwiseAnd, Int, v.Id, _b.ConstInt(name == "conv.u1" ? 0xFF : 0xFFFF)), typeof(int)));
                return false;
            }
            case "conv.i1": case "conv.i2":
            {
                IrValue v = ToInt(Pop(stack), signed: true);
                uint shift = _b.ConstInt(name == "conv.i1" ? 24 : 16);
                uint up = Op(OpShiftLeftLogical, Int, v.Id, shift);
                stack.Add(Value(Op(OpShiftRightArithmetic, Int, up, shift), typeof(int)));
                return false;
            }

            // ---- Comparisons ----
            case "ceq": Compare(stack, OpFOrdEqual, OpIEqual, OpIEqual); return false;
            case "cgt": Compare(stack, OpFOrdGreaterThan, OpSGreaterThan, OpSGreaterThan); return false;
            case "cgt.un":
                if (stack[^1].IsNull || stack[^2].IsNull) throw Unsupported(frame.Method, "compares class references");
                Compare(stack, OpFUnordGreaterThan, OpUGreaterThan, OpUGreaterThan); return false;
            case "clt": Compare(stack, OpFOrdLessThan, OpSLessThan, OpSLessThan); return false;
            case "clt.un": Compare(stack, OpFUnordLessThan, OpULessThan, OpULessThan); return false;

            // ---- Branches ----
            case "br": case "br.s":
                Spill(ctx, stack, ins.Targets![0]);
                _current.Branch(ctx.BlockAt(ins.Targets[0]));
                return true;
            case "brfalse": case "brfalse.s": case "brtrue": case "brtrue.s":
            {
                IrValue v = Pop(stack);
                uint condition = AsBool(v).Id;
                Spill(ctx, stack, ins.Targets![0], ins.Next);
                bool onTrue = name.StartsWith("brtrue", StringComparison.Ordinal);
                IrBlock target = ctx.BlockAt(ins.Targets[0]), next = ctx.BlockAt(ins.Next);
                _current.Conditional(condition, onTrue ? target : next, onTrue ? next : target);
                return true;
            }
            case "beq": case "beq.s": return CompareBranch(ctx, ins, stack, OpFOrdEqual, OpIEqual, OpIEqual);
            case "bne.un": case "bne.un.s": return CompareBranch(ctx, ins, stack, OpFUnordNotEqual, OpINotEqual, OpINotEqual);
            case "bge": case "bge.s": return CompareBranch(ctx, ins, stack, OpFOrdGreaterThanEqual, OpSGreaterThanEqual, OpSGreaterThanEqual);
            case "bge.un": case "bge.un.s": return CompareBranch(ctx, ins, stack, OpFUnordGreaterThanEqual, OpUGreaterThanEqual, OpUGreaterThanEqual);
            case "bgt": case "bgt.s": return CompareBranch(ctx, ins, stack, OpFOrdGreaterThan, OpSGreaterThan, OpSGreaterThan);
            case "bgt.un": case "bgt.un.s": return CompareBranch(ctx, ins, stack, OpFUnordGreaterThan, OpUGreaterThan, OpUGreaterThan);
            case "ble": case "ble.s": return CompareBranch(ctx, ins, stack, OpFOrdLessThanEqual, OpSLessThanEqual, OpSLessThanEqual);
            case "ble.un": case "ble.un.s": return CompareBranch(ctx, ins, stack, OpFUnordLessThanEqual, OpULessThanEqual, OpULessThanEqual);
            case "blt": case "blt.s": return CompareBranch(ctx, ins, stack, OpFOrdLessThan, OpSLessThan, OpSLessThan);
            case "blt.un": case "blt.un.s": return CompareBranch(ctx, ins, stack, OpFUnordLessThan, OpULessThan, OpULessThan);
            case "switch":
            {
                IrValue v = AsInt(Pop(stack));
                int[] targets = ins.Targets!;
                Spill(ctx, stack, [.. targets, ins.Next]);
                for (int i = 0; i < targets.Length; i++)
                {
                    uint equal = Op(OpIEqual, Bool, v.Id, _b.ConstInt(i));
                    IrBlock next = i == targets.Length - 1 ? ctx.BlockAt(ins.Next) : NewBlock();
                    _current.Conditional(equal, ctx.BlockAt(targets[i]), next);
                    _current = next;
                }
                return true;
            }
            case "ret":
            {
                if (frame.IsEntry) { _current.Return(); return true; }
                if (frame.Method is MethodInfo { ReturnType: var rt } && rt != typeof(void)) Store(frame.ReturnVar, Pop(stack));
                _current.Branch(frame.Continuation!);
                return true;
            }
            case "throw":
                _current.Unreachable();
                return true;

            // ---- Calls ----
            case "call": case "callvirt": case "newobj":
            {
                MethodBase method = frame.Method.Module.ResolveMethod((int)ins.Operand, frame.TypeArgs, frame.MethodArgs)!;
                Type? constrained = frame.Constrained;
                frame.Constrained = null;
                Call(stack, method, constrained, name == "newobj", frame.Method);
                return false;
            }

            // ---- Fields and indirect access ----
            case "ldfld":
            {
                FieldInfo field = ResolveField(frame, ins);
                IrValue target = Pop(stack);
                if (!field.FieldType.IsValueType) { stack.Add(IrValue.Null); return false; }
                if (target.IsNull) throw Unsupported(frame.Method, $"reads {field.Name} of a class");
                stack.Add(target.IsPointer ? Load(FieldPointer(target, field)) : Extract(target, field));
                return false;
            }
            case "ldflda":
            {
                FieldInfo field = ResolveField(frame, ins);
                IrValue target = Pop(stack);
                if (!target.IsPointer) target = Spilled(target);
                stack.Add(FieldPointer(target, field));
                return false;
            }
            case "stfld":
            {
                FieldInfo field = ResolveField(frame, ins);
                IrValue value = Pop(stack), target = Pop(stack);
                if (!field.FieldType.IsValueType) return false; // CPU-only class reference: does not exist on the GPU
                if (!target.IsPointer) throw Unsupported(frame.Method, $"writes {field.Name} of a value");
                Store(FieldPointer(target, field), value);
                return false;
            }
            case "ldsfld":
            {
                FieldInfo field = ResolveField(frame, ins);
                if (field.IsLiteral) stack.Add(Constant(field.GetRawConstantValue(), field.FieldType));
                else if (field.IsInitOnly) stack.Add(Constant(field.GetValue(null), field.FieldType));
                else throw Unsupported(frame.Method, $"reads the mutable static field {field.DeclaringType?.Name}.{field.Name}");
                return false;
            }
            case "ldobj": case "ldind.i4": case "ldind.u4": case "ldind.r4": case "ldind.i1": case "ldind.u1":
            case "ldind.i2": case "ldind.u2": case "ldind.i":
            {
                IrValue pointer = Pop(stack);
                if (!pointer.IsPointer) throw Unsupported(frame.Method, $"{name} without an address");
                stack.Add(Load(pointer));
                return false;
            }
            case "stobj": case "stind.i4": case "stind.r4": case "stind.i1": case "stind.i2": case "stind.i":
            {
                IrValue value = Pop(stack), pointer = Pop(stack);
                if (!pointer.IsPointer) throw Unsupported(frame.Method, $"{name} without an address");
                Store(pointer, value);
                return false;
            }
            case "initobj":
            {
                IrValue pointer = Pop(stack);
                if (!pointer.IsPointer) throw Unsupported(frame.Method, "initobj without an address");
                Store(pointer, new IrValue(_b.ConstNull(pointer.SpirvType), pointer.ClrType, pointer.SpirvType));
                return false;
            }
        }
        throw Unsupported(frame.Method, $"uses the IL instruction {name} (allocations, arrays, strings, boxing and exceptions are not allowed in shaders)");
    }

    private bool CompareBranch(BodyContext ctx, IlInstruction ins, List<IrValue> stack, ushort floatOp, ushort intOp, ushort boolFallback)
    {
        Compare(stack, floatOp, intOp, boolFallback);
        uint condition = Pop(stack).Id;
        Spill(ctx, stack, ins.Targets![0], ins.Next);
        _current.Conditional(condition, ctx.BlockAt(ins.Targets[0]), ctx.BlockAt(ins.Next));
        return true;
    }

    private IrValue LoadArg(Frame frame, int index)
    {
        IrValue arg = frame.Args[index];
        if (arg.IsNull || frame.ArgByRef[index]) return arg;
        return Load(arg);
    }

    private IrValue LoadLocal(Frame frame, int index) => frame.Locals[index].IsNull ? IrValue.Null : Load(frame.Locals[index]);

    private void StoreLocal(Frame frame, int index, IrValue value)
    {
        if (!frame.Locals[index].IsNull) Store(frame.Locals[index], value);
    }

    private FieldInfo ResolveField(Frame frame, IlInstruction ins)
        => frame.Method.Module.ResolveField((int)ins.Operand, frame.TypeArgs, frame.MethodArgs)!;

    // =====================================================================================================
    // Calls and inlining
    // =====================================================================================================

    private void Call(List<IrValue> stack, MethodBase method, Type? constrained, bool newObject, MethodBase caller)
    {
        if (newObject)
        {
            Type type = method.DeclaringType!;
            if (!type.IsValueType) throw Unsupported(caller, $"allocates a {type.Name} (class)");
            List<IrValue> ctorArgs = PopArgs(stack, method.GetParameters().Length);
            IrValue temp = Variable(type);
            Store(temp, new IrValue(_b.ConstNull(SpirvType(type)), type, SpirvType(type)));
            ctorArgs.Insert(0, temp);
            Inline(method, ctorArgs);
            stack.Add(Load(temp));
            return;
        }

        List<IrValue> args = PopArgs(stack, method.GetParameters().Length + (method.IsStatic ? 0 : 1));
        MethodBase target = method;
        if (constrained != null && !method.IsStatic) target = ResolveConstrained(constrained, method, caller);
        else if (method.DeclaringType is { IsInterface: true }) throw Unsupported(caller, $"calls {method.Name} through an interface (virtual call)");

        if (Replacements.Value.TryGetValue((target.Module, target.MetadataToken), out MethodInfo? replacement)) target = replacement;

        if (TryIntrinsic(target, args, out IrValue result, caller))
        {
            if (target is MethodInfo { ReturnType: var rt } && rt != typeof(void)) stack.Add(result);
            return;
        }

        IrValue? returned = Inline(target, args);
        if (returned is { } value) stack.Add(value);
    }

    private static List<IrValue> PopArgs(List<IrValue> stack, int count)
    {
        if (stack.Count < count) throw new InvalidOperationException("IL stack underflow");
        var args = stack.GetRange(stack.Count - count, count);
        stack.RemoveRange(stack.Count - count, count);
        return args;
    }

    private static MethodBase ResolveConstrained(Type constrained, MethodBase method, MethodBase caller)
    {
        Type declaring = method.DeclaringType!;
        if (!constrained.IsValueType) throw Unsupported(caller, $"calls {method.Name} on the class {constrained.Name}");
        if (declaring.IsInterface)
        {
            InterfaceMapping map = constrained.GetInterfaceMap(declaring);
            for (int i = 0; i < map.InterfaceMethods.Length; i++)
            {
                if (map.InterfaceMethods[i].MetadataToken != method.MetadataToken) continue;
                MethodInfo implementation = map.TargetMethods[i];
                if (implementation.IsGenericMethodDefinition) implementation = implementation.MakeGenericMethod(method.GetGenericArguments());
                return implementation;
            }
            throw Unsupported(caller, $"{constrained.Name} does not implement {declaring.Name}.{method.Name}");
        }
        if (declaring == constrained) return method;
        throw Unsupported(caller, $"calls the virtual {declaring.Name}.{method.Name} on {constrained.Name}");
    }

    /// <summary>Translates <paramref name="method"/> in place; returns its result, if any.</summary>
    private IrValue? Inline(MethodBase method, List<IrValue> args)
    {
        if (_inlineStack.Any(m => m.Module == method.Module && m.MetadataToken == method.MetadataToken && SameGenerics(m, method)))
            throw Unsupported(method, "is recursive");
        if (_inlineStack.Count >= MaxInlineDepth) throw Unsupported(method, "nests calls too deeply");
        if (method.GetMethodBody() == null) throw Unsupported(method, "has no IL body (extern or abstract)");

        var frame = new Frame(method);
        ParameterInfo[] parameters = method.GetParameters();
        int offset = method.IsStatic ? 0 : 1;
        frame.Args = new IrValue[args.Count];
        frame.ArgByRef = new bool[args.Count];
        for (int i = 0; i < args.Count; i++)
        {
            IrValue arg = args[i];
            Type type = i < offset ? method.DeclaringType! : parameters[i - offset].ParameterType;
            bool byRef = i < offset ? type.IsValueType : type.IsByRef;
            Type valueType = type.IsByRef ? type.GetElementType()! : type;

            if (!valueType.IsValueType)
            {
                if (!arg.IsNull) throw Unsupported(method, $"takes the class {valueType.Name}");
                frame.Args[i] = IrValue.Null;
            }
            else if (byRef)
            {
                frame.Args[i] = arg.IsPointer ? arg : Spilled(arg);
                frame.ArgByRef[i] = true;
            }
            else
            {
                IrValue variable = Variable(valueType);
                Store(variable, arg.IsPointer ? Load(arg) : arg);
                frame.Args[i] = variable;
            }
        }
        SetupLocals(frame);

        Type returnType = method is MethodInfo info ? info.ReturnType : typeof(void);
        if (returnType.IsByRef) throw Unsupported(method, "returns a reference");
        if (returnType != typeof(void))
        {
            if (!returnType.IsValueType) throw Unsupported(method, $"returns the class {returnType.Name}");
            frame.ReturnVar = Variable(returnType);
        }
        frame.Continuation = NewBlock();

        _inlineStack.Add(method);
        TranslateBody(frame);
        _inlineStack.RemoveAt(_inlineStack.Count - 1);

        _current = frame.Continuation;
        return returnType == typeof(void) ? null : Load(frame.ReturnVar);
    }

    private static bool SameGenerics(MethodBase a, MethodBase b)
        => a.DeclaringType == b.DeclaringType
           && (a is not MethodInfo { IsGenericMethod: true } ma || b is not MethodInfo { IsGenericMethod: true } mb
               || ma.GetGenericArguments().SequenceEqual(mb.GetGenericArguments()));

    private static Type Substitute(Type type, Frame frame)
    {
        if (type.IsByRef) return Substitute(type.GetElementType()!, frame).MakeByRefType();
        if (type.IsGenericParameter)
            return type.DeclaringMethod != null ? frame.MethodArgs[type.GenericParameterPosition] : frame.TypeArgs[type.GenericParameterPosition];
        if (type.IsGenericType && type.ContainsGenericParameters)
            return type.GetGenericTypeDefinition().MakeGenericType(type.GetGenericArguments().Select(t => Substitute(t, frame)).ToArray());
        return type;
    }

    /// <summary>CPU-only engine intrinsics and the GPU code that replaces them.</summary>
    private static Dictionary<(Module, int), MethodInfo> BuildReplacements()
    {
        var map = new Dictionary<(Module, int), MethodInfo>();
        void Add(MethodBase original, string replacement)
        {
            MethodInfo target = typeof(GpuShaderRuntime).GetMethod(replacement, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                                ?? throw new MissingMethodException(nameof(GpuShaderRuntime), replacement);
            map[(original.Module, original.MetadataToken)] = target;
        }
        Add(typeof(SurfaceData).GetMethod(nameof(SurfaceData.TraceRay))!, nameof(GpuShaderRuntime.TraceRay));
        Add(typeof(SurfaceData).GetMethod(nameof(SurfaceData.Occluded))!, nameof(GpuShaderRuntime.Occluded));
        Add(typeof(LightSample).GetMethod(nameof(LightSample.Visibility))!, nameof(GpuShaderRuntime.Visibility));
        Add(typeof(Texture2D).GetMethod(nameof(Texture2D.Sample))!, nameof(GpuShaderRuntime.Sample));
        Add(typeof(Texture2D).GetProperty(nameof(Texture2D.Width))!.GetMethod!, nameof(GpuShaderRuntime.TextureWidth));
        Add(typeof(Texture2D).GetProperty(nameof(Texture2D.Height))!.GetMethod!, nameof(GpuShaderRuntime.TextureHeight));
        return map;
    }

    // =====================================================================================================
    // Intrinsics
    // =====================================================================================================

    private bool TryIntrinsic(MethodBase method, List<IrValue> args, out IrValue result, MethodBase caller)
    {
        result = default;
        Type? type = method.DeclaringType;
        if (type == typeof(MathF) || type == typeof(Math)) { result = MathIntrinsic(method, args, caller); return true; }
        if (type == typeof(BitConverter))
        {
            IrValue v = args[0];
            result = method.Name switch
            {
                nameof(BitConverter.SingleToUInt32Bits) => Value(Op(OpBitcast, Int, v.Id), typeof(uint)),
                nameof(BitConverter.SingleToInt32Bits) => Value(Op(OpBitcast, Int, v.Id), typeof(int)),
                nameof(BitConverter.UInt32BitsToSingle) or nameof(BitConverter.Int32BitsToSingle) => Value(Op(OpBitcast, Float, AsInt(v).Id), typeof(float)),
                _ => throw Unsupported(caller, $"calls BitConverter.{method.Name}"),
            };
            return true;
        }
        if (type == typeof(float) && method.IsStatic)
        {
            IrValue v = args[0];
            switch (method.Name)
            {
                case nameof(float.IsNaN): result = Value(Op(OpIsNan, Bool, v.Id), typeof(bool)); return true;
                case nameof(float.IsInfinity): result = Value(Op(OpIsInf, Bool, v.Id), typeof(bool)); return true;
                case nameof(float.IsFinite):
                    uint bad = Op(OpLogicalOr, Bool, Op(OpIsNan, Bool, v.Id), Op(OpIsInf, Bool, v.Id));
                    result = Value(Op(OpLogicalNot, Bool, bad), typeof(bool));
                    return true;
            }
            throw Unsupported(caller, $"calls float.{method.Name}");
        }
        if (type == typeof(GpuIntrinsics)) { result = GpuIntrinsic(method, args); return true; }
        return false;
    }

    private IrValue MathIntrinsic(MethodBase method, List<IrValue> args, MethodBase caller)
    {
        Type operand = method.GetParameters()[0].ParameterType;
        bool isFloat = operand == typeof(float), isInt = operand == typeof(int), isUInt = operand == typeof(uint);
        if (!isFloat && !isInt && !isUInt) throw Unsupported(caller, $"calls {method.DeclaringType!.Name}.{method.Name}({operand.Name}) (use float math)");

        uint resultType = isFloat ? Float : Int;
        Type resultClr = isFloat ? typeof(float) : operand;
        uint[] ops = args.Select(a => isFloat ? a.Id : AsInt(a).Id).ToArray();
        uint Ext(uint instruction) => ExtInst(resultType, instruction, ops);

        switch (method.Name)
        {
            case "Sqrt" when isFloat: return Value(Ext(31), resultClr);
            case "Sin" when isFloat: return Value(Ext(13), resultClr);
            case "Cos" when isFloat: return Value(Ext(14), resultClr);
            case "Tan" when isFloat: return Value(Ext(15), resultClr);
            case "Asin" when isFloat: return Value(Ext(16), resultClr);
            case "Acos" when isFloat: return Value(Ext(17), resultClr);
            case "Atan" when isFloat: return Value(Ext(18), resultClr);
            case "Atan2" when isFloat: return Value(Ext(25), resultClr);
            case "Pow" when isFloat: return Value(Ext(26), resultClr);
            case "Exp" when isFloat: return Value(Ext(27), resultClr);
            case "Log" when isFloat && args.Count == 1: return Value(Ext(28), resultClr);
            case "Log2" when isFloat: return Value(Ext(30), resultClr);
            case "Floor" when isFloat: return Value(Ext(8), resultClr);
            case "Ceiling" when isFloat: return Value(Ext(9), resultClr);
            case "Round" when isFloat && args.Count == 1: return Value(Ext(2), resultClr); // banker's rounding = RoundEven
            case "Truncate" when isFloat: return Value(Ext(3), resultClr);
            case "FusedMultiplyAdd" when isFloat: return Value(Ext(50), resultClr);
            case "Abs": return Value(Ext(isFloat ? 4u : 5u), resultClr);
            case "Min": return Value(Ext(isFloat ? 37u : isUInt ? 38u : 39u), resultClr);
            case "Max": return Value(Ext(isFloat ? 40u : isUInt ? 41u : 42u), resultClr);
            case "Clamp": return Value(Ext(isFloat ? 43u : isUInt ? 44u : 45u), resultClr);
            case "Sign":
                return isFloat ? Value(Op(OpConvertFToS, Int, Ext(6)), typeof(int)) : Value(Ext(7), typeof(int));
        }
        throw Unsupported(caller, $"calls {method.DeclaringType!.Name}.{method.Name}");
    }

    private uint ExtInst(uint resultType, uint instruction, params uint[] operands)
    {
        var words = new uint[operands.Length + 2];
        words[0] = _b.GlslStd;
        words[1] = instruction;
        operands.CopyTo(words, 2);
        return Op(OpExtInst, resultType, words);
    }

    private IrValue GpuIntrinsic(MethodBase method, List<IrValue> args)
    {
        switch (method.Name)
        {
            case nameof(GpuIntrinsics.SceneInt): return Value(LoadWord(SceneBuffer(), AsInt(args[0]).Id), typeof(int));
            case nameof(GpuIntrinsics.SceneFloat): return Value(Op(OpBitcast, Float, LoadWord(SceneBuffer(), AsInt(args[0]).Id)), typeof(float));
            case nameof(GpuIntrinsics.SceneLoad): return LoadStruct(method.GetGenericArguments()[0], SceneBuffer(), AsInt(args[0]).Id);
            case nameof(GpuIntrinsics.GeometryInt): return Value(LoadWord(GeometryBuffer(), AsInt(args[0]).Id), typeof(int));
            case nameof(GpuIntrinsics.GeometryFloat): return Value(Op(OpBitcast, Float, LoadWord(GeometryBuffer(), AsInt(args[0]).Id)), typeof(float));
            case nameof(GpuIntrinsics.GeometryLoad): return LoadStruct(method.GetGenericArguments()[0], GeometryBuffer(), AsInt(args[0]).Id);

            case nameof(GpuIntrinsics.InstanceIndex): return Value(Op(OpLoad, Int, Builtin(BuiltInInstanceCustomIndex, Int)), typeof(int));
            case nameof(GpuIntrinsics.PrimitiveIndex): return Value(Op(OpLoad, Int, Builtin(BuiltInPrimitiveId, Int)), typeof(int));
            case nameof(GpuIntrinsics.HitT): return Value(Op(OpLoad, Float, Builtin(BuiltInRayTmax, Float)), typeof(float));
            case nameof(GpuIntrinsics.WorldRayOrigin): return FromVector(Op(OpLoad, Vec3, Builtin(BuiltInWorldRayOrigin, Vec3)), 3, typeof(Vector3));
            case nameof(GpuIntrinsics.WorldRayDirection): return FromVector(Op(OpLoad, Vec3, Builtin(BuiltInWorldRayDirection, Vec3)), 3, typeof(Vector3));
            case nameof(GpuIntrinsics.Barycentrics):
            {
                uint vec2 = _b.TypeVector(Float, 2);
                if (_hitAttribute == 0)
                {
                    _hitAttribute = _b.GlobalVariable(_b.TypePointer(StorageHitAttribute, vec2), StorageHitAttribute);
                    _interface.Add(_hitAttribute);
                }
                return FromVector(Op(OpLoad, vec2, _hitAttribute), 2, typeof(Vector2));
            }

            case nameof(GpuIntrinsics.PayloadDepth): return Value(Op(OpLoad, Int, PayloadMember(Incoming(), 3, Int, StorageIncomingRayPayload)), typeof(int));
            case nameof(GpuIntrinsics.PayloadSeed): return Value(Op(OpLoad, Int, PayloadMember(Incoming(), 4, Int, StorageIncomingRayPayload)), typeof(uint));
            case nameof(GpuIntrinsics.SetPayload):
            {
                uint payload = Incoming();
                OpVoid(OpStore, PayloadMember(payload, 0, Vec3, StorageIncomingRayPayload), ToVector(args[0], 3));
                OpVoid(OpStore, PayloadMember(payload, 1, Float, StorageIncomingRayPayload), args[1].Id);
                OpVoid(OpStore, PayloadMember(payload, 2, Int, StorageIncomingRayPayload), AsInt(args[2]).Id);
                return default;
            }
            case nameof(GpuIntrinsics.TraceRadiance):
            {
                uint payload = Radiance();
                OpVoid(OpStore, PayloadMember(payload, 3, Int, StorageRayPayload), AsInt(args[3]).Id);
                OpVoid(OpStore, PayloadMember(payload, 4, Int, StorageRayPayload), AsInt(args[4]).Id);
                TraceRay(RayFlagOpaque | RayFlagCullBackFacing, missIndex: 0, args[0], args[1], args[2], payload);
                return default;
            }
            case nameof(GpuIntrinsics.RadianceColor): return FromVector(Op(OpLoad, Vec3, PayloadMember(Radiance(), 0, Vec3, StorageRayPayload)), 3, typeof(ColorF));
            case nameof(GpuIntrinsics.RadianceDistance): return Value(Op(OpLoad, Float, PayloadMember(Radiance(), 1, Float, StorageRayPayload)), typeof(float));
            case nameof(GpuIntrinsics.RadianceHit):
                return Value(Op(OpINotEqual, Bool, Op(OpLoad, Int, PayloadMember(Radiance(), 2, Int, StorageRayPayload)), _b.ConstInt(0)), typeof(bool));
            case nameof(GpuIntrinsics.TraceShadow):
            {
                if (_shadow == 0)
                {
                    _shadow = _b.GlobalVariable(_b.TypePointer(StorageRayPayload, Int), StorageRayPayload);
                    _b.Decorate(_shadow, DecorationLocation, 1);
                    _interface.Add(_shadow);
                }
                OpVoid(OpStore, _shadow, _b.ConstInt(1)); // the shadow miss shader clears it
                TraceRay(RayFlagOpaque | RayFlagTerminateOnFirstHit | RayFlagSkipClosestHit | RayFlagCullBackFacing, missIndex: 1,
                    args[0], args[1], args[2], _shadow);
                return Value(Op(OpINotEqual, Bool, Op(OpLoad, Int, _shadow), _b.ConstInt(0)), typeof(bool));
            }
        }
        throw new NotSupportedException($"unknown GPU intrinsic {method.Name}");
    }

    private uint Vec3 => _b.TypeVector(Float, 3);

    private void TraceRay(uint flags, uint missIndex, IrValue origin, IrValue direction, IrValue maxDistance, uint payload)
    {
        if (_tlas == 0)
        {
            uint type = _b.TypeAccelerationStructure();
            _tlas = _b.GlobalVariable(_b.TypePointer(StorageUniformConstant, type), StorageUniformConstant);
            _b.Decorate(_tlas, DecorationDescriptorSet, 0);
            _b.Decorate(_tlas, DecorationBinding, 0);
            _interface.Add(_tlas);
        }
        uint tlas = Op(OpLoad, _b.TypeAccelerationStructure(), _tlas);
        OpVoid(OpTraceRayKhr, tlas, _b.ConstInt((int)flags), _b.ConstInt(0xFF), _b.ConstInt(0), _b.ConstInt(1), _b.ConstInt((int)missIndex),
            ToVector(origin, 3), _b.ConstFloat(0f), ToVector(direction, 3), maxDistance.Id, payload);
    }

    private uint PayloadType()
    {
        if (_payloadType == 0) _payloadType = _b.TypeStruct("neo-radiance-payload", [Vec3, Float, Int, Int, Int]);
        return _payloadType;
    }

    private uint Incoming()
    {
        if (_incoming != 0) return _incoming;
        _incoming = _b.GlobalVariable(_b.TypePointer(StorageIncomingRayPayload, PayloadType()), StorageIncomingRayPayload);
        _b.Decorate(_incoming, DecorationLocation, 0);
        _interface.Add(_incoming);
        return _incoming;
    }

    private uint Radiance()
    {
        if (_radiance != 0) return _radiance;
        _radiance = _b.GlobalVariable(_b.TypePointer(StorageRayPayload, PayloadType()), StorageRayPayload);
        _b.Decorate(_radiance, DecorationLocation, 0);
        _interface.Add(_radiance);
        return _radiance;
    }

    private uint PayloadMember(uint payload, int member, uint type, uint storage)
        => Op(OpAccessChain, _b.TypePointer(storage, type), payload, _b.ConstInt(member));

    private uint Builtin(uint builtin, uint type)
    {
        if (_builtins.TryGetValue(builtin, out uint id)) return id;
        id = _b.GlobalVariable(_b.TypePointer(StorageInput, type), StorageInput);
        _b.Decorate(id, DecorationBuiltIn, builtin);
        _interface.Add(id);
        return _builtins[builtin] = id;
    }

    private uint SceneBuffer() => _sceneBuffer != 0 ? _sceneBuffer : _sceneBuffer = WordBuffer(SceneBinding);
    private uint GeometryBuffer() => _geometryBuffer != 0 ? _geometryBuffer : _geometryBuffer = WordBuffer(GeometryBinding);

    private uint WordBuffer(uint binding)
    {
        uint id = _b.GlobalVariable(_b.TypePointer(StorageStorageBuffer, _b.TypeWordBuffer()), StorageStorageBuffer);
        _b.Decorate(id, DecorationDescriptorSet, 0);
        _b.Decorate(id, DecorationBinding, binding);
        _interface.Add(id);
        return id;
    }

    private uint LoadWord(uint buffer, uint index)
        => Op(OpLoad, Int, Op(OpAccessChain, _b.TypePointer(StorageStorageBuffer, Int), buffer, _b.ConstInt(0), index));

    /// <summary>Reads a <see cref="GpuStructLayout"/> value of <paramref name="type"/> starting at word <paramref name="index"/>.</summary>
    private IrValue LoadStruct(Type type, uint buffer, uint index)
    {
        if (GpuStructLayout.IsScalar(type))
        {
            uint word = LoadWord(buffer, index);
            if (type == typeof(float)) return Value(Op(OpBitcast, Float, word), type);
            if (type == typeof(bool)) return Value(Op(OpINotEqual, Bool, word, _b.ConstInt(0)), type);
            return Value(word, type);
        }
        GpuStructLayout layout = GpuStructLayout.Of(type);
        if (layout.Fields.Length == 0) return Value(_b.ConstNull(SpirvType(type)), type);
        var parts = new uint[layout.Fields.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            uint fieldIndex = layout.FieldWords[i] == 0 ? index : Op(OpIAdd, Int, index, _b.ConstInt(layout.FieldWords[i]));
            parts[i] = LoadStruct(layout.Fields[i].FieldType, buffer, fieldIndex).Id;
        }
        return Value(Op(OpCompositeConstruct, SpirvType(type), parts), type);
    }

    /// <summary>A struct of <paramref name="count"/> floats (Vector3, ColorF, Vector2) as a SPIR-V float vector.</summary>
    private uint ToVector(IrValue value, int count)
    {
        uint[] parts = new uint[count];
        for (int i = 0; i < count; i++) parts[i] = Op(OpCompositeExtract, Float, value.Id, (uint)i);
        return Op(OpCompositeConstruct, _b.TypeVector(Float, count), parts);
    }

    private IrValue FromVector(uint vector, int count, Type structType)
    {
        uint[] parts = new uint[count];
        for (int i = 0; i < count; i++) parts[i] = Op(OpCompositeExtract, Float, vector, (uint)i);
        return Value(Op(OpCompositeConstruct, SpirvType(structType), parts), structType);
    }

    // =====================================================================================================
    // Values
    // =====================================================================================================

    private uint SpirvType(Type type)
    {
        if (_types.TryGetValue(type, out uint id)) return id;
        if (type == typeof(float)) id = Float;
        else if (type == typeof(bool)) id = Bool;
        else if (GpuStructLayout.IsScalar(type)) id = Int;
        else if (GpuStructLayout.IsStruct(type))
        {
            GpuStructLayout layout = GpuStructLayout.Of(type);
            uint[] members = layout.Fields.Select(f => SpirvType(f.FieldType)).ToArray();
            id = _b.TypeStruct(type.AssemblyQualifiedName ?? type.FullName ?? type.Name, members);
        }
        else throw new NotSupportedException($"the type {type.Name} has no GPU form (float, int, uint, bool, enums and structs of them)");
        return _types[type] = id;
    }

    private IrValue Value(uint id, Type type) => new(id, type, SpirvType(type));
    private IrValue IntConst(int value) => Value(_b.ConstInt(value), typeof(int));
    private IrValue FloatConst(float value) => Value(_b.ConstFloat(value), typeof(float));

    private IrValue Constant(object? value, Type type)
    {
        if (!type.IsValueType) return IrValue.Null;
        if (type == typeof(float)) return FloatConst((float)value!);
        if (type == typeof(bool)) return Value(_b.ConstBool((bool)value!), type);
        if (GpuStructLayout.IsScalar(type)) return Value(_b.ConstUInt(GpuStructLayout.ScalarWord(value!)), type);
        GpuStructLayout layout = GpuStructLayout.Of(type);
        uint spirv = SpirvType(type);
        if (layout.Fields.Length == 0) return Value(_b.ConstNull(spirv), type);
        uint[] parts = layout.Fields.Select(f => Constant(f.GetValue(value), f.FieldType).Id).ToArray();
        return Value(_b.ConstComposite(spirv, parts), type);
    }

    private bool IsFloat(IrValue v) => v.SpirvType == Float;

    private IrValue AsInt(IrValue v)
    {
        if (v.SpirvType == Int) return v;
        if (v.SpirvType == Bool) return Value(Op(OpSelect, Int, v.Id, _b.ConstInt(1), _b.ConstInt(0)), typeof(int));
        throw new NotSupportedException($"expected an integer, got {v.ClrType.Name}");
    }

    private IrValue AsBool(IrValue v)
    {
        if (v.IsNull) return Value(_b.ConstBool(false), typeof(bool));
        if (v.SpirvType == Bool) return v;
        if (v.SpirvType == Int) return Value(Op(OpINotEqual, Bool, v.Id, _b.ConstInt(0)), typeof(bool));
        throw new NotSupportedException($"expected a condition, got {v.ClrType.Name}");
    }

    private IrValue ToInt(IrValue v, bool signed)
    {
        if (IsFloat(v)) return Value(Op(signed ? OpConvertFToS : OpConvertFToU, Int, v.Id), signed ? typeof(int) : typeof(uint));
        IrValue i = AsInt(v);
        return i with { ClrType = signed ? typeof(int) : typeof(uint) };
    }

    private IrValue Coerce(IrValue v, Type target)
    {
        uint type = SpirvType(target);
        if (v.SpirvType == type) return v;
        if (type == Bool) return AsBool(v);
        if (type == Int && v.SpirvType == Bool) return AsInt(v);
        throw new NotSupportedException($"cannot use a {v.ClrType.Name} as {target.Name}");
    }

    private void Binary(List<IrValue> stack, ushort floatOp, ushort intOp)
    {
        IrValue b = Pop(stack), a = Pop(stack);
        if (IsFloat(a) != IsFloat(b)) throw new NotSupportedException("mixed float/int arithmetic");
        stack.Add(IsFloat(a)
            ? Value(Op(floatOp, Float, a.Id, b.Id), typeof(float))
            : Value(Op(intOp, Int, AsInt(a).Id, AsInt(b).Id), a.ClrType == typeof(uint) || b.ClrType == typeof(uint) ? typeof(uint) : typeof(int)));
    }

    private void Bitwise(List<IrValue> stack, ushort intOp, ushort boolOp)
    {
        IrValue b = Pop(stack), a = Pop(stack);
        if (a.SpirvType == Bool && b.SpirvType == Bool) stack.Add(Value(Op(boolOp, Bool, a.Id, b.Id), typeof(bool)));
        else stack.Add(Value(Op(intOp, Int, AsInt(a).Id, AsInt(b).Id), a.ClrType == typeof(uint) || b.ClrType == typeof(uint) ? typeof(uint) : typeof(int)));
    }

    private void Shift(List<IrValue> stack, ushort op)
    {
        IrValue amount = Pop(stack), value = Pop(stack);
        uint masked = Op(OpBitwiseAnd, Int, AsInt(amount).Id, _b.ConstInt(31)); // C# masks the shift count
        stack.Add(Value(Op(op, Int, AsInt(value).Id, masked), value.ClrType == typeof(uint) ? typeof(uint) : typeof(int)));
    }

    private void Compare(List<IrValue> stack, ushort floatOp, ushort intOp, ushort boolOp)
    {
        IrValue b = Pop(stack), a = Pop(stack);
        if (IsFloat(a) || IsFloat(b))
        {
            if (!IsFloat(a) || !IsFloat(b)) throw new NotSupportedException("comparing float with int");
            stack.Add(Value(Op(floatOp, Bool, a.Id, b.Id), typeof(bool)));
        }
        else if (a.SpirvType == Bool && b.SpirvType == Bool && (boolOp == OpIEqual || boolOp == OpINotEqual))
        {
            stack.Add(Value(Op(boolOp == OpIEqual ? OpLogicalEqual : OpLogicalNotEqual, Bool, a.Id, b.Id), typeof(bool)));
        }
        else stack.Add(Value(Op(intOp, Bool, AsInt(a).Id, AsInt(b).Id), typeof(bool)));
    }

    private static IrValue Pop(List<IrValue> stack)
    {
        if (stack.Count == 0) throw new InvalidOperationException("IL stack underflow");
        IrValue v = stack[^1];
        stack.RemoveAt(stack.Count - 1);
        return v;
    }

    // ---- Memory ----

    private IrValue Variable(Type type)
    {
        uint spirv = SpirvType(type);
        uint id = _b.NewId();
        Emit(_variables, OpVariable, _b.TypePointer(StorageFunction, spirv), id, StorageFunction);
        return new IrValue(id, type, spirv, IsPointer: true, Storage: StorageFunction);
    }

    private uint NewIntVariable() => Variable(typeof(int)).Id;

    /// <summary>Copies a value into a fresh variable to get an address for it.</summary>
    private IrValue Spilled(IrValue value)
    {
        IrValue variable = Variable(value.ClrType);
        Store(variable, value);
        return variable;
    }

    private IrValue Load(IrValue pointer) => new(Op(OpLoad, pointer.SpirvType, pointer.Id), pointer.ClrType, pointer.SpirvType);

    private void Store(IrValue pointer, IrValue value)
    {
        if (value.IsPointer) value = Load(value);
        OpVoid(OpStore, pointer.Id, Coerce(value, pointer.ClrType).Id);
    }

    private int MemberIndex(FieldInfo field)
    {
        GpuStructLayout layout = GpuStructLayout.Of(field.DeclaringType!);
        for (int i = 0; i < layout.Fields.Length; i++)
            if (layout.Fields[i].MetadataToken == field.MetadataToken && layout.Fields[i].Module == field.Module) return i;
        throw new NotSupportedException($"field {field.DeclaringType!.Name}.{field.Name} has no GPU form");
    }

    private IrValue FieldPointer(IrValue pointer, FieldInfo field)
    {
        int index = MemberIndex(field);
        uint type = SpirvType(field.FieldType);
        uint id = Op(OpAccessChain, _b.TypePointer(pointer.Storage, type), pointer.Id, _b.ConstInt(index));
        return new IrValue(id, field.FieldType, type, IsPointer: true, Storage: pointer.Storage);
    }

    private IrValue Extract(IrValue value, FieldInfo field)
        => Value(Op(OpCompositeExtract, SpirvType(field.FieldType), value.Id, (uint)MemberIndex(field)), field.FieldType);

    // ---- Encoding ----

    private IrBlock NewBlock()
    {
        var block = new IrBlock(_b.NewId());
        _blocks.Add(block);
        return block;
    }

    private uint Op(ushort opcode, uint resultType, params uint[] operands)
    {
        uint id = _b.NewId();
        var words = new uint[operands.Length + 2];
        words[0] = resultType;
        words[1] = id;
        operands.CopyTo(words, 2);
        Emit(_current.Body, opcode, words);
        return id;
    }

    private void OpVoid(ushort opcode, params uint[] operands) => Emit(_current.Body, opcode, operands);

    private static NotSupportedException Unsupported(MethodBase method, string what)
        => new($"{method.DeclaringType?.Name}.{method.Name} {what}");

    // ---- IL decoding ----

    private static List<IlInstruction> Decode(byte[] il, MethodBase method)
    {
        var list = new List<IlInstruction>();
        int pos = 0;
        while (pos < il.Length)
        {
            int offset = pos;
            short value = il[pos++];
            if (value == 0xFE) value = unchecked((short)(0xFE00 | il[pos++]));
            if (!OpCodeTable.TryGetValue(value, out OpCode code)) throw Unsupported(method, $"has an unknown IL opcode 0x{value:X}");

            long operand = 0;
            int[]? targets = null;
            switch (code.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineBrTarget: operand = (sbyte)il[pos++]; break;
                case OperandType.ShortInlineI: operand = code == OpCodes.Ldc_I4_S ? (sbyte)il[pos] : il[pos]; pos++; break;
                case OperandType.ShortInlineVar: operand = il[pos++]; break;
                case OperandType.InlineVar: operand = BitConverter.ToUInt16(il, pos); pos += 2; break;
                case OperandType.InlineI8: case OperandType.InlineR: operand = BitConverter.ToInt64(il, pos); pos += 8; break;
                case OperandType.InlineSwitch:
                {
                    int count = BitConverter.ToInt32(il, pos);
                    pos += 4;
                    int end = pos + count * 4;
                    targets = new int[count];
                    for (int i = 0; i < count; i++) targets[i] = end + BitConverter.ToInt32(il, pos + i * 4);
                    pos = end;
                    break;
                }
                default: operand = BitConverter.ToInt32(il, pos); pos += 4; break;
            }
            if (code.OperandType is OperandType.ShortInlineBrTarget or OperandType.InlineBrTarget)
                targets = [pos + (int)operand];
            list.Add(new IlInstruction(offset, code, operand, targets, pos));
        }
        return list;
    }
}
