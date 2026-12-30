using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland;
using Microsoft.Win32;

sealed partial class WindowProbe
{
    // --icon-packs-probe --karaoke-rail-picker-probe [--max-scale|--legacy-plain|--saved-ios].
    // The host and registry are isolated; do not activate the working Island.
    int KaraokeRailPicker()
    {
        Settings.Glass = false;
        Settings.Lyrics = false;
        var host = PlaylistSurface();
        var collapse = (DelayedAction)Field("_collapseTimeout").GetValue(window)!;
        var args = Environment.GetCommandLineArgs();
        double scale = args.Contains("--max-scale") ? 1.30 : 1;
        int checks = 0;
        void Require(bool ok, string detail)
        {
            if (!ok) throw new Exception("Karaoke picker: " + detail);
            Console.WriteLine("OK " + detail);
            checks++;
        }
        void GoMenu()
        {
            Method("MorphTo").Invoke(window, [Enum.Parse(Field("_view").FieldType, "Menu")]);
            collapse.Cancel();
            RenderFor(530);
        }
        static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, b));

        host.Show();
        try
        {
            var expected = args.Contains("--saved-ios") ? KaraokeRailStyle.Ios :
                args.Contains("--legacy-plain") ? KaraokeRailStyle.Ordinary : KaraokeRailStyle.Md3;
            Require(Settings.KaraokeRailStyle == expected, "initial style migrates legacy preferences or restores the saved enum");
            Require(Settings.ResolveKaraokeRailStyle(999, true) == KaraokeRailStyle.Md3 &&
                Settings.ResolveKaraokeRailStyle(999, false) == KaraokeRailStyle.Ordinary, "invalid saved styles use the legacy fallback");

            GoMenu();
            var appearance = PackDescendants<Button>(window.MenuView).Single(b =>
                PackDescendants<TextBlock>(b).Any(x => x.Text == "Оформление"));
            Click(appearance); collapse.Cancel(); RenderFor(520);
            Require(Field("_view").GetValue(window)?.ToString() == "Look", "actual Menu → Appearance entry");
            var row = (Button)window.LookView.FindName("KaraokeStyleRow");
            var track = (Button)window.LookView.FindName("SeekStyleRow");
            var tiles = window.KaraokeStyleTiles;
            var strip = window.KaraokeStyleStrip;
            var appearanceRows = window.LookRows.Children;
            int rowIndex = appearanceRows.IndexOf(row);
            Require(rowIndex >= 0 && appearanceRows[rowIndex + 1] == tiles &&
                appearanceRows[rowIndex + 2] == track && appearanceRows[rowIndex + 3] == window.SeekStyleTiles,
                "karaoke and track style are adjacent, each followed only by its own strip");
            var trackCards = window.SeekStyleStrip.Children.Cast<RadioButton>().ToArray();
            int trackChoice = Settings.SeekIos ? 3 : Settings.SeekWave ? 2 : Settings.LineBar ? 0 : 1;
            Require(trackCards.Select(c => new RadioButtonAutomationPeer(c).GetName())
                .SequenceEqual(new[]{"По строкам","SoundCloud","Волна","iOS"}),
                "exactly four accessible track styles in order with iOS last");
            Require(Settings.SeekIos == args.Contains("--saved-ios"),
                "old profiles default to their existing track style; a saved iOS profile restores iOS");
            var trackText = window.SeekStyleText;
            Require(trackText.Text == (string)trackCards[trackChoice].Tag &&
                AutomationProperties.GetItemStatus(track) == trackText.Text &&
                new ButtonAutomationPeer(track).GetName() == "Полоса трека" && trackText.Opacity == 1,
                "track row starts with one right-side value and an accessible status without a fade");
            double RightX(FrameworkElement element, FrameworkElement within) =>
                element.TranslatePoint(new Point(element.ActualWidth, 0), within).X;
            Require(Math.Abs(RightX(window.SeekStyleChevron, track) - RightX(window.KaraokeStyleChevron, row)) < 0.1 &&
                RightX(trackText, track) < window.SeekStyleChevron.TranslatePoint(new Point(), track).X,
                "both chevrons align on the right, with track value before its chevron");
            var cards = strip.Children.Cast<RadioButton>().ToArray();
            Require(!tiles.IsVisible && row.Focusable && new ButtonAutomationPeer(row).GetName() == "Полоса караоке",
                "closed settings row is keyboard accessible and labelled");
            Require(cards.Select(c => new RadioButtonAutomationPeer(c).GetName()).SequenceEqual(new[]{"Обычная","MD3","iOS"}),
                "exactly three labelled radio cards in the requested order");
            Require(cards[(int)expected].IsChecked == true && window.KaraokeStyleText.Text == (string)cards[(int)expected].Tag,
                "saved style selection and closed-row caption agree");

            ((IInvokeProvider)new ButtonAutomationPeer(row).GetPattern(PatternInterface.Invoke)!).Invoke();
            collapse.Cancel(); RenderFor(510);
            Require(tiles.IsVisible && tiles.ActualHeight >= 71 &&
                ((RotateTransform)window.KaraokeStyleChevron.RenderTransform).Angle >= 89,
                "UI Automation opens the native strip and animates the chevron");
            Require(cards.All(c => c.Focusable && c.IsTabStop && c.IsVisible && c.ActualWidth >= 64 && c.ActualHeight == 64 &&
                ReferenceEquals(c.Style, ((RadioButton)window.SeekStyleStrip.Children[0]).Style)),
                "all three reusable PreviewTile targets fit and support keyboard navigation");
            Require(Field("_karaokePage").GetValue(window) is null, "opening the settings does not allocate karaoke");

            foreach (var choice in Enum.GetValues<KaraokeRailStyle>())
            {
                Click(cards[(int)choice]);
                Require(Settings.KaraokeRailStyle == choice && cards.Where(c => c.IsChecked == true).SequenceEqual([cards[(int)choice]]) &&
                    window.KaraokeStyleText.Text == (string)cards[(int)choice].Tag, $"selecting {choice} updates only one card and the caption");
            }
            Require(Field("_karaokePage").GetValue(window) is null, "selecting styles does not allocate karaoke");
            using (var prefs = Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey))
                Require(prefs?.GetValue(nameof(Settings.KaraokeRailStyle)) is int saved && saved == (int)KaraokeRailStyle.Ios,
                    "iOS selection persists as a distinct value in the isolated profile");

            Click(row); RenderFor(62); Click(row); RenderFor(520);
            Require(tiles.IsVisible && tiles.ActualHeight >= 71 && cards[2].IsChecked == true,
                "rapid close/reopen preserves selection");
            Click(track); RenderFor(520);
            Require(!tiles.IsVisible && window.SeekStyleTiles.IsVisible &&
                Math.Abs(window.SeekStyleTiles.ActualHeight - 72) < .1, "same single-open accordion and dimensions as track style");
            Require(trackCards.All(c => c.ActualWidth >= 64 && c.ActualHeight == 64 && c.IsVisible && c.Focusable) &&
                Math.Abs(trackCards[0].ActualWidth - trackCards[3].ActualWidth) <= 1,
                "four equal native cards fit and keep keyboard access");
            var hover = (Settings.SeekHover, Settings.SeekHoverOn, Settings.SeekTrackHover);
            for (int i = 0; i < trackCards.Length; i++)
            {
                Click(trackCards[i]); RenderFor(200);
                Require(trackText.Text == (string)trackCards[i].Tag &&
                    AutomationProperties.GetItemStatus(track) == trackText.Text &&
                    trackCards.Where(c => c.IsChecked == true).SequenceEqual([trackCards[i]]) &&
                    Settings.LineBar == (i == 0) && Settings.SeekWave == (i == 2) && Settings.SeekIos == (i == 3),
                    $"track choice {i} updates only its native card, value, and settings");
                Require(window.SeekHoverRow.IsVisible,
                    $"track choice {i} exposes the cursor effect row");
            }
            Require(hover == (Settings.SeekHover, Settings.SeekHoverOn, Settings.SeekTrackHover),
                "changing tracks does not discard cursor effects preferences");
            using (var prefs = Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey))
                Require(prefs?.GetValue(nameof(Settings.SeekIos)) is int saved && saved == 1,
                    "track iOS persists independently of karaoke");
            RenderFor(130); // Let the previous card's 250-ms outline fade finish before capture.
            Shot("track-style-cards", track, window.SeekStyleTiles, null);
            Click(trackCards[2]); RenderFor(220);
            Require(window.SeekHoverRow.IsVisible && !Settings.SeekIos && Settings.SeekWave,
                "returning from iOS restores compatible hover settings");
            Click(trackCards[3]); RenderFor(220);
            Click(window.SeekHoverRow); RenderFor(350);
            var effects = window.SeekHoverStrip.Children.Cast<ToggleButton>().Where(x => x.IsVisible).ToArray();
            Require(effects is [{ Tag: "Лупа", IsChecked: false }] && window.SeekHoverText.Text == "Выключено",
                "iOS offers exactly the existing Magnifier toggle, off by default");
            // ToggleButtonToggleProvider changes IsChecked but does not raise Click;
            // exercise the framework activation path that both mouse and keyboard invoke.
            var activate = typeof(ToggleButton).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            activate.Invoke(effects[0], null); RenderFor(100);
            Require(Settings.SeekIosMagnifier && effects[0].IsChecked == true && window.SeekHoverText.Text == "Лупа",
                "iOS native toggle enables Magnifier");
            Require(hover == (Settings.SeekHover, Settings.SeekHoverOn, Settings.SeekTrackHover),
                "enabling iOS Magnifier keeps other styles intact");
            activate.Invoke(effects[0], null); RenderFor(100);
            Require(!Settings.SeekIosMagnifier && effects[0].IsChecked == false && window.SeekHoverText.Text == "Выключено",
                "the same native toggle disables Magnifier");
            activate.Invoke(effects[0], null); RenderFor(100);
            Shot("track-ios-hover", window.SeekHoverRow, window.SeekHoverTiles, null);
            Click(track); RenderFor(450);
            Click(trackCards[2]); RenderFor(210);
            Click(window.SeekHoverRow); RenderFor(350);
            Require(window.SeekHoverStrip.Children.Cast<ToggleButton>().Count(x => x.IsVisible) == 3 &&
                hover == (Settings.SeekHover, Settings.SeekHoverOn, Settings.SeekTrackHover), "Wave restores its own card choices");
            Click(track); RenderFor(450); Click(trackCards[3]); RenderFor(200);
            Click(window.SeekHoverRow); RenderFor(360);
            Require(Settings.SeekIosMagnifier && effects[0].IsChecked == true && window.SeekHoverText.Text == "Лупа","iOS restores Magnifier on return");
            Click(row); RenderFor(520);
            Require(tiles.IsVisible && !window.SeekStyleTiles.IsVisible && cards[2].IsChecked == true,
                "returning from track style keeps iOS selected");
            Shot("karaoke-style-cards", row, tiles, track);
            void Shot(string name, FrameworkElement heading, FrameworkElement panel, FrameworkElement? after)
            {
                string? shots = Environment.GetEnvironmentVariable("DYNAMICISLAND_KARAOKE_PICKER_QA");
                if (string.IsNullOrEmpty(shots)) return;

                double height = heading.ActualHeight + panel.ActualHeight + (after?.ActualHeight ?? 0);
                var bmp = new RenderTargetBitmap((int)Math.Ceiling(heading.ActualWidth*scale),
                    (int)Math.Ceiling(height*scale), 96*scale, 96*scale, PixelFormats.Pbgra32);
                var art = new DrawingVisual();
                using (var dc = art.RenderOpen())
                {
                    var r = new Rect(0,0,heading.ActualWidth,height);
                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(25,25,29)),null,r,14,14);
                    dc.DrawRectangle(new VisualBrush(heading),null,new Rect(heading.RenderSize));
                    dc.DrawRectangle(new VisualBrush(panel),null,new Rect(0,heading.ActualHeight,panel.ActualWidth,panel.ActualHeight));
                    if (after != null)
                        dc.DrawRectangle(new VisualBrush(after),null,new Rect(0,heading.ActualHeight+panel.ActualHeight,after.ActualWidth,after.ActualHeight));
                }
                bmp.Render(art);
                var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
                Directory.CreateDirectory(shots);
                using var output = File.Create(Path.Combine(shots,$"{name}-{Math.Round(scale*100)}.png"));
                png.Save(output);
            }
            GoMenu(); Click(appearance); collapse.Cancel(); RenderFor(530);
            Require(window.KaraokeStyleText.Text == "iOS" && cards[2].IsChecked == true &&
                trackText.Text == "iOS" && trackCards[3].IsChecked == true,
                "return to Appearance preserves both selected styles");

            Console.WriteLine($"PASS {checks} karaoke picker assertions at {scale:P0}");
            return 0;
        }
        finally { host.Close(); }
    }
}
