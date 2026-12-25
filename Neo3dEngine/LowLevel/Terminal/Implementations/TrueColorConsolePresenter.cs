using System.Text;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// 24-bit ANSI output, built to keep the bytes per frame (what the terminal has to parse) as small as possible:
/// <list type="bullet">
/// <item>delta frames: only cells whose glyph or color changed since the last frame are written, each changed span
/// placed with a cursor move (short gaps are rewritten instead, cheaper than a jump); a full frame every
/// <see cref="FullRedrawInterval"/> frames repairs anything else that wrote to the console;</item>
/// <item>color escapes only when the color really changes, never for blank cells (a space has no visible color);</item>
/// <item>the frame is built as ASCII/encoded bytes (numbers from a table, no strings) and written with one call,
/// inside a synchronized-update block (DEC 2026: no tearing on terminals that support it, ignored elsewhere);</item>
/// <item>the write runs on a worker thread: the terminal takes frame N while the game traces frame N+1.</item>
/// </list>
/// </summary>
internal sealed class TrueColorConsolePresenter : IConsolePresenter
{
    /// <summary>Frames between two full redraws.</summary>
    private const int FullRedrawInterval = 240;
    /// <summary>Unchanged cells shorter than this between two changed spans are rewritten instead of jumped over.</summary>
    private const int MaxRewriteGap = 6;

    private static readonly byte[][] Numbers = Enumerable.Range(0, 1000).Select(i => Encoding.ASCII.GetBytes(i.ToString())).ToArray();

    private readonly Stream _stdout = Console.OpenStandardOutput();
    private readonly Encoding _encoding = Console.OutputEncoding;
    private readonly byte[] _charBytes = new byte[8];

    private byte[] _building = new byte[1 << 16];
    private byte[] _writing = new byte[1 << 16];
    private int _length;
    private Task? _pending;

    // What the terminal shows (after the last submitted frame).
    private char[] _shownChars = [];
    private Color[] _shownColors = [];
    private int _shownWidth, _shownHeight;
    private bool _invalid = true;
    private int _framesSinceFull;

    private Color _currentColor;
    private bool _hasColor;

    public int LastFrameBytes { get; private set; }

    public void Present(char[] chars, Color[] colors, int width, int height)
    {
        int size = width * height;
        bool full = _invalid || width != _shownWidth || height != _shownHeight || ++_framesSinceFull >= FullRedrawInterval;
        if (full)
        {
            if (_shownChars.Length != size)
            {
                _shownChars = new char[size];
                _shownColors = new Color[size];
            }
            _shownWidth = width;
            _shownHeight = height;
            _framesSinceFull = 0;
            _invalid = false;
        }

        _length = 0;
        _hasColor = false;
        Append("\e[?2026h"u8);
        for (int y = 0; y < height; y++)
        {
            int row = y * width;
            int x = 0;
            while (x < width)
            {
                if (!full && Same(chars, colors, row + x)) { x++; continue; }

                // A changed span: extend it over short unchanged gaps.
                int end = x + 1;
                while (end < width)
                {
                    if (full || !Same(chars, colors, row + end)) { end++; continue; }
                    int gap = end;
                    while (gap < width && gap - end < MaxRewriteGap && Same(chars, colors, row + gap)) gap++;
                    if (gap < width && gap - end < MaxRewriteGap) end = gap; // a changed cell follows soon: keep going
                    else break;
                }

                MoveCursor(y, x);
                for (int i = row + x; i < row + end; i++)
                {
                    char c = chars[i];
                    if (c != ' ' && (!_hasColor || colors[i] != _currentColor)) SetColor(colors[i]);
                    AppendChar(c);
                    _shownChars[i] = c;
                    _shownColors[i] = colors[i];
                }
                x = end;
            }
        }
        Append("\e[0m\e[?2026l"u8);
        LastFrameBytes = _length;

        // Hand the bytes to the writer; wait only if it is still busy with the previous frame.
        WaitIdle();
        (_building, _writing) = (_writing, _building);
        byte[] buffer = _writing;
        int length = _length;
        _pending = Task.Run(() =>
        {
            _stdout.Write(buffer, 0, length);
            _stdout.Flush();
        });
    }

    /// <summary>Same glyph and same visible color as what the terminal shows (blank cells ignore color).</summary>
    private bool Same(char[] chars, Color[] colors, int i)
        => chars[i] == _shownChars[i] && (chars[i] == ' ' || colors[i] == _shownColors[i]);

    public void Invalidate() => _invalid = true;

    public void WaitIdle()
    {
        Task? pending = _pending;
        if (pending == null) return;
        _pending = null;
        try { pending.Wait(); }
        catch (AggregateException e)
        {
            // The terminal went away (closed window, broken pipe): nothing to show the frame on.
            Log.Warning("Console write failed", e.InnerException ?? e);
        }
    }

    private void MoveCursor(int y, int x)
    {
        Append("\e["u8);
        AppendNumber(y + 1);
        AppendByte((byte)';');
        AppendNumber(x + 1);
        AppendByte((byte)'H');
    }

    private void SetColor(Color c)
    {
        Append("\e[38;2;"u8);
        AppendNumber(c.R);
        AppendByte((byte)';');
        AppendNumber(c.G);
        AppendByte((byte)';');
        AppendNumber(c.B);
        AppendByte((byte)'m');
        _currentColor = c;
        _hasColor = true;
    }

    private void AppendChar(char c)
    {
        if (c < 0x80)
        {
            AppendByte(c < ' ' ? (byte)' ' : (byte)c); // control characters would move the cursor
            return;
        }
        int count = _encoding.GetBytes([c], _charBytes);
        Append(_charBytes.AsSpan(0, count));
    }

    private void AppendNumber(int value)
    {
        if ((uint)value < (uint)Numbers.Length) Append(Numbers[value]);
        else Append(Encoding.ASCII.GetBytes(value.ToString()));
    }

    private void AppendByte(byte b)
    {
        if (_length == _building.Length) Array.Resize(ref _building, _building.Length * 2);
        _building[_length++] = b;
    }

    private void Append(ReadOnlySpan<byte> bytes)
    {
        if (_length + bytes.Length > _building.Length) Array.Resize(ref _building, Math.Max(_building.Length * 2, _length + bytes.Length));
        bytes.CopyTo(_building.AsSpan(_length));
        _length += bytes.Length;
    }

    public void Dispose()
    {
        WaitIdle();
        _stdout.Dispose();
    }
}
