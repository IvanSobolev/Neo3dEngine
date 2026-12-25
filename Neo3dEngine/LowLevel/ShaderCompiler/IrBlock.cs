namespace Neo3dEngine.LowLevel;

internal enum IrTerminator
{
    /// <summary>Not terminated yet (only while translating).</summary>
    Open,
    Branch,
    Conditional,
    Return,
    Unreachable,
}

/// <summary>
/// Basic block of a shader being translated: already encoded SPIR-V body instructions plus a terminator that the
/// structurizer may still rewire (and give a merge instruction) before the function is written out.
/// </summary>
internal sealed class IrBlock(uint label)
{
    public uint Label { get; } = label;
    public List<uint> Body { get; } = [];

    public IrTerminator Terminator { get; private set; }
    public IrBlock? Target { get; set; }
    public IrBlock? FalseTarget { get; set; }
    public uint Condition { get; private set; }

    /// <summary>Selection merge (conditional blocks) or loop merge (loop headers), set by the structurizer.</summary>
    public IrBlock? Merge { get; set; }
    /// <summary>Continue target; non-null marks a loop header.</summary>
    public IrBlock? Continue { get; set; }

    public bool IsTerminated => Terminator != IrTerminator.Open;

    public void Branch(IrBlock target)
    {
        Terminate(IrTerminator.Branch);
        Target = target;
    }

    public void Conditional(uint condition, IrBlock whenTrue, IrBlock whenFalse)
    {
        if (whenTrue == whenFalse)
        {
            Branch(whenTrue);
            return;
        }
        Terminate(IrTerminator.Conditional);
        Condition = condition;
        Target = whenTrue;
        FalseTarget = whenFalse;
    }

    public void Return() => Terminate(IrTerminator.Return);
    public void Unreachable() => Terminate(IrTerminator.Unreachable);

    /// <summary>Successors in the current control flow graph.</summary>
    public IEnumerable<IrBlock> Successors()
    {
        if (Terminator is IrTerminator.Branch or IrTerminator.Conditional) yield return Target!;
        if (Terminator == IrTerminator.Conditional) yield return FalseTarget!;
    }

    /// <summary>Points every edge to <paramref name="from"/> at <paramref name="to"/> instead.</summary>
    public void Retarget(IrBlock from, IrBlock to)
    {
        if (Target == from) Target = to;
        if (FalseTarget == from) FalseTarget = to;
        if (Terminator == IrTerminator.Conditional && Target == FalseTarget)
        {
            Terminator = IrTerminator.Branch;
            FalseTarget = null;
        }
    }

    private void Terminate(IrTerminator kind)
    {
        if (IsTerminated) throw new InvalidOperationException($"block %{Label} is already terminated");
        Terminator = kind;
    }

    public override string ToString() => $"%{Label} {Terminator}";
}
