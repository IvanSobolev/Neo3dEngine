namespace Neo3dEngine.LowLevel;

/// <summary>
/// Real key down/up through the terminal itself, using the kitty keyboard protocol
/// (kitty, foot, WezTerm, Ghostty, Alacritty ≥ 0.13, Rio…). Works on Wayland, X11 and over SSH,
/// needs no permissions and only sees keys while the terminal has focus.
/// </summary>
/// <remarks>
/// Flags pushed: 1 disambiguate | 2 report press/repeat/release | 4 alternate keys (base layout key, so
/// non-Latin layouts still map to the same physical keys) | 8 report every key, modifiers included, as an escape code.
/// Focus reporting (DECSET 1004) clears held keys when the terminal loses focus, since releases can be lost then.
/// </remarks>
internal sealed class KittyKeyboardInputProvider : IInputProvider
{
    private const string EnableSequence = "\e[>15u\e[?1004h";
    private const string DisableSequence = "\e[?1004l\e[<u";
    private const string DetectSequence = "\e[?u\e[c"; // protocol flags query + primary device attributes

    private const int EventPress = 1;
    private const int EventRelease = 3;

    private readonly UnixRawTerminal _terminal = new();
    private readonly KeyStateTable _keys = new();
    private readonly byte[] _buffer = new byte[4096];
    private int _pending;

    // CSI parameters: up to 3 fields (';') of up to 3 subfields (':'); -1 = not given.
    private readonly int[] _params = new int[9];

    private bool _protocolReply;
    private bool _deviceAttributesReply;
    private bool _active;
    private bool _disposed;

    public bool IsAvailable { get; }
    public string? InitializationError { get; }

    public KittyKeyboardInputProvider()
    {
        try
        {
            if (!UnixRawTerminal.IsSupported())
            {
                InitializationError = "Kitty keyboard protocol: stdin/stdout is not a Linux terminal.";
                return;
            }

            if (!_terminal.Enter(readTimeout: 1))
            {
                InitializationError = "Kitty keyboard protocol: could not switch the terminal to raw mode.";
                return;
            }

            if (!Detect())
            {
                _terminal.Restore();
                InitializationError = "Kitty keyboard protocol: this terminal does not support it " +
                                      "(supported: kitty, foot, WezTerm, Ghostty, Alacritty, Rio).";
                return;
            }

            _terminal.SetReadTimeout(0);
            UnixRawTerminal.Write(EnableSequence);
            _active = true;
            IsAvailable = true;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            _terminal.Restore();
            InitializationError = "Kitty keyboard protocol: libc could not be loaded (" + e.Message + ").";
        }
    }

    /// <summary>Asks for the protocol flags, followed by DA1 which every terminal answers; a flags reply before it means support.</summary>
    private bool Detect()
    {
        UnixRawTerminal.Write(DetectSequence);

        // VTIME = 0.1 s per read; give slow or remote terminals up to ~1 s.
        for (int attempt = 0; attempt < 10 && !_deviceAttributesReply; attempt++)
        {
            int read = _terminal.Read(_buffer, _pending, _buffer.Length - _pending);
            if (read > 0) Consume(_pending + read);
        }

        _pending = 0;
        return _protocolReply;
    }

    public void Update()
    {
        if (!_active) return;

        int read;
        while ((read = _terminal.Read(_buffer, _pending, _buffer.Length - _pending)) > 0)
        {
            Consume(_pending + read);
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
            UnixRawTerminal.Write(DisableSequence);
            _terminal.Restore();
            _active = false;
            _pending = 0;
            _keys.Clear();
        }
        else if (!suspended && !_active && _terminal.Enter())
        {
            UnixRawTerminal.Write(EnableSequence);
            _active = true;
        }
    }

    public void Dispose()
    {
        SetSuspended(true);
        _disposed = true;
    }

    /// <summary>Parses <c>_buffer[0..length)</c>; an incomplete sequence at the end is kept for the next read.</summary>
    private void Consume(int length)
    {
        int consumed = Parse(length);
        int rest = length - consumed;

        if (rest >= _buffer.Length)
        {
            _pending = 0; // a "sequence" that never ends: drop it
            return;
        }

        if (rest > 0 && consumed > 0) Buffer.BlockCopy(_buffer, consumed, _buffer, 0, rest);
        _pending = rest;
    }

    private int Parse(int length)
    {
        int i = 0;
        while (i < length)
        {
            if (_buffer[i] != 0x1B) { i++; continue; }
            if (i + 1 >= length) return i;
            if (_buffer[i + 1] != (byte)'[') { i++; continue; }

            int j = i + 2;
            byte marker = 0;
            if (j < length && _buffer[j] >= 0x3C && _buffer[j] <= 0x3F) marker = _buffer[j++];

            Array.Fill(_params, -1);
            int field = 0, sub = 0;
            bool aborted = false;

            for (; j < length; j++)
            {
                byte b = _buffer[j];
                if (b >= (byte)'0' && b <= (byte)'9')
                {
                    if (field < 3 && sub < 3)
                    {
                        ref int value = ref _params[field * 3 + sub];
                        value = value < 0 ? b - '0' : Math.Min(value * 10 + (b - '0'), 10_000_000);
                    }
                }
                else if (b == (byte)';') { field++; sub = 0; }
                else if (b == (byte)':') sub++;
                else if (b >= 0x40 && b <= 0x7E) break;
                else if (b == 0x1B) { aborted = true; break; }
            }

            if (aborted) { i = j; continue; }
            if (j >= length) return i;

            Dispatch(marker, _buffer[j]);
            i = j + 1;
        }
        return length;
    }

    private int Param(int field, int sub, int fallback)
    {
        int value = _params[field * 3 + sub];
        return value < 0 ? fallback : value;
    }

    private void Dispatch(byte marker, byte final)
    {
        if (marker == (byte)'?')
        {
            if (final == (byte)'u') _protocolReply = true;
            else if (final == (byte)'c') _deviceAttributesReply = true;
            return;
        }
        if (marker != 0) return;

        int eventType = Param(1, 1, EventPress);

        switch ((char)final)
        {
            case 'u':
                int slot = MapKeyCode(Param(0, 2, -1));          // base layout key (flag 4), when it differs
                if (slot < 0) slot = MapKeyCode(Param(0, 0, -1));
                SetKey(slot, eventType);
                break;
            case '~': SetKey(MapTildeKey(Param(0, 0, -1)), eventType); break;
            case 'A': SetKey((int)ConsoleKey.UpArrow, eventType); break;
            case 'B': SetKey((int)ConsoleKey.DownArrow, eventType); break;
            case 'C': SetKey((int)ConsoleKey.RightArrow, eventType); break;
            case 'D': SetKey((int)ConsoleKey.LeftArrow, eventType); break;
            case 'H': SetKey((int)ConsoleKey.Home, eventType); break;
            case 'F': SetKey((int)ConsoleKey.End, eventType); break;
            case 'P': SetKey((int)ConsoleKey.F1, eventType); break;
            case 'Q': SetKey((int)ConsoleKey.F2, eventType); break;
            case 'R': SetKey((int)ConsoleKey.F3, eventType); break;
            case 'S': SetKey((int)ConsoleKey.F4, eventType); break;
            case 'O': _keys.Clear(); break; // focus lost
        }
    }

    private void SetKey(int slot, int eventType)
    {
        if (slot >= 0) _keys.Set(slot, eventType != EventRelease);
    }

    private static int MapTildeKey(int number) => number switch
    {
        2 => (int)ConsoleKey.Insert,
        3 => (int)ConsoleKey.Delete,
        5 => (int)ConsoleKey.PageUp,
        6 => (int)ConsoleKey.PageDown,
        7 => (int)ConsoleKey.Home,
        8 => (int)ConsoleKey.End,
        11 => (int)ConsoleKey.F1,
        12 => (int)ConsoleKey.F2,
        13 => (int)ConsoleKey.F3,
        14 => (int)ConsoleKey.F4,
        15 => (int)ConsoleKey.F5,
        17 => (int)ConsoleKey.F6,
        18 => (int)ConsoleKey.F7,
        19 => (int)ConsoleKey.F8,
        20 => (int)ConsoleKey.F9,
        21 => (int)ConsoleKey.F10,
        23 => (int)ConsoleKey.F11,
        24 => (int)ConsoleKey.F12,
        _ => -1,
    };

    /// <summary>Kitty key code (Unicode code point, or Private Use Area for functional keys) → key slot.</summary>
    private static int MapKeyCode(int code)
    {
        if (code >= 'a' && code <= 'z') return (int)ConsoleKey.A + (code - 'a');
        if (code >= 'A' && code <= 'Z') return (int)ConsoleKey.A + (code - 'A');
        if (code >= '0' && code <= '9') return (int)ConsoleKey.D0 + (code - '0');
        if (code >= 57376 && code <= 57387) return (int)ConsoleKey.F13 + (code - 57376);
        if (code >= 57399 && code <= 57408) return (int)ConsoleKey.NumPad0 + (code - 57399);

        return code switch
        {
            27 => (int)ConsoleKey.Escape,
            13 => (int)ConsoleKey.Enter,
            9 => (int)ConsoleKey.Tab,
            127 or 8 => (int)ConsoleKey.Backspace,
            ' ' => (int)ConsoleKey.Spacebar,
            ';' => (int)ConsoleKey.Oem1,
            '=' => (int)ConsoleKey.OemPlus,
            ',' => (int)ConsoleKey.OemComma,
            '-' => (int)ConsoleKey.OemMinus,
            '.' => (int)ConsoleKey.OemPeriod,
            '/' => (int)ConsoleKey.Oem2,
            '`' => (int)ConsoleKey.Oem3,
            '[' => (int)ConsoleKey.Oem4,
            '\\' => (int)ConsoleKey.Oem5,
            ']' => (int)ConsoleKey.Oem6,
            '\'' => (int)ConsoleKey.Oem7,

            57361 => (int)ConsoleKey.PrintScreen,
            57362 => (int)ConsoleKey.Pause,
            57363 => (int)ConsoleKey.Applications,

            57409 => (int)ConsoleKey.Decimal,
            57410 => (int)ConsoleKey.Divide,
            57411 => (int)ConsoleKey.Multiply,
            57412 => (int)ConsoleKey.Subtract,
            57413 => (int)ConsoleKey.Add,
            57414 => (int)ConsoleKey.Enter,
            57417 => (int)ConsoleKey.LeftArrow,   // keypad keys with Num Lock off
            57418 => (int)ConsoleKey.RightArrow,
            57419 => (int)ConsoleKey.UpArrow,
            57420 => (int)ConsoleKey.DownArrow,
            57421 => (int)ConsoleKey.PageUp,
            57422 => (int)ConsoleKey.PageDown,
            57423 => (int)ConsoleKey.Home,
            57424 => (int)ConsoleKey.End,
            57425 => (int)ConsoleKey.Insert,
            57426 => (int)ConsoleKey.Delete,

            57441 => KeyStateTable.LeftShift,
            57442 => KeyStateTable.LeftCtrl,
            57443 => KeyStateTable.LeftAlt,
            57444 => (int)ConsoleKey.LeftWindows,
            57447 => KeyStateTable.RightShift,
            57448 => KeyStateTable.RightCtrl,
            57449 => KeyStateTable.RightAlt,
            57450 => (int)ConsoleKey.RightWindows,
            _ => -1,
        };
    }
}
