using DynamicIsland;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static class CoverProbe
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    static (BitmapSource Artwork, Color[] Colors, WeakReference Compressed) Decode()
    {
        const int width = 720, height = 480;
        var pixels = new byte[width * height * 3];
        new Random(175).NextBytes(pixels);
        var original = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, pixels, width * 3);
        using var buffer = new MemoryStream(4 * 1024 * 1024);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(original));
        encoder.Save(buffer);
        buffer.Position = 0;
        var (art, palette) = CoverPalette.Decode(buffer);
        return ((BitmapSource)art, palette, new WeakReference(buffer.GetBuffer()));
    }

    internal static bool Verify()
    {
        var (art, palette, compressed) = Decode();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var bitmap = new FormatConvertedBitmap(art, PixelFormats.Bgra32, null, 0);
        int stride = bitmap.PixelWidth * 4;
        var pixels = new byte[bitmap.PixelHeight * stride];
        bitmap.CopyPixels(pixels, stride, 0);
        Console.WriteLine($"Cover {art.PixelWidth}x{art.PixelHeight} frozen={art.IsFrozen} retained={compressed.IsAlive} " +
            $"pixels={Convert.ToHexString(SHA256.HashData(pixels))} palette={string.Join(",", palette)}");
        GC.KeepAlive(art);
        return art.IsFrozen && art.PixelWidth == 192 && art.PixelHeight == 128 && !compressed.IsAlive;
    }
}
