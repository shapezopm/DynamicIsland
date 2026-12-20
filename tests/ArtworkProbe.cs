using DynamicIsland;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static class ArtworkProbe
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference Draw(Gadget gadget, Gadget.Model model, DrawingVisual visual, IncrementalHash hash)
    {
        gadget.Play(model, false, TimeSpan.Zero, TimeSpan.FromSeconds(2));
        gadget.BeginAnimation(Gadget.TurnProperty, null);
        var frames = (BitmapSource[])typeof(Gadget).GetField("_frames", Flags)!.GetValue(gadget)!;
        var draw = typeof(Gadget).GetMethod("OnRender", Flags)!.CreateDelegate<Action<DrawingContext>>(gadget);
        var target = new RenderTargetBitmap(58, 45, 96, 96, PixelFormats.Pbgra32);
        var pixels = new byte[58 * 45 * 4];
        foreach (double turn in new double[] { -142, -88.5, -63, -4.25, 12.5 })
        {
            gadget.Turn = turn;
            using (var context = visual.RenderOpen()) draw(context);
            target.Clear();
            target.Render(visual);
            target.CopyPixels(pixels, 58 * 4, 0);
            if (!pixels.Any(b => b != 0)) throw new Exception($"Missing frame {model}");
            hash.AppendData(pixels);
        }
        var weak = new WeakReference(((CroppedBitmap)frames[0]).Source);
        typeof(Gadget).GetMethod("Release", Flags)?.Invoke(gadget, null);
        return weak;
    }

    internal static bool Verify()
    {
        var gadget = new Gadget();
        gadget.Measure(new Size(58, 45));
        gadget.Arrange(new Rect(0, 0, 58, 45));
        var visual = new DrawingVisual();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var sources = Enum.GetValues<Gadget.Model>().Select(model => Draw(gadget, model, visual, hash)).ToArray();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Console.WriteLine($"Gadget pixels={Convert.ToHexString(hash.GetHashAndReset())} retained={sources.Count(source => source.IsAlive)}");
        GC.KeepAlive(gadget);
        GC.KeepAlive(visual);
        return sources.All(source => !source.IsAlive);
    }
}
