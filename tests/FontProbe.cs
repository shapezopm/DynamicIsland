using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using DynamicIsland;

static class FontProbe
{
    static GlyphRun? FirstRun(Drawing drawing)
    {
        if (drawing is GlyphRunDrawing text) return text.GlyphRun;
        if (drawing is DrawingGroup group)
            foreach (var child in group.Children)
                if (FirstRun(child) is { } run) return run;
        return null;
    }

    // Do not show the actual island or connect its services during measurement.
    public static int Run()
    {
        var window = new MainWindow();
        var faces = new[]
        {
            new Typeface(window.FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            new Typeface(window.FontFamily, FontStyles.Normal, FontWeights.Medium, FontStretches.Normal),
            new Typeface(window.FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            new Typeface((FontFamily)window.FindResource("Display"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal)
        };
        var visual = new DrawingVisual();
        var process = Process.GetCurrentProcess();
        Console.WriteLine($"pid={process.Id}");
        for (int round = 0; round < 4; round++)
        {
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 250; i++)
            {
                foreach (var face in faces)
                {
                    var text = new FormattedText($"Вечерний город {i} • Music", CultureInfo.CurrentUICulture,
                        FlowDirection.LeftToRight, face, 14, Brushes.White, 1);
                    using (var dc = visual.RenderOpen()) dc.DrawText(text, default);
                    if (i == 0 && round == 0)
                    {
                        var glyph = FirstRun(visual.Drawing)!.GlyphTypeface;
                        Console.WriteLine($"{glyph.FontUri.Scheme} {Path.GetFileName(glyph.FontUri.AbsolutePath)} {text.Width:F3}");
                        if (!glyph.FontUri.AbsolutePath.Contains("SF-Pro-",StringComparison.OrdinalIgnoreCase))
                            throw new Exception("Unexpected fallback font");
                    }
                }
            }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - start;
            // Full collection is confined to this standalone test, to compare live objects.
            var live = GC.GetTotalMemory(true);
            process.Refresh();
            Console.WriteLine($"round {round}: allocated={allocated} live={live} private={process.PrivateMemorySize64}");
        }
        GC.KeepAlive(window);
        return 0;
    }
}
