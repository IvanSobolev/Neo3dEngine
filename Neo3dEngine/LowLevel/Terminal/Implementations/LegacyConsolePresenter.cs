namespace Neo3dEngine.LowLevel;

/// <summary>16-color output through <see cref="Console.ForegroundColor"/>, for consoles without 24-bit ANSI support.</summary>
internal class LegacyConsolePresenter : IConsolePresenter
{
    private readonly Dictionary<Color, ConsoleColor> _colorCache = new(64);

    private Color _lastColor;
    private ConsoleColor _lastConsoleColor;
    private bool _hasLast;

    public int LastFrameBytes => 0;

    public void Present(char[] charBuffer, Color[] colorBuffer, int width, int height)
    {
        Console.SetCursorPosition(0, 0);
        int bufferLength = Math.Min(charBuffer.Length, width * height);

        _colorCache.Clear();
        _hasLast = false;

        int currentIndex = 0;

        while (currentIndex < bufferLength)
        {
            ConsoleColor currentColor = GetConsoleColor(colorBuffer[currentIndex]);
            int runLength = 0;

            while (currentIndex + runLength < bufferLength &&
                   GetConsoleColor(colorBuffer[currentIndex + runLength]) == currentColor)
            {
                runLength++;
            }

            if (Console.ForegroundColor != currentColor)
            {
                Console.ForegroundColor = currentColor;
            }

            Console.Out.Write(charBuffer, currentIndex, runLength);
            currentIndex += runLength;
        }
    }

    public void Invalidate() { }

    public void WaitIdle() { }

    public void Dispose() { }

    private ConsoleColor GetConsoleColor(Color c)
    {
        if (_hasLast && c == _lastColor)
            return _lastConsoleColor;

        if (!_colorCache.TryGetValue(c, out var consoleColor))
        {
            consoleColor = c.ToConsoleColor();
            _colorCache[c] = consoleColor;
        }

        _lastColor = c;
        _lastConsoleColor = consoleColor;
        _hasLast = true;

        return consoleColor;
    }
}
