namespace Neo3dEngine;

/// <summary>Writes a frame of glyphs and colors to the terminal.</summary>
internal interface IConsolePresenter : IDisposable
{
    /// <summary>Shows the frame (row-major, <paramref name="width"/> × <paramref name="height"/>); may return before the terminal has it.</summary>
    void Present(char[] chars, Color[] colors, int width, int height);

    /// <summary>The terminal no longer shows the last frame (cleared, written over): the next one is drawn in full.</summary>
    void Invalidate();

    /// <summary>Blocks until the last frame was handed to the terminal; call before writing to the console directly.</summary>
    void WaitIdle();

    /// <summary>Bytes sent for the last frame (0 when unknown).</summary>
    int LastFrameBytes { get; }
}
