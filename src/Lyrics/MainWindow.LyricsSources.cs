using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DynamicIsland;

public partial class MainWindow
{
    const double MaxVisibleSourceRowsHeight = 3 * 48;
    static readonly JsonSerializerOptions LyricsReportOptions = new() { WriteIndented = true };

    internal static string DisplayLyricProvider(string id) => id == SourceApp.SpotifyLyricsProvider ? "Spotify · " + IslandLocale.T("media.desktopApp", "Приложение") : id;

    void RefreshLyricsSourceButton(LyricsResult result)
    {
        PlayerLyricSourcesAction.Visibility = _media.HasTrack && Settings.Lyrics ? Visibility.Visible : Visibility.Collapsed;
        bool timed = result.Status == LyricsStatus.Synced && result.Lines.Length > 0
            && result.Track is { PositionQuality: not PositionQuality.Unknown };
        string label = timed ? IslandLocale.T("media.sources", "Источники") : result.Candidate is {} c ? DisplayLyricProvider(c.ProviderId) : IslandLocale.T("media.sources", "Источники");
        string content = label + (_lyrics.IsSearchingSources ? " …" : "") + " ›";
        if (!Equals(PlayerLyricSourcesAction.Content, content)) PlayerLyricSourcesAction.Content = content;
        if (_panel == Panel.LyricsSources) RefreshLyricsSourcePanel();
    }

    void LyricsSources_Click(object sender, RoutedEventArgs e)
    {
        if (PrivateMusic) return;
        e.Handled = true;
        if (CurrentLyricsResult().Track is null) return;
        SetTextEntry(false);
        RefreshLyricsSourcePanel();
        ShowPanel(Panel.LyricsSources);
        if (!Island.IsMouseOver) _collapseTimeout.Start(LongCollapseDelay);
    }

    void RefreshLyricsSourcePanel()
    {
        LyricsResult result = CurrentLyricsResult();
        TrackSnapshot? track = result.Track;
        TrackSnapshot? lookup = _lyrics.SearchTrack ?? track;
        LyricsSourcesTitle.Text = lookup is null ? IslandLocale.T("media.sourceChanged", "Трек сменился")
            : string.IsNullOrWhiteSpace(lookup.Artist) ? lookup.Title : lookup.Artist + " — " + lookup.Title;
        LyricsSourcesTitle.ToolTip = track is null ? null : IslandLocale.F("media.source","Источник: {0}",track.Artist+" — "+track.Title);
        LyricsCandidate[] candidates = _lyrics.Candidates;
        bool spotify = result.Candidate?.ProviderId == SourceApp.SpotifyLyricsProvider;
        LyricsSourceRows.Children.Clear();
        bool hidden = _lyrics.IsOff && track is not null;
        LyricsSourceVisibility.Content = hidden ? IslandLocale.T("media.showLyrics", "Вернуть текст") : IslandLocale.T("media.hideLyrics", "Скрыть текст");
        LyricsSourceVisibility.ToolTip = hidden ? IslandLocale.T("media.showLyrics", "Снова показывать текст этого трека") : IslandLocale.T("media.hideLyrics", "Убрать текст только для этого трека");
        LyricsSourceVisibility.IsEnabled = track is not null && (hidden || result.Candidate is not null || _lyrics.IsSearchingSources);
        LyricsSourceVisibilityState.Text = hidden ? IslandLocale.T("media.trackHidden", "Текст скрыт для этого трека") : IslandLocale.T("media.trackLyrics", "Текст этого трека");
        if (track is not null && !hidden)
        {
            bool automatic = !_lyrics.HasManualSelection && !_lyrics.IsOff;
            AddSourceRow(IslandLocale.T("media.auto", "Автоматически"), automatic, true,
                async () =>
                {
                    if (!_lyrics.HasManualSelection || !track.SameIdentity(CurrentLyricsResult().Track)) return;
                    await _lyrics.UseAutomaticAsync(track);
                }, IslandLocale.T("media.bestSource", "Выбирать лучший доступный вариант"));
            foreach (LyricsCandidate candidate in candidates)
            {
                bool current = SameLyricsSource(candidate, result.Candidate);
                string credit = candidate.Artist + " — " + candidate.Title;
                AddSourceRow(DisplayLyricProvider(candidate.ProviderId) + " · " + (LyricsMatcher.Manual(lookup ?? track, candidate).Status
                    is LyricsStatus.Synced or LyricsStatus.AwaitingVerification ? IslandLocale.T("media.lineSync", "по строкам") : IslandLocale.T("media.plain", "обычный текст")),
                    !automatic && current, LyricsSearchPreferences.ValidCandidate(candidate),
                    () => { _lyrics.SelectCandidate(track, candidate); },
                    automatic && current ? IslandLocale.T("media.selected", "Выбрано") + " · " + credit : credit);
            }
            if (spotify)
                AddSourceRow(DisplayLyricProvider(SourceApp.SpotifyLyricsProvider) + " · " + IslandLocale.T("media.plain", "Обычный текст"), !automatic, false,
                    () => { }, IslandLocale.T("media.selected", "Выбрано") + " · " + ("Spotify") + " · " + IslandLocale.T("media.desktopApp", "Приложение"));
        }
        if (hidden || candidates.Length == 0 && !spotify)
            LyricsSourceRows.Children.Add(new Border
            {
                Margin = new(3, 3, 3, 3), Padding = new(9, 6, 9, 6),
                Child = new TextBlock
                {
                    Text = hidden ? IslandLocale.T("media.otherTracks", "Для остальных треков поиск работает как прежде.") : _lyrics.IsSearchingSources ? IslandLocale.T("media.search", "Поиск продолжается…") : result.Status == LyricsStatus.RateLimited
                        ? IslandLocale.T("media.rateLimited", "Поиск временно ограничен") + ". " + IslandLocale.T("media.autoRetry", "Повтор станет доступен автоматически.") : result.Status == LyricsStatus.ProviderError
                        ? IslandLocale.T("media.unavailableSource", "Источник временно недоступен") : track is not null && SourceApp.DesktopMusicService(track.SourceApp) == "Spotify"
                        ? IslandLocale.T("media.openSpotify", "Если текст есть в Spotify, откройте его кнопкой «Текст» в приложении.") : IslandLocale.T("media.notFound", "Текст не найден"),
                    Foreground = _dim, FontSize = 11.5, TextWrapping = TextWrapping.Wrap,
                },
            });
        LyricsSourceRetry.IsEnabled = track is not null && !_lyrics.HasManualSelection && !_lyrics.IsOff && !_lyrics.IsSearchingSources
            && (result.RetryAt is null || result.RetryAt <= DateTimeOffset.UtcNow);
        LyricsSourceOriginal.Visibility = track is not null && result.Candidate is not null
            ? Visibility.Visible : Visibility.Collapsed;
        LyricsSourceEditText.Visibility = LyricsPresentation.TextForResult(result).Length > 0
            ? Visibility.Visible : Visibility.Collapsed;
        LyricsSourceRows.Measure(new Size(330, double.PositiveInfinity));
        double height = 210 + Math.Clamp(Math.Ceiling(LyricsSourceRows.DesiredSize.Height), 44, MaxVisibleSourceRowsHeight);
        if (LyricsSourcesView.Height != height)
        {
            LyricsSourcesView.Height = height;
            if (_view == View.LyricsSources) UpdateTargets();
        }
    }

    static bool SameLyricsSource(LyricsCandidate candidate, LyricsCandidate? selected) => selected is not null
        && candidate.ProviderId == selected.ProviderId && candidate.RecordId == selected.RecordId
        && candidate.SourceUrl == selected.SourceUrl && candidate.Title == selected.Title && candidate.Artist == selected.Artist
        && candidate.Duration == selected.Duration && candidate.Lines.SequenceEqual(selected.Lines);

    void AddSourceRow(string label, bool selected, bool enabled, Action action, string? hint = null)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(28) });
        var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        copy.Children.Add(new TextBlock { Text = label, FontSize = 12.5, FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
        if (!string.IsNullOrWhiteSpace(hint))
            copy.Children.Add(new TextBlock { Text = hint, FontSize = 10.5, Foreground = _dim,
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(0, 2, 0, 0) });
        grid.Children.Add(copy);
        if (selected)
        {
            var check = new Icon { Kind = Glyph.Check, Fill = Brushes.White, Width = 14, Height = 14,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(check, 1);
            grid.Children.Add(check);
        }
        var row = new Button { Style = (Style)FindResource("SourceOptionButton"), Content = grid,
            IsEnabled = enabled, ToolTip = hint };
        RowList.SetSuppressHover(row, !enabled);
        if (selected)
        {
            row.Background = Shades.White(.10);
            row.BorderBrush = Shades.White(.16);
        }
        System.Windows.Automation.AutomationProperties.SetName(row, selected ? label + ", " + IslandLocale.T("media.selected", "Выбрано") : label);
        row.Click += (_, e) => { e.Handled = true; action(); };
        LyricsSourceRows.Children.Add(row);
    }

    async void LyricsVisibility_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (CurrentLyricsResult().Track is not { } track) return;
        if (_lyrics.IsOff) await _lyrics.ShowTrackLyricsAsync(track);
        else _lyrics.TurnOff(track);
    }

    void LyricsSourcesBack_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        SetTextEntry(false);
        ShowPanel(Panel.Player);
    }

    async void LyricsSourceRetry_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (CurrentLyricsResult().Track is { } track) await _lyrics.RetryAsync(track);
    }

    void LyricsSourceOriginal_Click(object sender, RoutedEventArgs e) { e.Handled = true; OpenLyricsEditor(showSource: true); }

    void LyricsDiagnosticsCopy_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        try
        {
            Clipboard.SetText(LyricsSourceDiagnostics.Text);
            MediaCopyCaption(LyricsDiagnosticsCopy,"media.reportCopied","Отчёт скопирован");
        }
        catch (System.Runtime.InteropServices.ExternalException ex)
        {
            App.Log(ex);
            MediaCopyCaption(LyricsDiagnosticsCopy,"media.reportCopy","Повторить копирование");
        }
    }

    void LyricsSourceDiagnostic_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        LyricsDiagnosticsTitle.Text = LyricsSourcesTitle.Text;
        RefreshLyricsDiagnostics();
        LyricsSourceDiagnostics.ScrollToHome();
        MediaCopyCaption(LyricsDiagnosticsCopy,"media.reportCopy","Скопировать отчёт");
        ShowPanel(Panel.LyricsDiagnostics);
        SetTextEntry(true, LyricsSourceDiagnostics);
    }

    void RefreshLyricsDiagnostics()
    {
        string report = JsonSerializer.Serialize(_lyrics.Diagnostics.Snapshot(), LyricsReportOptions);
        if (LyricsSourceDiagnostics.Text == report) return;
        int selectionStart = LyricsSourceDiagnostics.SelectionStart;
        int selectionLength = LyricsSourceDiagnostics.SelectionLength;
        double scrollOffset = LyricsSourceDiagnostics.VerticalOffset;
        LyricsSourceDiagnostics.Text = report;
        LyricsSourceDiagnostics.Select(selectionStart, selectionLength);
        LyricsSourceDiagnostics.ScrollToVerticalOffset(scrollOffset);
    }

    void LyricsDiagnosticsBack_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        ReturnToLyricsSources();
    }

    void LyricsSourceScroll_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is ScrollViewer scroll) scroll.ScrollToVerticalOffset(scroll.VerticalOffset - e.Delta / 3.0);
        else if (sender is TextBox box) box.ScrollToVerticalOffset(box.VerticalOffset - e.Delta / 3.0);
        e.Handled = true;
    }

    void LyricsSourceScroll_Changed(object sender, ScrollChangedEventArgs e)
    {
        if (LyricsSourceRows.IsMouseOver) LyricsSourceRows.FollowPointer();
    }
}
