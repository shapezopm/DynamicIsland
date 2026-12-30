namespace DynamicIsland;

internal sealed record LyricsPresentation(bool ShowArea, bool ShowTimed, bool ShowText, bool IsSearching,
    string StatusText, string Message, string FullText, string Attribution, string? SourceTooltip,
    bool ShowRetry, bool RetryEnabled, bool CanShowFullText, LyricsService.Line[] StableLines)
{
    static readonly LyricsService.Line[] None = [];
    public string RetryTooltip { get; init; } = IslandLocale.T("media.retry", "Повторить поиск текста");
    // Авторы текста из строк, которые скрыты в тексте (Lyrics by, Композитор и т. п.). Показываются в строке источника.
    public string Credits { get; init; } = "";
    // Any visible document, plain or timed, can be opened in the big editor.
    public bool CanOpenEditor => FullText.Length > 0;

    public static bool IsCurrent(LyricsResult result, TrackSnapshot current) => result.Track?.SameIdentity(current) == true;

    // showUnsynced: false hides text without timings (plain documents) from the island; the sources list still shows them.
    public static LyricsPresentation FromResult(LyricsResult result, DateTimeOffset now, string? preparedFullText = null,
        bool showUnsynced = true)
    {
        ArgumentNullException.ThrowIfNull(result);
        bool shown = result.Track is not null && result.Status is not (LyricsStatus.Idle or LyricsStatus.Disabled);
        bool searching = shown && result.Status == LyricsStatus.Searching;
        bool timed = result.Status == LyricsStatus.Synced && result.Lines.Length > 0
            && result.Track is { PositionQuality: not PositionQuality.Unknown };
        bool hiddenPlain = !showUnsynced && result.Status == LyricsStatus.Plain;
        bool document = result.Status is LyricsStatus.Synced or LyricsStatus.Plain
            || result.Status == LyricsStatus.AwaitingVerification && result.Candidate?.HasValidSync == true;
        string text = shown && document && !hiddenPlain ? preparedFullText ?? TextForResult(result) : "";
        bool ordinary = result.Status == LyricsStatus.Plain && text.Length > 0 || result.Status == LyricsStatus.AwaitingVerification
            && result.Candidate?.HasValidSync == true && text.Length > 0
            || result.Status == LyricsStatus.Synced && !timed && text.Length > 0;
        bool retry = shown && !searching;
        bool enabled = retry && (result.Status != LyricsStatus.RateLimited || result.RetryAt is null || result.RetryAt <= now);
        bool serverUnavailable = result.ErrorCode is "Http503" or "ProviderCooldown503";
        string status = result.Status switch
        {
            LyricsStatus.Searching => IslandLocale.T("media.search", "Ищем текст…"),
            LyricsStatus.Synced => !timed ? IslandLocale.T("media.timeMissing", "Позиция воспроизведения недоступна")
                : result.Track?.PositionQuality == PositionQuality.Estimated ? IslandLocale.T("media.approxSync", "Приблизительная синхронизация") : IslandLocale.T("settings.lyrics","Текст песни"),
            LyricsStatus.Plain => hiddenPlain ? IslandLocale.T("media.unsyncedHidden", "Без синхронизации · скрыт") : IslandLocale.T("media.unsynced", "Без синхронизации"),
            LyricsStatus.AwaitingVerification => ordinary ? IslandLocale.T("media.timeMissing", "Позиция воспроизведения недоступна") : IslandLocale.T("media.moreData", "Не хватает данных для выбора текста"),
            LyricsStatus.Instrumental => IslandLocale.T("media.instrumental", "Инструментальная запись"),
            LyricsStatus.Ambiguous => IslandLocale.T("media.multiple", "Найдено несколько версий"),
            LyricsStatus.NotFound => IslandLocale.T("media.notFound", "Текст не найден"),
            LyricsStatus.ProviderError => IslandLocale.T("media.loadFailed", "Не удалось загрузить текст"),
            LyricsStatus.RateLimited => serverUnavailable ? IslandLocale.T("media.unavailableSource", "Источник временно недоступен") : IslandLocale.T("media.rateLimited", "Поиск временно ограничен"),
            _ => "",
        };
        string message = result.Status switch
        {
            LyricsStatus.AwaitingVerification when !ordinary => IslandLocale.T("media.moreData", "Не хватает данных для выбора текста") + ". " + IslandLocale.T("media.retry", "Повторить поиск текста"),
            LyricsStatus.Plain when hiddenPlain => IslandLocale.T("media.enableUnsynced", "Чтобы показать текст, включите «Без синхронизации» в настройках текста."),
            LyricsStatus.Instrumental => IslandLocale.T("media.instrumental", "Инструментальная запись"),
            LyricsStatus.Ambiguous => IslandLocale.T("media.multiple", "Найдено несколько версий") + ". " + IslandLocale.T("media.retry", "Повторить поиск текста"),
            LyricsStatus.NotFound => IslandLocale.T("media.notFound", "Текст не найден"),
            LyricsStatus.ProviderError => ErrorMessage(result.ErrorCode),
            LyricsStatus.RateLimited => enabled ? IslandLocale.T("media.retry", "Повторить поиск текста")
                : serverUnavailable ? IslandLocale.T("media.unavailableSource", "Источник временно недоступен") + ". " + IslandLocale.T("media.autoRetry", "Повтор станет доступен автоматически.")
                    : IslandLocale.T("media.rateLimited", "Поиск временно ограничен") + ". " + IslandLocale.T("media.autoRetry", "Повтор станет доступен автоматически."),
            _ => "",
        };
        LyricsCandidate? source = shown && (result.Status is LyricsStatus.Synced or LyricsStatus.Plain or LyricsStatus.Instrumental
            || ordinary) ? result.Candidate : null;
        string attribution = source is not null && !string.IsNullOrWhiteSpace(source.ProviderId)
            ? IslandLocale.F("media.source","Источник: {0}",MainWindow.DisplayLyricProvider(source.ProviderId) + (string.IsNullOrWhiteSpace(source.Upstream) ? "" : " · " + source.Upstream)) : "";
        string? tooltip = source?.RecordId is > 0 ? attribution + " · #" + source.RecordId.Value.ToString(IslandLocale.Culture()) : source?.SourceUrl;
        // Search runs in the background; only an actual document expands the player.
        bool expanded = shown && (timed || ordinary);
        string retryTooltip = expanded ? IslandLocale.T("media.retry", "Повторить поиск текста") : status;
        if (!enabled && result.Status == LyricsStatus.RateLimited && result.RetryAt is { } deadline)
        {
            DateTimeOffset local = deadline.ToLocalTime();
            string format = local.Date == now.ToLocalTime().Date ? "T" : "G";
            retryTooltip = (serverUnavailable ? IslandLocale.T("media.unavailableSource","Источник временно недоступен") + ". " : "")
                + IslandLocale.F("media.retryAfter","Повтор после {0}", local.ToString(format,IslandLocale.Culture()));
        }
        string credits = expanded ? LyricsContentCleaner.Credits(SourceTextForResult(result)) : "";
        return new(expanded, timed, ordinary, searching, status, message, text, attribution, tooltip,
            retry, enabled, result.Status == LyricsStatus.Synced && timed && text.Length > 0, timed ? result.Lines : None)
        { RetryTooltip = retryTooltip, Credits = credits };
    }

    public static string TextForResult(LyricsResult result)
    {
        if (result.Status == LyricsStatus.Plain) return LyricsContentCleaner.Text(result.Candidate?.PlainLyrics
            ?? (result.Candidate?.HasValidSync == true ? string.Join('\n', result.Candidate.Lines.Select(line => line.Text)) : ""));
        if (result.Status is not (LyricsStatus.Synced or LyricsStatus.AwaitingVerification)) return "";
        LyricsService.Line[] lines = result.Candidate?.HasValidSync == true ? result.Candidate.Lines
            : result.Status == LyricsStatus.Synced && result.Lines.Length > 0 ? result.Lines
            : result.Candidate?.HasValidSync == true ? result.Candidate.Lines : None;
        return lines.Length == 0 ? "" : LyricsContentCleaner.Text(string.Join(Environment.NewLine, lines.Select(line => line.Text)));
    }

    internal static string SourceTextForResult(LyricsResult result) => result.Candidate is not { } candidate ? ""
        : candidate.HasValidSync ? string.Join(Environment.NewLine, candidate.Lines.Select(line => line.Text)) : candidate.PlainLyrics ?? "";

    static string ErrorMessage(string? code) => code switch
    {
        "Http401" or "Http403" => IslandLocale.T("media.denied", "Доступ запрещён"),
        "WebAccessBlocked" or "WebNoLinks" or "WebPageUnreadable" => "Genius" + " · " + IslandLocale.T("media.loadFailed", "Не удалось загрузить текст") + " · " + IslandLocale.T("media.retry", "Повторить поиск текста"),
        "WebBudgetExceeded" => IslandLocale.T("media.timeout", "Истекло время запроса") + " · " + IslandLocale.T("media.webSearch", "Искать через браузер"),
        "NetEaseUnavailable" => "NetEase" + " · " + IslandLocale.T("media.unavailableSource", "Источник временно недоступен") + " · " + IslandLocale.T("media.retry", "Повторить поиск текста"),
        "NetEaseTimeout" => "NetEase" + " · " + IslandLocale.T("media.timeout", "Истекло время запроса") + " · " + IslandLocale.T("media.retry", "Повторить поиск текста"),
        "YouTubeMusicUnavailable" => "YouTube Music" + " · " + IslandLocale.T("media.unavailableSource", "Источник временно недоступен") + " · " + IslandLocale.T("media.retry", "Повторить поиск текста"),
        "YouTubeMusicTimeout" => "YouTube Music" + " · " + IslandLocale.T("media.timeout", "Истекло время запроса") + " · " + IslandLocale.T("media.retry", "Повторить поиск текста"),
        "MalformedJson" or "MalformedRecord" or "UnexpectedJsonShape" or "UnexpectedContentType" or "PayloadTooLarge"
            => IslandLocale.T("media.badResponse", "Не удалось прочитать ответ источника.") + " · " + IslandLocale.T("media.retry", "Повторить поиск текста"),
        "BudgetExceeded" or "RequestTimeout" or "SearchBudgetExceeded" => IslandLocale.T("media.timeout", "Истекло время запроса") + " · " + IslandLocale.T("media.retry", "Повторить поиск текста"),
        "NetworkError" => IslandLocale.T("media.offline", "Не удалось подключиться. Проверьте интернет."),
        _ => IslandLocale.T("media.unavailableSource", "Источник временно недоступен") + " · " + IslandLocale.T("media.retry", "Повторить поиск текста"),
    };
}
