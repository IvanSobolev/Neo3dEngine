namespace Neo3dEngine.LowLevel;

/// <summary>
/// Held-key state shared by the terminal-based providers: one slot per <see cref="ConsoleKey"/> value (0–255)
/// plus separate slots for the left/right modifier keys, which have no <see cref="ConsoleKey"/>.
/// </summary>
internal sealed class KeyStateTable
{
    public const int LeftShift = 256;
    public const int RightShift = 257;
    public const int LeftCtrl = 258;
    public const int RightCtrl = 259;
    public const int LeftAlt = 260;
    public const int RightAlt = 261;
    public const int SlotCount = 262;

    private readonly bool[] _down = new bool[SlotCount];

    public void Set(int slot, bool down)
    {
        if ((uint)slot < SlotCount) _down[slot] = down;
    }

    public void Clear() => Array.Clear(_down);

    public bool IsDown(ConsoleKey key) => (uint)key < 256 && _down[(int)key];

    public bool IsShift => _down[LeftShift] || _down[RightShift];
    public bool IsCtrl => _down[LeftCtrl] || _down[RightCtrl];
    public bool IsAlt => _down[LeftAlt] || _down[RightAlt];
}
