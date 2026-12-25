using Neo3dEngine.LowLevel;

namespace Neo3dEngine;

/// <summary>
/// Shows a scene in the console using any <see cref="IRayTracer"/> backend:
/// the backend fills a color buffer, this screen turns colors into characters and writes them out.
/// <see cref="CPUConsoleScreen"/> plugs in the CPU backend; a GPU backend plugs in the same way.
/// </summary>
public class ConsoleScreen : Screen, IDisposable
{
    /// <summary>Glyphs from empty to densest; brightness picks one.</summary>
    public const string Gradient = " .:!/r(l1Z4H9W8$@";

    /// <summary>Width / height of a console character cell.</summary>
    public const float CharacterAspect = 11.0f / 24.0f;

    private ColorF[] _radianceBuffer = [];
    private Color[] _colorBuffer = [];
    private char[] _charBuffer = [];
    private readonly IConsolePresenter _presenter;

    // Smoothed per-frame cost of the backend (Tracer.Render) and of the console output (glyphs + terminal write),
    // shown next to the FPS: tells whether the tracer or the terminal limits the frame rate.
    private double _traceMs;
    private double _outputMs;

    public IRayTracer Tracer { get; }

    public bool IsTrueColorActive { get; private set; }

    /// <summary>Multiplier applied to scene colors before picking a glyph. 1 = brightness 1.0 maps to the densest glyph.</summary>
    public float Exposure { get; set; } = 1f;

    /// <summary>
    /// Display gamma for picking glyphs: brightness is raised to 1/Gamma first, so mid-tones get mid-density
    /// glyphs instead of looking too dark. 1 = linear mapping.
    /// </summary>
    public float Gamma { get; set; } = 2.2f;

    /// <summary>
    /// Low bits dropped from each 8-bit color channel before output (rounded), 0..6. Nearby colors become equal, so
    /// the terminal gets fewer color escapes and fewer changed cells per frame; 2 (64 levels per channel) is not
    /// visible on glyphs. 0 = exact colors.
    /// </summary>
    public int ColorQuantization
    {
        get => _quantization;
        set => _quantization = Math.Clamp(value, 0, 6);
    }
    private int _quantization = 2;

    /// <summary>Draws the frame rate in the top-left corner.</summary>
    public bool ShowFps { get; set; } = true;

    /// <summary>Raised after the console window changed size and the buffers were reallocated.</summary>
    public event Action<int, int>? Resized;

    public ConsoleScreen(IRayTracer tracer) : base(0, 0)
    {
        Tracer = tracer;
        IsTrueColorActive = TrueColorSupport.Enable();

        (int width, int height) = ReadWindowSize();
        Resize(width, height);
        _presenter = IsTrueColorActive
            ? new TrueColorConsolePresenter()
            : new LegacyConsolePresenter();
        Console.CursorVisible = false;

        if (IsTrueColorActive) Log.Info($"Screen {Width}x{Height}, tracer {Tracer.Name}, 24-bit color");
        else Log.Warning($"Screen {Width}x{Height}, tracer {Tracer.Name}: true color unavailable, using 16-color ConsoleColor output");
    }

    /// <summary>Current console window size in cells; (0, 0) if it can't be read (e.g. output redirected).</summary>
    private static (int Width, int Height) ReadWindowSize()
    {
        try
        {
            return (Console.WindowWidth, Console.WindowHeight);
        }
        catch
        {
            return (0, 0);
        }
    }

    /// <summary>Follows the console window: called once per frame, reallocates only when the size changed.</summary>
    private bool UpdateSize()
    {
        (int width, int height) = ReadWindowSize();
        if (width == Width && height == Height) return Width >= 2 && Height >= 2;

        Log.Debug($"Console resized {Width}x{Height} -> {width}x{height}");
        Resize(width, height);

        // The old frame was laid out for the old width and is now wrapped/garbled: wipe it.
        _presenter.WaitIdle();
        _presenter.Invalidate();
        try
        {
            Console.Clear();
            Console.CursorVisible = false;
        }
        catch { }

        if (Width >= 2 && Height >= 2) Resized?.Invoke(Width, Height);
        return Width >= 2 && Height >= 2;
    }

    private void Resize(int width, int height)
    {
        Width = width;
        Height = height;
        int size = Math.Max(width, 0) * Math.Max(height, 0);
        _radianceBuffer = new ColorF[size];
        _colorBuffer = new Color[size];
        _charBuffer = new char[size];
    }

    public override void RenderFrame(Scene scene)
    {
        // Window minimized or too small to render: skip the frame, keep the loop running.
        if (!UpdateSize()) return;

        var view = new RenderView(Width, Height, CharacterAspect, GameTime.FrameCount);
        long traceStart = System.Diagnostics.Stopwatch.GetTimestamp();
        Tracer.Render(scene, in view, _radianceBuffer);
        long outputStart = System.Diagnostics.Stopwatch.GetTimestamp();
        _traceMs = Smooth(_traceMs, System.Diagnostics.Stopwatch.GetElapsedTime(traceStart, outputStart).TotalMilliseconds);

        float exposure = Exposure;
        float inverseGamma = Gamma > 0f ? 1f / Gamma : 1f;
        int quantization = _quantization;
        Parallel.For(0, Height, y =>
        {
            int start = y * Width;
            for (int i = start; i < start + Width; i++)
            {
                (_charBuffer[i], _colorBuffer[i]) = ToConsoleCell(_radianceBuffer[i], exposure, inverseGamma, quantization);
            }
        });

        foreach (var element in scene.UI.GetElements())
        {
            DrawTextToBuffer(element.Text, element.Position, element.Color);
        }

        if (ShowFps)
        {
            DrawTextToBuffer($"Fps: {GameTime.GetFps():0.0} [{Tracer.Name}] trace {_traceMs:0.0} ms, output {_outputMs:0.0} ms {_presenter.LastFrameBytes / 1024.0:0.0} KB ",
                Vector2Int.Zero, Color.White);
        }

        Present();
        _outputMs = Smooth(_outputMs, System.Diagnostics.Stopwatch.GetElapsedTime(outputStart).TotalMilliseconds);
    }

    /// <summary>Exponential moving average, so the overlay numbers are readable instead of flickering.</summary>
    private static double Smooth(double average, double sample) => average == 0 ? sample : average + (sample - average) * 0.1;

    /// <summary>
    /// Console "tone mapping": the brightness (largest channel) picks the glyph,
    /// the hue at full brightness becomes the character color.
    /// </summary>
    private static (char Glyph, Color Color) ToConsoleCell(ColorF color, float exposure, float inverseGamma, int quantization)
    {
        float value = color.MaxComponent;
        if (!(value > 0f)) return (Gradient[0], Color.Black);   // also catches NaN

        float brightness = MathF.Pow(MathF.Min(value * exposure, 1f), inverseGamma);
        int glyph = (int)(brightness * (Gradient.Length - 1));
        glyph = int.Clamp(glyph, 0, Gradient.Length - 1);
        Color hue = (color / value).ToColor();
        return (Gradient[glyph], quantization == 0 ? hue : new Color(Quantize(hue.R, quantization), Quantize(hue.G, quantization), Quantize(hue.B, quantization)));
    }

    /// <summary>Rounds to a multiple of 2^bits (255 stays reachable).</summary>
    private static byte Quantize(byte value, int bits)
    {
        int step = 1 << bits;
        return (byte)Math.Min((value + (step >> 1)) & -step, 255);
    }

    protected override void Present()
    {
        _presenter.Present(_charBuffer, _colorBuffer, Width, Height);
    }

    public override void DrawText(string text, Vector2Int position, Color color)
    {
        // Written straight to the console, over the last frame: the next frame must not assume the terminal still shows it.
        _presenter.WaitIdle();
        _presenter.Invalidate();
        try
        {
            Console.SetCursorPosition(position.X, position.Y);

            if (IsTrueColorActive)
            {
                Console.Write($"\x1b[38;2;{color.R};{color.G};{color.B}m{text}\x1b[0m");
            }
            else
            {
                Console.ForegroundColor = color.ToConsoleColor();
                Console.Write(text);
            }
        }
        catch { }
    }

    private void DrawTextToBuffer(string text, Vector2Int pos, Color color)
    {
        for (int i = 0; i < text.Length; i++)
        {
            int x = pos.X + i;
            int y = pos.Y;

            if (x >= 0 && x < Width && y >= 0 && y < Height)
            {
                int index = y * Width + x;
                _charBuffer[index] = text[i];
                _colorBuffer[index] = color;
            }
        }
    }

    public void Dispose()
    {
        _presenter.Dispose();
        Tracer.Dispose();
        GC.SuppressFinalize(this);
    }
}
