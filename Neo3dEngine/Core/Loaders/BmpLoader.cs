using System.Runtime.CompilerServices;

namespace Neo3dEngine;

internal static class BmpLoader
{
    public static Texture2D Load(string path, bool srgb)
    {
        // 256-entry lookup: byte → linear float (sRGB decode or plain /255).
        Span<float> table = stackalloc float[256];
        for (int i = 0; i < 256; i++)
        {
            float c = i / 255f;
            table[i] = !srgb ? c : c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
        }

        if (!File.Exists(path)) throw new FileNotFoundException($"Texture file not found: {path}");
        byte[] data = File.ReadAllBytes(path);

        if (data.Length < 54 || data[0] != 'B' || data[1] != 'M')
            throw new InvalidDataException($"Not a BMP file: {path}");

        int pixelOffset = BitConverter.ToInt32(data, 10);
        int width = BitConverter.ToInt32(data, 18);
        int rawHeight = BitConverter.ToInt32(data, 22);
        int bitsPerPixel = BitConverter.ToInt16(data, 28);
        int compression = BitConverter.ToInt32(data, 30);

        // 0 = BI_RGB; 3 = BI_BITFIELDS, accepted for the usual 32-bit BGRA layout.
        if ((bitsPerPixel != 24 && bitsPerPixel != 32) || (compression != 0 && compression != 3))
            throw new NotSupportedException($"Only uncompressed 24/32-bit BMP is supported: {path}");

        bool bottomUp = rawHeight > 0;
        int height = Math.Abs(rawHeight);
        int bytesPerPixel = bitsPerPixel / 8;
        int stride = (width * bytesPerPixel + 3) & ~3;

        if (pixelOffset + stride * height > data.Length)
            throw new InvalidDataException($"BMP file is truncated: {path}");

        var pixels = new ColorF[width * height];
        for (int row = 0; row < height; row++)
        {
            int sourceRow = bottomUp ? height - 1 - row : row;   // we store top row first
            int offset = pixelOffset + sourceRow * stride;
            for (int x = 0; x < width; x++)
            {
                int p = offset + x * bytesPerPixel;
                pixels[row * width + x] = new ColorF(table[data[p + 2]], table[data[p + 1]], table[data[p]]);
            }
        }
        return Texture2D.Create(width, height, pixels);
    }
}
