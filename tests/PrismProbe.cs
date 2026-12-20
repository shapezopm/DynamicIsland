using DynamicIsland;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static class PrismProbe
{
    internal static int Run()
    {
        var eq = new Equalizer { Bars = 9, Prism = true };
        var draw = typeof(Equalizer).GetMethod("OnRender", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<Action<DrawingContext>>(eq);
        var visual = new DrawingVisual();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var bitmap = new RenderTargetBitmap(60, 40, 96, 96, PixelFormats.Pbgra32);
        var pixels = new byte[60 * 40 * 4];
        foreach (var color in new[] { Colors.White, Colors.SteelBlue, Colors.OrangeRed })
        {
            eq.Fill = new SolidColorBrush(color);
            var size = new Size(45, color == Colors.SteelBlue ? 32 : 16);
            eq.Measure(size);
            eq.Arrange(new Rect(size));
            long start = 0;
            for (int i = -150; i < 600; i++)
            {
                if (i == 0) start = GC.GetAllocatedBytesForCurrentThread();
                eq.Tick(null, .5 + .45 * Math.Sin(i * .05), true, i / 30d, 1d / 30);
                using (var context = visual.RenderOpen()) draw(context);
                if (i % 60 != 0) continue;
                bitmap.Clear();
                bitmap.Render(visual);
                bitmap.CopyPixels(pixels, 60 * 4, 0);
                hash.AppendData(pixels);
            }
            Console.WriteLine($"{color} {(GC.GetAllocatedBytesForCurrentThread()-start)/600} bytes/frame");
        }
        Console.WriteLine(Convert.ToHexString(hash.GetHashAndReset()));
        return 0;
    }
}
