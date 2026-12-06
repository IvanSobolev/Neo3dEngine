using Neo3dEngine.LowLevel;

namespace Neo3dEngine;
public class CPUConsoleScreen : Screen
{
    private const string Gradient = " .:!/r(l1Z4H9W8$@";
    
    private readonly Color[] _colorBuffer;
    private readonly char[] _charBuffer;
    private readonly IConsolePresenter _presenter;

    private readonly float _aspectRatio;

    public bool IsTrueColorActive { get; private set; }

    /// <summary>Multiplier applied to scene colors before picking a glyph. 1 = brightness 1.0 maps to the densest glyph.</summary>
    public float Exposure { get; set; } = 1f;
    
    public CPUConsoleScreen() : base(Console.WindowWidth, Console.WindowHeight)
    {
        IsTrueColorActive = TrueColorSupport.Enable(); 
        
        _colorBuffer = new Color[Width * Height];
        _charBuffer = new char[Width * Height];
        _presenter = IsTrueColorActive 
            ? new TrueColorConsolePresenter(Width, Height) 
            : new LegacyConsolePresenter();
        Console.CursorVisible = false;

        float windowAspect = (float)Width / Height;
        float pixelAspect = 11.0f / 24.0f;
        _aspectRatio = windowAspect * pixelAspect;
    }

    protected override Vector2 CalculateUV(int i, int j)
    {
        Vector2 uv = new Vector2((float)i / (Width - 1), (float)j / (Height - 1)) * 2 - 1;
        uv.X *= _aspectRatio;
        uv.Y = -uv.Y;
        return uv;
    }
    
    public override void RenderFrame(Scene scene)
    {
        var tracer = scene.Tracer;
        Parallel.For(0, Height, j =>
        {
            for (int i = 0; i < Width; i++)
            {
                ColorF color = tracer.RenderPixel(CalculateUV(i, j));

                int index = j * Width + i;
                (_charBuffer[index], _colorBuffer[index]) = ToConsoleCell(color);
            }
        });

        var uiElements = scene.UI.GetElements();
        foreach (var element in uiElements)
        {
            DrawTextToBuffer(element.Text, element.Position, element.Color);
        }

        Present();
    }
    
    /// <summary>
    /// Console "tone mapping": the brightness (largest channel) picks the glyph,
    /// the hue at full brightness becomes the character color.
    /// </summary>
    private (char Glyph, Color Color) ToConsoleCell(ColorF color)
    {
        float value = color.MaxComponent;
        if (value <= 0f) return (Gradient[0], Color.Black);

        int glyph = (int)(value * Exposure * (Gradient.Length - 1));
        glyph = int.Clamp(glyph, 0, Gradient.Length - 1);
        return (Gradient[glyph], (color / value).ToColor());
    }

    protected override void Present()
    {
        Console.SetCursorPosition(0, 0);
        _presenter.Present(_charBuffer, _colorBuffer);
    }
    
    public override void DrawText(string text, Vector2Int position, Color color)
    {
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
}
