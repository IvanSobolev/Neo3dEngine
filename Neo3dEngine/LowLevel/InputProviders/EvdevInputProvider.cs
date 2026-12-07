using System.Globalization;
using System.Runtime.InteropServices;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// Reads keyboards straight from the kernel (<c>/dev/input/event*</c>): real key down/up under Wayland, X11 or a bare
/// TTY, in any terminal. Needs read access to the devices (the <c>input</c> group). Evdev is global, so keys only count
/// while the terminal reports focus (DECSET 1004); terminals without focus reporting are treated as always focused.
/// The terminal is kept in raw no-echo mode and its input drained, so the keys don't echo or pile up in the shell.
/// </summary>
internal sealed class EvdevInputProvider : IInputProvider
{
    private const string FocusReportingOn = "\e[?1004h";
    private const string FocusReportingOff = "\e[?1004l";

    private const int EV_SYN = 0;
    private const int EV_KEY = 1;
    private const int SYN_DROPPED = 3;
    private const int KeyBitsLength = 96; // (KEY_MAX 0x2ff + 1) / 8

    // EVIOCGKEY(len) = _IOC(_IOC_READ, 'E', 0x18, len): current key state as a bitmap.
    private static readonly nuint EvIocGKey = (2u << 30) | ((uint)KeyBitsLength << 16) | ('E' << 8) | 0x18;

    // struct input_event: timeval (2 longs) + u16 type + u16 code + s32 value.
    private static readonly int EventSize = IntPtr.Size * 2 + 8;

    private static readonly int[] KeyCodeToSlot = BuildKeyMap();

    private readonly UnixRawTerminal _terminal = new();
    private readonly KeyStateTable _keys = new();
    private readonly List<int> _fds = new();
    private readonly List<byte[]> _deviceKeys = new();
    private readonly byte[] _eventBuffer = new byte[EventSize * 64];
    private readonly byte[] _stdinBuffer = new byte[1024];

    private int _escapeState; // 0 = text, 1 = after ESC, 2 = after ESC [
    private bool _focused = true;
    private bool _active;
    private bool _disposed;

    public bool IsAvailable { get; }
    public string? InitializationError { get; }

    public EvdevInputProvider()
    {
        try
        {
            if (!UnixRawTerminal.IsSupported())
            {
                InitializationError = "evdev: stdin/stdout is not a Linux terminal.";
                return;
            }

            bool accessDenied = OpenKeyboards();
            if (_fds.Count == 0)
            {
                InitializationError = accessDenied
                    ? "evdev: no permission to read /dev/input keyboards.\n" +
                      "-> Fix this by running: sudo usermod -aG input $USER (then log out and back in)"
                    : "evdev: no keyboard found in /dev/input.";
                return;
            }

            if (!_terminal.Enter())
            {
                CloseDevices();
                InitializationError = "evdev: could not switch the terminal to raw mode.";
                return;
            }

            UnixRawTerminal.Write(FocusReportingOn);
            _active = true;
            IsAvailable = true;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            CloseDevices();
            _terminal.Restore();
            InitializationError = "evdev: libc could not be loaded (" + e.Message + ").";
        }
    }

    /// <summary>Opens every input device that has letter and space keys. Returns true if one was refused.</summary>
    private bool OpenKeyboards()
    {
        bool accessDenied = false;
        IEnumerable<string> entries;
        try
        {
            entries = Directory.EnumerateFileSystemEntries("/sys/class/input", "event*");
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }

        foreach (string entry in entries)
        {
            string name = Path.GetFileName(entry);
            if (!IsKeyboard(Path.Combine(entry, "device", "capabilities", "key"))) continue;

            int fd = LibC.open("/dev/input/" + name, LibC.O_RDONLY | LibC.O_NONBLOCK | LibC.O_CLOEXEC);
            if (fd < 0)
            {
                if (Marshal.GetLastPInvokeError() == LibC.EACCES) accessDenied = true;
                continue;
            }

            var keys = new byte[KeyBitsLength];
            LibC.ioctl(fd, EvIocGKey, keys);
            _fds.Add(fd);
            _deviceKeys.Add(keys);
        }
        return accessDenied;
    }

    /// <summary>The sysfs key capability is a list of hex words, most significant first.</summary>
    private static bool IsKeyboard(string capabilitiesPath)
    {
        string text;
        try { text = File.ReadAllText(capabilitiesPath); }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }

        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        int wordBits = IntPtr.Size * 8;

        bool Has(int bit)
        {
            int index = words.Length - 1 - bit / wordBits;
            return index >= 0
                   && ulong.TryParse(words[index], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong word)
                   && (word >> (bit % wordBits) & 1) != 0;
        }

        return Has(30) && Has(44) && Has(57); // KEY_A, KEY_Z, KEY_SPACE
    }

    public void Update()
    {
        if (!_active) return;

        DrainTerminal();

        for (int d = 0; d < _fds.Count; d++)
        {
            if (_fds[d] >= 0) ReadDevice(d);
        }

        _keys.Clear();
        if (!_focused) return;

        for (int d = 0; d < _deviceKeys.Count; d++)
        {
            byte[] bits = _deviceKeys[d];
            for (int b = 0; b < KeyCodeToSlot.Length / 8; b++)
            {
                if (bits[b] == 0) continue;
                for (int bit = 0; bit < 8; bit++)
                {
                    if ((bits[b] & (1 << bit)) != 0) _keys.Set(KeyCodeToSlot[b * 8 + bit], true);
                }
            }
        }
    }

    private void ReadDevice(int device)
    {
        int fd = _fds[device];
        byte[] bits = _deviceKeys[device];
        bool dropped = false;

        while (true)
        {
            nint read = LibC.read(fd, ref _eventBuffer[0], _eventBuffer.Length);
            if (read <= 0)
            {
                if (read < 0 && Marshal.GetLastPInvokeError() != LibC.EAGAIN)
                {
                    LibC.close(fd); // unplugged
                    _fds[device] = -1;
                    Array.Clear(bits);
                    return;
                }
                break;
            }

            for (int offset = 0; offset + EventSize <= read; offset += EventSize)
            {
                int header = offset + EventSize - 8;
                ushort type = BitConverter.ToUInt16(_eventBuffer, header);
                ushort code = BitConverter.ToUInt16(_eventBuffer, header + 2);
                int value = BitConverter.ToInt32(_eventBuffer, header + 4);

                if (type == EV_KEY && code < KeyBitsLength * 8)
                {
                    if (value == 0) bits[code >> 3] &= (byte)~(1 << (code & 7));
                    else bits[code >> 3] |= (byte)(1 << (code & 7)); // 1 = press, 2 = autorepeat
                }
                else if (type == EV_SYN && code == SYN_DROPPED)
                {
                    dropped = true;
                }
            }
        }

        if (dropped) LibC.ioctl(fd, EvIocGKey, bits); // kernel queue overflowed: re-read the real state
    }

    /// <summary>Swallows typed bytes (so they don't reach the shell later) and watches for focus in/out reports.</summary>
    private void DrainTerminal()
    {
        int read;
        while ((read = _terminal.Read(_stdinBuffer, 0, _stdinBuffer.Length)) > 0)
        {
            for (int i = 0; i < read; i++)
            {
                byte b = _stdinBuffer[i];
                if (_escapeState == 2)
                {
                    if (b == (byte)'I') _focused = true;
                    else if (b == (byte)'O') _focused = false;
                    _escapeState = 0;
                }
                else if (b == 0x1B) _escapeState = 1;
                else _escapeState = _escapeState == 1 && b == (byte)'[' ? 2 : 0;
            }
        }
    }

    public bool IsGetKey(ConsoleKey key) => _keys.IsDown(key);
    public bool IsGetKey(int virtualKey) => _keys.IsDown((ConsoleKey)virtualKey);

    public bool IsShift => _keys.IsShift;
    public bool IsCtrl => _keys.IsCtrl;
    public bool IsAlt => _keys.IsAlt;

    public void SetSuspended(bool suspended)
    {
        if (!IsAvailable || _disposed) return;

        if (suspended && _active)
        {
            UnixRawTerminal.Write(FocusReportingOff);
            _terminal.Restore();
            _active = false;
            _keys.Clear();
        }
        else if (!suspended && !_active && _terminal.Enter())
        {
            UnixRawTerminal.Write(FocusReportingOn);
            _focused = true;
            _escapeState = 0;
            _active = true;
        }
    }

    public void Dispose()
    {
        SetSuspended(true);
        CloseDevices();
        _disposed = true;
    }

    private void CloseDevices()
    {
        for (int d = 0; d < _fds.Count; d++)
        {
            if (_fds[d] >= 0) LibC.close(_fds[d]);
            _fds[d] = -1;
        }
    }

    /// <summary>Linux key codes (input-event-codes.h, positional: US QWERTY) → key slot.</summary>
    private static int[] BuildKeyMap()
    {
        var map = new int[256];
        Array.Fill(map, -1);

        void Set(int code, int slot) => map[code] = slot;
        void Key(int code, ConsoleKey key) => map[code] = (int)key;

        Key(1, ConsoleKey.Escape);
        for (int i = 0; i < 9; i++) Key(2 + i, ConsoleKey.D1 + i); // KEY_1..KEY_9
        Key(11, ConsoleKey.D0);
        Key(12, ConsoleKey.OemMinus);
        Key(13, ConsoleKey.OemPlus);
        Key(14, ConsoleKey.Backspace);
        Key(15, ConsoleKey.Tab);

        ConsoleKey[] rowQ = { ConsoleKey.Q, ConsoleKey.W, ConsoleKey.E, ConsoleKey.R, ConsoleKey.T, ConsoleKey.Y, ConsoleKey.U, ConsoleKey.I, ConsoleKey.O, ConsoleKey.P };
        for (int i = 0; i < rowQ.Length; i++) Key(16 + i, rowQ[i]);
        Key(26, ConsoleKey.Oem4);
        Key(27, ConsoleKey.Oem6);
        Key(28, ConsoleKey.Enter);
        Set(29, KeyStateTable.LeftCtrl);

        ConsoleKey[] rowA = { ConsoleKey.A, ConsoleKey.S, ConsoleKey.D, ConsoleKey.F, ConsoleKey.G, ConsoleKey.H, ConsoleKey.J, ConsoleKey.K, ConsoleKey.L };
        for (int i = 0; i < rowA.Length; i++) Key(30 + i, rowA[i]);
        Key(39, ConsoleKey.Oem1);
        Key(40, ConsoleKey.Oem7);
        Key(41, ConsoleKey.Oem3);
        Set(42, KeyStateTable.LeftShift);
        Key(43, ConsoleKey.Oem5);

        ConsoleKey[] rowZ = { ConsoleKey.Z, ConsoleKey.X, ConsoleKey.C, ConsoleKey.V, ConsoleKey.B, ConsoleKey.N, ConsoleKey.M };
        for (int i = 0; i < rowZ.Length; i++) Key(44 + i, rowZ[i]);
        Key(51, ConsoleKey.OemComma);
        Key(52, ConsoleKey.OemPeriod);
        Key(53, ConsoleKey.Oem2);
        Set(54, KeyStateTable.RightShift);
        Key(55, ConsoleKey.Multiply);
        Set(56, KeyStateTable.LeftAlt);
        Key(57, ConsoleKey.Spacebar);

        for (int i = 0; i < 10; i++) Key(59 + i, ConsoleKey.F1 + i); // KEY_F1..KEY_F10

        Key(71, ConsoleKey.NumPad7);
        Key(72, ConsoleKey.NumPad8);
        Key(73, ConsoleKey.NumPad9);
        Key(74, ConsoleKey.Subtract);
        Key(75, ConsoleKey.NumPad4);
        Key(76, ConsoleKey.NumPad5);
        Key(77, ConsoleKey.NumPad6);
        Key(78, ConsoleKey.Add);
        Key(79, ConsoleKey.NumPad1);
        Key(80, ConsoleKey.NumPad2);
        Key(81, ConsoleKey.NumPad3);
        Key(82, ConsoleKey.NumPad0);
        Key(83, ConsoleKey.Decimal);
        Key(86, ConsoleKey.Oem102);
        Key(87, ConsoleKey.F11);
        Key(88, ConsoleKey.F12);
        Key(96, ConsoleKey.Enter); // keypad Enter
        Set(97, KeyStateTable.RightCtrl);
        Key(98, ConsoleKey.Divide);
        Key(99, ConsoleKey.PrintScreen);
        Set(100, KeyStateTable.RightAlt);
        Key(102, ConsoleKey.Home);
        Key(103, ConsoleKey.UpArrow);
        Key(104, ConsoleKey.PageUp);
        Key(105, ConsoleKey.LeftArrow);
        Key(106, ConsoleKey.RightArrow);
        Key(107, ConsoleKey.End);
        Key(108, ConsoleKey.DownArrow);
        Key(109, ConsoleKey.PageDown);
        Key(110, ConsoleKey.Insert);
        Key(111, ConsoleKey.Delete);
        Key(119, ConsoleKey.Pause);
        Key(125, ConsoleKey.LeftWindows);
        Key(126, ConsoleKey.RightWindows);
        Key(127, ConsoleKey.Applications);
        Key(138, ConsoleKey.Help);
        for (int i = 0; i < 12; i++) Key(183 + i, ConsoleKey.F13 + i); // KEY_F13..KEY_F24

        return map;
    }
}
