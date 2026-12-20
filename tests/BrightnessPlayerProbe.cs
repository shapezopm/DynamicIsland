using System.Reflection;
using DynamicIsland;

internal static class BrightnessPlayerProbe
{
    internal static int Run()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var window = new MainWindow(); // Never shown; no OnLoaded or physical inputs.
        var panel = typeof(MainWindow).GetField("_panel", flags)!;
        var view = typeof(MainWindow).GetField("_view", flags)!;
        var read = typeof(MainWindow).GetMethod("ApplyBrightnessReading", flags)!;
        var hitLimit = typeof(MainWindow).GetMethod("OnBrightnessLimitNotification", flags)!;
        var volume = typeof(MainWindow).GetMethod("ShowPlayerVolume", flags)!;
        panel.SetValue(window, Enum.Parse(panel.FieldType, "Player"));
        view.SetValue(window, Enum.Parse(view.FieldType, "MediaBig"));

        void Expect(bool value, string scenario)
        {
            if (!value) throw new InvalidOperationException(scenario);
            Console.WriteLine("OK " + scenario);
        }

        var initialIcon = window.PlayerVolumeIcon.Kind;
        var initialText = window.PlayerVolumeText.Text;
        read.Invoke(window, [82]);
        Expect(window.PlayerVolumeIcon.Kind == initialIcon && window.PlayerVolumeText.Text == initialText,
            "first brightness reading is silent over album artwork");
        var volumeIcon = window.VolIcon.Kind;
        var volumeText = window.VolText.Text;
        read.Invoke(window, [94]);
        Expect(window.PlayerVolumeIcon.Kind == Glyph.Sun && window.PlayerVolumeText.Text == "94%" &&
            window.PlayerVolume.HasAnimatedProperties, "brightness change reuses animated player cover feedback");
        volume.Invoke(window, [0.72f, false, false]);
        Expect(window.PlayerVolumeIcon.Kind == volumeIcon && window.PlayerVolumeText.Text == "72%",
            "system volume supersedes earlier brightness readout");
        read.Invoke(window, [94]);
        Expect(window.PlayerVolumeText.Text == "72%", "duplicate brightness poll cannot overwrite player volume readout");
        read.Invoke(window, [100]);
        Expect(window.PlayerVolumeIcon.Kind == Glyph.Sun && window.PlayerVolumeText.Text == "100%",
            "reaching the cap shows 100 percent over the artwork");
        volume.Invoke(window, [0.36f, false, false]);
        Thread.Sleep(120); // Let the independent notification fall outside the burst window.
        hitLimit.Invoke(window, [100]);
        Expect(window.PlayerVolumeIcon.Kind == Glyph.Sun && window.PlayerVolumeText.Text == "100%",
            "realistic at-cap event supersedes later volume feedback without changing the volume");
        Expect(window.VolIcon.Kind == volumeIcon && window.VolText.Text == volumeText,
            "brightness never overwrites compact volume state");
        volume.Invoke(window, [0.53f, false, true]);
        Expect(window.PlayerVolumeIcon.Kind == Glyph.Note && window.PlayerVolumeText.Text == "53%",
            "per-application volume still uses the music glyph");
        return 0;
    }
}
