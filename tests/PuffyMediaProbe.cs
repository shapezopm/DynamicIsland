using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland;
using ShapePath = System.Windows.Shapes.Path;

sealed partial class WindowProbe
{
    static byte[] PuffyVoicePixels(VoiceGlyph kind, int side)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
            VoiceIcon.Draw(dc, kind, Brushes.Lime, 0, 0, side, pack: IslandIconPack.Puffy);
        var bmp = new RenderTargetBitmap(side, side, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        byte[] pixels = new byte[side * side * 4];
        bmp.CopyPixels(pixels, side * 4, 0);
        return pixels;
    }

    static byte[] PuffySkipPixels(Skip skip, IslandIconPack pack, double turn)
    {
        const int w = 23, h = 15;
        IconPackTheme.SetPack(skip, pack);
        skip.Turn = turn;
        skip.Measure(new Size(w, h));
        skip.Arrange(new Rect(0, 0, w, h));
        skip.UpdateLayout();
        RenderFor(35);
        var image = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        image.Render(skip);
        byte[] pixels = new byte[w * h * 4];
        image.CopyPixels(pixels, w * 4, 0);
        return pixels;
    }

    void CheckPuffyMedia(Action<bool, string> check)
    {
        foreach (int side in new[] { 10, 16, 20, 26 })
        {
            var kinds = Enum.GetValues<VoiceGlyph>();
            var byKind = kinds.ToDictionary(kind => kind, kind => PuffyVoicePixels(kind, side));
            foreach (var kind in kinds)
            {
                byte[] px = byKind[kind];
                int nonclear = 0, otherColor = 0;
                for (int i = 0; i < px.Length; i += 4)
                {
                    if (px[i + 3] < 30) continue;
                    ++nonclear;
                    if (px[i] != 0 || px[i + 2] != 0 || Math.Abs(px[i + 1] - px[i + 3]) > 1) ++otherColor;
                }
                check(nonclear > side && nonclear < side * side * .64 && otherColor == 0,
                    $"Puffy native {kind} is visible, hollow and respects its own status color at {side}px");
            }
            foreach (var pair in new[] { (VoiceGlyph.Mic, VoiceGlyph.MicOff), (VoiceGlyph.Headset, VoiceGlyph.HeadsetOff) })
                check(!byKind[pair.Item1].SequenceEqual(byKind[pair.Item2]),
                    $"Puffy {pair.Item1} mute/deafen overlay differs at {side}px");
        }

        var skip = new Skip();
        byte[] classic = PuffySkipPixels(skip, IslandIconPack.Dynamic, 0);
        byte[] animated = PuffySkipPixels(skip, IslandIconPack.Animated, 0);
        byte[] puffy = PuffySkipPixels(skip, IslandIconPack.Puffy, 0);
        byte[] puffyMid = PuffySkipPixels(skip, IslandIconPack.Puffy, .42);
        check(classic.Any(b => b > 20) && puffy.Any(b => b > 20) && classic.SequenceEqual(animated),
            "Skip native and Animated appearance is unchanged");
        check(!puffy.SequenceEqual(classic) && !puffyMid.SequenceEqual(puffy)
            && PuffySkipPixels(skip, IslandIconPack.Puffy, 1).SequenceEqual(puffy),
            "Puffy skip keeps its running three-phase cue and returns to the exact hollow pose");
        byte[] back = PuffySkipPixels(new Skip { Back = true }, IslandIconPack.Puffy, 0);
        check(!back.SequenceEqual(puffy) && back.Any(b => b > 20), "Puffy Previous still points the opposite way");

        var root = (DependencyObject)surface.Content;
        var oldPack = IconPackTheme.GetPack(root);
        try
        {
            ShapePath play = window.PlayIcon;
            ShapePath pause = window.PauseIcon;
            ShapePath tint = window.TrackHeartTint;
            ShapePath outline = window.SoundCloudHeartOutline;
            ShapePath fill = (ShapePath)((Grid)window.TrackHeartGlyph).Children[2];
            IconPackTheme.SetPack(root, IslandIconPack.Dynamic);
            RenderFor(80);
            Geometry[] classicData = [play.Data, pause.Data, tint.Data];
            IconPackTheme.SetPack(root, IslandIconPack.Animated);
            RenderFor(80);
            check(play.Data.ToString() == classicData[0].ToString() &&
                  pause.Data.ToString() == classicData[1].ToString() &&
                  tint.Data.ToString() == classicData[2].ToString() &&
                  play.Fill != null && pause.Fill != null,
                "Classic and Animated preserve the original filled playback and liking art");

            IconPackTheme.SetPack(root, IslandIconPack.Puffy);
            RenderFor(100);
            check(play.Data.ToString() != classicData[0].ToString() &&
                  pause.Data.ToString() != classicData[1].ToString() &&
                  play.Fill is null && pause.Fill is null && play.Stroke != null && pause.Stroke != null,
                "Actual player Play/Pause paths switch to Puffy outlines through inherited pack");
            check(tint.Data.ToString() != classicData[2].ToString() &&
                tint.Data.ToString() == outline.Data.ToString() && outline.Data.ToString() == fill.Data.ToString() &&
                ReferenceEquals(fill.Clip, window.SoundCloudHeartReveal),
                "All three Puffy heart layers align and keep the original reveal clip");

            Method("DrawTrackHeart").Invoke(window, [true, false]);
            check(window.SoundCloudHeartReveal.Rect.Height == 18 && Field("_trackHeartLiked").GetValue(window) is true,
                "Locally confirmed like fills Puffy heart through existing visual path");
            Method("DrawTrackHeart").Invoke(window, [false, false]);
            check(window.SoundCloudHeartReveal.Rect.Height == 0 && Field("_trackHeartLiked").GetValue(window) is false,
                "Locally unliked state leaves only the Puffy outline");
            var swap = typeof(MainWindow).GetMethod("SwapIcons", BindingFlags.NonPublic | BindingFlags.Static)!;
            swap.Invoke(null, [play, pause, true]);
            RenderFor(460);
            check(play.Opacity < .1 && pause.Opacity > .9, "Existing playback animation settles on Puffy Pause");
            swap.Invoke(null, [pause, play, true]);
            RenderFor(460);
            check(pause.Opacity < .1 && play.Opacity > .9, "Existing playback animation settles back on Puffy Play");

            check(IconPackTheme.GetPack(window.PrevIcon) == IslandIconPack.Puffy &&
                  IconPackTheme.GetPack(window.VoiceMuteIcon) == IslandIconPack.Puffy &&
                  IconPackTheme.GetPack(window.VoiceDeafenIcon) == IslandIconPack.Puffy,
                "Real media transport and Discord control instances inherit Puffy without a new lifecycle");
            IconPackTheme.SetPack(root, IslandIconPack.Dynamic);
            RenderFor(85);
            check(play.Data.ToString() == classicData[0].ToString() &&
                  pause.Data.ToString() == classicData[1].ToString() &&
                  tint.Data.ToString() == classicData[2].ToString(),
                "Returning to Dynamic restores existing play, pause and heart geometry");
        }
        finally
        {
            IconPackTheme.SetPack(root, oldPack);
        }
    }
}
