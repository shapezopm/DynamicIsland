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
        await Task.WhenAll(_updater.CheckAsync(), Task.Delay(TimeSpan.FromSeconds(2)));
        if (_updater.State != Updater.Stage.Available || _updater.LatestVersion is not { } version
            || _discord.InCall || _panel == Panel.Update) return;

        Notify(Glyph.Update, _orange, "Доступно обновление", $"Версия {version} · Открыть",
            open: () => ShowPanel(Panel.Update), key: StartupUpdateNotice,
            isRelevant: () => !_discord.InCall && _updater.State == Updater.Stage.Available
                && _updater.LatestVersion == version && _panel != Panel.Update);
    }

    void Notify(Glyph icon, SolidColorBrush tint, string title, string text, double seconds = NoticeSeconds, bool force = false, Glyph? from = null, bool warn = false,
        Action? open = null, string? key = null, Func<bool>? isRelevant = null, Geometry? mark = null,
        string? avatar = null, ImageSource? logo = null, string? actionLabel = null)
    {
        EnqueueNotification(View.Notice, seconds, () =>
        {
            Color color = tint.Color;
            bool hasIdentity = avatar != null || logo != null;
            NoticeIcon.SetVisible(mark == null && !hasIdentity);
            NoticeAvatar.SetVisible(avatar != null);
            NoticeAvatar.Label = title;
            NoticeAvatar.Source = avatar;
            NoticeLogo.SetVisible(logo != null);
            NoticeLogo.Source = logo;
            bool markAfterName = avatar != null && mark != null;
            bool showAction = open != null && actionLabel != null;
            NoticeAction.SetVisible(showAction);
            NoticeAction.Content = actionLabel;
            NoticeCopy.Margin = new Thickness(64, 0, showAction ? 100 : 22, 0);
            NoticeTitle.MaxWidth = (markAfterName ? 216 : 234) - (showAction ? 78 : 0);
            NoticeTitleMark.SetVisible(markAfterName);
            NoticeTitleMark.Data = markAfterName ? mark : null;
            NoticeTitleMark.Fill = tint;
            NoticeMark.SetVisible(mark != null && !markAfterName);
            NoticeMark.Data = mark;
            NoticeMark.Stroke = tint;
            NoticeIcon.Kind = icon;
            NoticeIcon.Fill = tint;
            NoticeBack.Background = hasIdentity ? Brushes.Transparent : new SolidColorBrush(Color.FromArgb((byte)(color.A * NoticeBackgroundAlpha), color.R, color.G, color.B));
            NoticeTitle.Text = title;
            NoticeText.Text = text;
            _noticeOpen = open;
            AnimateNoticeIcon(icon, from, warn);
        }, key ?? $"notice:{title}\n{text}", isRelevant, force);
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
        if (!Settings.Network) return;

        if (now.Vpn != was.Vpn)
        {
            string[] before = was.Tunnels, after = now.Tunnels;
            if (after.Except(before).FirstOrDefault() is { } up)
                Notify(Glyph.Vpn, _green, "VPN включён", up, from: Glyph.VpnOff);
            else if (before.Except(after).FirstOrDefault() is { } down)
                Notify(Glyph.VpnOff, _dim, "VPN отключён", down, from: Glyph.Vpn);
            return;
        }

        if (now.Link == NetworkService.Link.None)
        {
            Notify(Glyph.Offline, _red, "Нет сети", "Подключение потеряно", from: Glyph.Wifi);
            return;
        }

        bool wifi = now.Link == NetworkService.Link.Wifi;
        Glyph icon = wifi ? Glyph.Wifi : Glyph.Wired;
        string title = now.Link switch
        {
            NetworkService.Link.Wired => "Ethernet",
            _ when now.Name.Length > 0 => now.Name,
            NetworkService.Link.Wifi => "Wi-Fi",
            _ => "Мобильная сеть",
        };
        if (now.Internet) Notify(icon, _green, title, wifi ? "Wi-Fi подключён" : "Сеть подключена");
        else Notify(icon, _orange, title, "Без доступа к интернету");
    }
}
