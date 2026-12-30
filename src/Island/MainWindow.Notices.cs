using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static DynamicIsland.Motion;

namespace DynamicIsland;

public partial class MainWindow
{
    const double NoticeBackgroundAlpha = 0.2;
    const double NoticeSeconds = 3.2;
    const string StartupUpdateNotice = "startup-update";
    static readonly TimeSpan NoticeIconDelay = TimeSpan.FromMilliseconds(160);

    Action? _noticeOpen;
    bool _startupUpdateChecked;

    async Task CheckStartupUpdateAsync()
    {
        if (_startupUpdateChecked) return;
        _startupUpdateChecked = true;

        // Give Discord time to publish its initial voice state while the release loads.
        await Task.WhenAll(CheckUpdatesAsync(), Task.Delay(TimeSpan.FromSeconds(2)));
        if (_updater.State != Updater.Stage.Available || _updater.LatestVersion is not { } version
            || _discord.InCall || _panel == Panel.Update) return;

        Notify(Glyph.Update, _orange, IslandLocale.T("system.updateAvailable","Доступно обновление"), IslandLocale.F("system.openVersion","Версия {0} · Открыть",version),
            open: () => ShowPanel(Panel.Update), key: StartupUpdateNotice,
            isRelevant: () => !_discord.InCall && _updater.State == Updater.Stage.Available
                && _updater.LatestVersion == version && _panel != Panel.Update);
    }

    void Notify(Glyph icon, SolidColorBrush tint, string title, string text, double seconds = NoticeSeconds, bool force = false, Glyph? from = null, bool warn = false,
        Action? open = null, string? key = null, Func<bool>? isRelevant = null, Geometry? mark = null,
        string? avatar = null, ImageSource? logo = null, string? actionLabel = null, PuffyRole puffyMark = PuffyRole.None,
        Action? shelf = null, string? category = null)
    {

        if (category != null && PausedNotice(category)) return;
        EnqueueNotification(View.Notice, seconds, () =>
        {
            Color color = tint.Color;
            bool hasIdentity = avatar != null || logo != null;
            var shownMark = puffyMark != PuffyRole.None && IconPackTheme.GetPack(NoticeIcon) == IslandIconPack.Puffy
                ? PuffyGlyphRole.NoticeMark(puffyMark) ?? mark : mark;
            NoticeIcon.SetVisible(shownMark == null && !hasIdentity);
            NoticeAvatar.SetVisible(avatar != null);
            NoticeAvatar.Label = title;
            NoticeAvatar.Source = avatar;
            NoticeLogo.SetVisible(logo != null);
            NoticeLogo.Source = logo;
            bool markAfterName = avatar != null && shownMark != null;
            bool showAction = open != null && actionLabel != null;
            _readyShelf = shelf;
            DownloadActions.SetVisible(shelf != null);
            NoticeAction.SetVisible(showAction);
            NoticeAction.Content = actionLabel;
            NoticeCopy.Margin = new Thickness(64, 0, showAction || shelf != null ? 100 : 22, 0);
            NoticeTitle.MaxWidth = (markAfterName ? 216 : 234) - (showAction || shelf != null ? 78 : 0);
            NoticeTitleMark.SetVisible(markAfterName);
            NoticeTitleMark.Data = markAfterName ? shownMark : null;
            NoticeTitleMark.Fill = tint;
            NoticeMark.SetVisible(shownMark != null && !markAfterName);
            NoticeMark.Data = shownMark;
            NoticeMark.Stroke = tint;
            NoticeIcon.Kind = icon;
            NoticeIcon.Fill = tint;
            NoticeBack.Background = hasIdentity ? Brushes.Transparent : new SolidColorBrush(Color.FromArgb((byte)(color.A * NoticeBackgroundAlpha), color.R, color.G, color.B));
            NoticeTitle.Text = title;
            _noticeBody = text;
            _noticeCategory = category;
            NoticeText.Text = RedactedText();
            _noticeOpen = open;
            AnimateNoticeIcon(icon, from, warn);
        }, key ?? $"notice:{title}\n{text}", isRelevant, force, category);
    }

    void NoticeAction_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_view == View.Notice) ToggleOpen();
    }

    void AnimateNoticeIcon(Glyph icon, Glyph? from, bool warn)
    {
        NoticeSize.AnimateScale(null);
        NoticeTurn.BeginAnimation(RotateTransform.AngleProperty, null);
        NoticeMove.BeginAnimation(TranslateTransform.YProperty, null);
        NoticeTurn.CenterY = 0;

        NoticeIcon.Play(from, NoticeIconDelay.TotalSeconds);
        var back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.8 };
        TimeSpan run = TimeSpan.FromMilliseconds(460);
        if (warn)
            NoticeTurn.BeginAnimation(RotateTransform.AngleProperty, Sway(NoticeIconDelay, TimeSpan.FromMilliseconds(620), -15, 13, -10, 7, -3, 0));
        else if (icon == Glyph.Headphones)
            NoticeMove.BeginAnimation(TranslateTransform.YProperty, Delayed(-9, 0, NoticeIconDelay, run, back));
        else if (icon == Glyph.Wired)
            NoticeMove.BeginAnimation(TranslateTransform.YProperty, Delayed(8, 0, NoticeIconDelay, run, back));
        else if (icon == Glyph.Speaker)
            NoticeSize.AnimateScale(Delayed(0.6, 1, NoticeIconDelay, run, new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 1, Springiness = 5 }));
    }

    void OnNetworkChanged(NetworkService.State was, NetworkService.State now)
    {

        if (now.Vpn != was.Vpn)
        {
            string[] before = was.Tunnels, after = now.Tunnels;
            if (after.Except(before).FirstOrDefault() is { } up)
                Notify(Glyph.Vpn, _green, IslandLocale.F("system.conFmt","Подключено: {0}","VPN"), up, from: Glyph.VpnOff);
            else if (before.Except(after).FirstOrDefault() is { } down)
                Notify(Glyph.VpnOff, _dim, IslandLocale.F("system.disconFmt","Отключено: {0}","VPN"), down, from: Glyph.Vpn);
            return;
        }

        if (now.Link == NetworkService.Link.None)
        {
            Notify(Glyph.Offline, _red, IslandLocale.T("system.noNetwork","Нет сети"), IslandLocale.T("system.lost","Подключение потеряно"), from: Glyph.Wifi);
            return;
        }

        bool wifi = now.Link == NetworkService.Link.Wifi;
        Glyph icon = wifi ? Glyph.Wifi : Glyph.Wired;
        string title = now.Link switch
        {
            NetworkService.Link.Wired => "Ethernet",
            _ when now.Name.Length > 0 => now.Name,
            NetworkService.Link.Wifi => "Wi-Fi",
            _ => IslandLocale.T("system.mobile","Мобильная сеть"),
        };
        if (now.Internet) Notify(icon, _green, title, IslandLocale.F("system.conFmt","Подключено: {0}",wifi ? "Wi-Fi" : IslandLocale.T("system.network","Сеть")));
        else Notify(icon, _orange, title, IslandLocale.T("system.noInternet","Без доступа к интернету"));
    }
}
