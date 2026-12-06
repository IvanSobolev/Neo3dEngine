using System.Runtime.CompilerServices;

namespace Neo3dEngine;

internal sealed class TextureData(int width, int height, ColorF[] pixels)
{
    public readonly int Width = width;
    public readonly int Height = height;
    public readonly ColorF[] Pixels = pixels;
}
