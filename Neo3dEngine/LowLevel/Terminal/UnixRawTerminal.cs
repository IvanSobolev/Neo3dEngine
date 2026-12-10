using System.Runtime.InteropServices;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// Puts the Linux terminal into a non-canonical, no-echo mode so stdin can be read byte by byte without blocking,
/// and restores the saved settings afterwards. Output processing (OPOST) is left alone, so frames render as before.
/// </summary>
internal sealed class UnixRawTerminal
{
    // struct termios (Linux, asm-generic): c_iflag @0, c_oflag @4, c_cflag @8, c_lflag @12, c_line @16, c_cc[32] @17.
    private const int TermiosSize = 64;
    private const int IFlagOffset = 0;
    private const int LFlagOffset = 12;
    private const int ControlCharsOffset = 17;
    private const int VTIME = 5;
    private const int VMIN = 6;

    private const uint ICRNL = 0x100;
    private const uint IXON = 0x400;
    private const uint ICANON = 0x2;
    private const uint ECHO = 0x8;
    private const uint IEXTEN = 0x8000;

    private readonly byte[] _saved = new byte[TermiosSize];
    private readonly byte[] _raw = new byte[TermiosSize];

    public bool IsRaw { get; private set; }

    /// <summary>True on Linux (architectures with the generic termios layout) when stdin and stdout are a terminal.</summary>
    public static bool IsSupported()
    {
        if (!OperatingSystem.IsLinux()) return false;

        switch (RuntimeInformation.ProcessArchitecture)
        {
            case Architecture.X64:
            case Architecture.X86:
            case Architecture.Arm64:
            case Architecture.Arm:
            case Architecture.RiscV64:
            case Architecture.LoongArch64:
                break;
            default:
                return false;
        }

        return LibC.isatty(LibC.StdIn) == 1 && LibC.isatty(LibC.StdOut) == 1;
    }

    /// <summary>Switches to raw input. <paramref name="readTimeout"/> is in tenths of a second (0 = never wait).</summary>
    public bool Enter(byte readTimeout = 0)
    {
        if (IsRaw) return SetReadTimeout(readTimeout);
        if (LibC.tcgetattr(LibC.StdIn, _saved) != 0) return false;

        Buffer.BlockCopy(_saved, 0, _raw, 0, TermiosSize);
        ClearFlags(IFlagOffset, ICRNL | IXON);
        ClearFlags(LFlagOffset, ICANON | ECHO | IEXTEN);
        _raw[ControlCharsOffset + VMIN] = 0;
        _raw[ControlCharsOffset + VTIME] = readTimeout;

        if (LibC.tcsetattr(LibC.StdIn, LibC.TCSANOW, _raw) != 0) return false;
        IsRaw = true;
        return true;
    }

    public bool SetReadTimeout(byte readTimeout)
    {
        if (!IsRaw) return false;
        _raw[ControlCharsOffset + VTIME] = readTimeout;
        return LibC.tcsetattr(LibC.StdIn, LibC.TCSANOW, _raw) == 0;
    }

    public void Restore()
    {
        if (!IsRaw) return;
        LibC.tcsetattr(LibC.StdIn, LibC.TCSANOW, _saved);
        IsRaw = false;
    }

    /// <summary>Reads what is available into <paramref name="buffer"/>; returns 0 when nothing is pending.</summary>
    public int Read(byte[] buffer, int offset, int count)
    {
        if (!IsRaw || count <= 0) return 0;
        nint read = LibC.read(LibC.StdIn, ref buffer[offset], count);
        return read > 0 ? (int)read : 0;
    }

    public static void Write(string sequence)
    {
        Console.Out.Write(sequence);
        Console.Out.Flush();
    }

    private void ClearFlags(int offset, uint mask)
    {
        uint value = BitConverter.ToUInt32(_raw, offset) & ~mask;
        BitConverter.TryWriteBytes(_raw.AsSpan(offset, 4), value);
    }
}
