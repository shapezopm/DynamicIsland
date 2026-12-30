using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace DynamicIsland;

public partial class MainWindow
{
    readonly Digits _miniClockReference = new() { FontSize = 13.5, FontWeight = FontWeights.SemiBold };
    bool _miniWeatherInBubble;

    void MiniSettings_Click(object sender, RoutedEventArgs e) => ShowPanel(Panel.MiniSettings);

    void WireMiniSettings(FrameworkElement page)
    {
        var rows = (RowList)page.FindName("MiniSettingsRows");
        rows.TrackRowSideEdges();
    }

    void MiniSettingsBack_Click(object sender, RoutedEventArgs e) => ShowPanel(Panel.Settings);

    void IconPacks_Click(object sender, RoutedEventArgs e) => ShowPanel(Panel.IconPacks);

    void IconPacksBack_Click(object sender, RoutedEventArgs e)
    {
        _packOrdering?.Cancel();
        ShowPanel(Panel.Look);
    }

    readonly DependencyObject _iconPackRoot;
    PackOrdering? _packOrdering;

    void WireIconPackPage(FrameworkElement page)
    {
        var scroll = (ScrollViewer)page.FindName("IconPackScroll");
        EnableSmoothListScroll(scroll);
        var list = (RowList)page.FindName("IconPackChoices");
        list.FollowRowMotion = true;
        list.MatchHighlightToRowWidth = true;
        list.HoverInset = 3;
        list.HoverStrength = .65;
        foreach (RadioButton card in list.Children)
        {
            // The compact pack credit keeps the version marker v independent of localized
            // help text. No artist names, handles or version numbers are translated.
            var credit = AutomationProperties.GetHelpText(card);
            var separator = credit.IndexOf('·');
            var lastSpace = credit.LastIndexOf(' ');
            ((Canvas)card.Content).Tag = separator >= 0 && lastSpace > separator
                ? $"{credit[..separator].TrimEnd()}  ·  v{credit[(lastSpace + 1)..].TrimStart('v', 'V')}"
                : credit;
        }
        var selected = list.Children.OfType<RadioButton>().FirstOrDefault(row => Equals(row.Tag, Settings.MiniIconPack));
        if (selected is not null) selected.IsChecked = true;
        _packOrdering = new PackOrdering(list, scroll);
    }

    void IconPack_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: IslandIconPack pack }) return;
        if (Settings.MiniIconPack != pack)
            Settings.MiniIconPack = pack;
        IconPackTheme.SetPack(_iconPackRoot, pack);
    }

    void SyncPackName()
    {
        if (!LoadedPage(View.Look)) return;
        ((TextBlock)LookView.FindName("PackNameText")).Text = Settings.MiniIconPack switch
        {
            IslandIconPack.Animated => "Animated Island",
            IslandIconPack.Puffy => "PuffyPack",
            _ => "Dynamic Island"
        };
    }

    void PackChoice_KeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not RadioButton from || e.Key is not (Key.Up or Key.Down or Key.Home or Key.End)) return;
        var page = _views[View.IconPacks];
        var rows = ((StackPanel)page.FindName("IconPackChoices")).Children.OfType<RadioButton>()
            .Where(row => row.IsEnabled && row.Visibility == Visibility.Visible).ToArray();
        int index = Array.IndexOf(rows, from);
        if (index < 0) return;
        int dest = e.Key switch { Key.Home => 0, Key.End => rows.Length - 1,
            Key.Up => (index + rows.Length - 1) % rows.Length, _ => (index + 1) % rows.Length };
        var target = rows[dest];
        target.Focus();
        target.IsChecked = true;
        target.BringIntoView();
        e.Handled = true;
    }

    void MiniClockPart_Click(object sender, RoutedEventArgs e)
    {
        var button = (ToggleButton)sender;
        var part = Enum.Parse<MiniComponent>((string)button.Tag);
        Settings.MiniComponents = button.IsChecked == true ? Settings.MiniComponents | part : Settings.MiniComponents & ~part;
        UpdateClock();
    }

    void MiniClockFormat_Click(object sender, RoutedEventArgs e)
    {
        bool use24Hours = MiniClockFormatSegments.PickUnderPointer() == 1;
        if (Settings.Clock24Hour == use24Hours) return;
        Settings.Clock24Hour = use24Hours;
        RefreshClockAlarmRows();
        UpdateClock();
    }

    void MiniWeather_Click(object sender, RoutedEventArgs e)
    {
        Settings.MiniWeatherSeparate = MiniWeatherSegments.PickUnderPointer() == 1;
        Settings.MiniComponents |= MiniComponent.Weather;
        if (!Settings.Weather) SetWeather(true);
        UpdateClock();
        UpdateTargets();
        _ = _weather.RefreshAsync();
    }

    void MiniWeekday_Click(object sender, RoutedEventArgs e)
    {
        Settings.MiniComponents ^= MiniComponent.Weekday;
        UpdateClock();
    }

    void SyncMiniBubble(WeatherService.Report? weather)
    {
        bool wantWeather = !MovedAway(Role.Weather) && Settings.MiniComponents.HasFlag(MiniComponent.Weather);
        bool separateWeather = wantWeather && Settings.MiniWeatherSeparate && weather is not null;
        BubbleWeather.Visibility = separateWeather ? Visibility.Visible : Visibility.Collapsed;
        BubbleShelfCount.Visibility = Settings.ShelfEnabled && _shelf.Items.Count > 0 && !_shelfBubbleHidden ? Visibility.Visible : Visibility.Collapsed;
        BubbleWeather.Margin = new Thickness(0, 0, separateWeather && BubbleShelfCount.Visibility == Visibility.Visible ? 12 : 0, 0);
        BubbleWeatherIcon.Kind = weather is { } bubbleReport ? GlyphOf(bubbleReport.Sky, bubbleReport.Night) : Glyph.Cloud;
        BubbleWeatherDegrees.Text = weather is { } bubbleValue ? DescribeDegrees(bubbleValue.Degrees) : "";
    }

    internal static string MiniClockText(DateTime now, MiniComponent parts) => FormatMiniClock(now,parts,Settings.Clock24Hour);

    static string FormatMiniClock(DateTime now, MiniComponent parts,bool use24)
    {
        var values = new List<string>(3);
        bool hours = parts.HasFlag(MiniComponent.Hours);
        if (hours) values.Add(now.ToString(use24 ? "HH" : "%h", CultureInfo.InvariantCulture));
        if (parts.HasFlag(MiniComponent.Minutes)) values.Add(now.ToString("mm", CultureInfo.InvariantCulture));
        if (parts.HasFlag(MiniComponent.Seconds)) values.Add(now.ToString("ss", CultureInfo.InvariantCulture));
        string clock = string.Join(":", values);
        if (!hours || use24) return clock;
        string period = now.ToString("tt", IslandLocale.Culture());
        if (string.IsNullOrWhiteSpace(period)) period = now.ToString("tt", CultureInfo.InvariantCulture);
        return clock + " " + period;
    }

    double MiniWidth(DateTime now,double contentWidth)
    {
        double baseWidth=PillShapes[View.Idle].Width;
        _miniClockReference.FontFamily=IdleClock.FontFamily;
        _miniClockReference.Text=now.ToString("HH:mm",CultureInfo.InvariantCulture);
        _miniClockReference.Measure(new Size(double.PositiveInfinity,PillShapes[View.Idle].Height));
        double padding=Math.Max(0,baseWidth-Math.Ceiling(_miniClockReference.DesiredSize.Width));
        return Math.Max(baseWidth,Math.Ceiling(contentWidth+padding));
    }

    void UpdateMiniIsland(DateTime now, WeatherService.Report? weather)
    {
        MiniComponent configured = Settings.MiniComponents, parts = configured;
        if (ClockPill) parts = MiniComponent.Hours | MiniComponent.Minutes | (parts & MiniComponent.Seconds);
        MiniComponent clockParts = parts;
        if (FullscreenClock)
        {
            clockParts &= MiniComponent.Hours | MiniComponent.Minutes | MiniComponent.Seconds;
            if (clockParts == 0) clockParts = MiniComponent.Hours | MiniComponent.Minutes;
        }
        string clock = !ClockPill && !FullscreenClock && MovedAway(Role.Clock) ? "" : MiniClockText(now, clockParts);
        IdleClock.Text = clock;
        IdleClock.Visibility = clock.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        var culture = IslandLocale.Culture();
        var weekday = culture.TextInfo.ToTitleCase(now.ToString("ddd", culture));
        if (IdleWeekday.Text != weekday) SetShellLabel(IdleWeekday, weekday, ShellLanguage);
        IdleWeekday.Visibility = !FullscreenClock && parts.HasFlag(MiniComponent.Weekday) ? Visibility.Visible : Visibility.Collapsed;
        bool wantWeather = !MovedAway(Role.Weather) && parts.HasFlag(MiniComponent.Weather);
        bool showWeather = !FullscreenClock && wantWeather && !Settings.MiniWeatherSeparate && weather is not null;
        bool weatherInBubble = wantWeather && Settings.MiniWeatherSeparate && weather is not null;
        bool bubbleChanged = _miniWeatherInBubble != weatherInBubble;
        _miniWeatherInBubble = weatherInBubble;
        SyncMiniBubble(weather);
        if (bubbleChanged) UpdateTargets();
        IdleWeather.Visibility = showWeather ? Visibility.Visible : Visibility.Collapsed;
        IdleWeatherIcon.Kind = weather is { } report ? GlyphOf(report.Sky, report.Night) : Glyph.Cloud;
        IdleWeatherDegrees.Text = weather is { } value ? DescribeDegrees(value.Degrees) : "";

        // Spacing belongs only to visible groups, so disabled components leave no holes.
        bool previous = false;
        foreach (FrameworkElement group in new FrameworkElement[] { IdleClock, IdleWeather, IdleWeekday })
        {
            group.Margin = new Thickness(previous && group.Visibility == Visibility.Visible ? 12 : 0, 0, 0, 0);
            previous |= group.Visibility == Visibility.Visible;
        }
        IdleComponents.UpdateLayout();
        IdleComponents.Measure(new Size(double.PositiveInfinity, 34));
        double contentWidth = Math.Ceiling(IdleComponents.DesiredSize.Width);
        double width=MiniWidth(now,contentWidth);
        if (IdleView.Width != width)
        {
            IdleView.Width = width;
            if (_view == View.Idle) UpdateTargets();
        }

        if (!LoadedPage(View.MiniSettings)) return;
        MiniHours.IsChecked = configured.HasFlag(MiniComponent.Hours);
        MiniMinutes.IsChecked = configured.HasFlag(MiniComponent.Minutes);
        MiniSeconds.IsChecked = configured.HasFlag(MiniComponent.Seconds);
        MiniHourValue.Text = MiniClockText(now, MiniComponent.Hours);
        MiniClockFormatSegments.Set(Settings.Clock24Hour ? 1 : 0, MiniSettingsView.IsVisible);
        AutomationProperties.SetName(MiniClockFormatRow, IslandLocale.T("welcome.format", "Формат") + ": " +
            IslandLocale.T(Settings.Clock24Hour ? "welcome.hour24" : "welcome.hour12", Settings.Clock24Hour ? "24 ч" : "12 ч"));
        MiniMinuteValue.Text = now.ToString("mm");
        MiniSecondValue.Text = now.ToString("ss");
        MiniWeatherSegments.Set(Settings.MiniWeatherSeparate ? 1 : 0, MiniSettingsView.IsVisible);
        MiniWeekdaySwitch.Set(configured.HasFlag(MiniComponent.Weekday), MiniSettingsView.IsVisible);
    }
}
