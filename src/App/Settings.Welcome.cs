using Microsoft.Win32;
using System.Globalization;

namespace DynamicIsland;

internal static class WelcomePolicy
{
    internal const int Pending = 1, Complete = 2;
    internal static int Setup(object? stored, bool hadProfile) => stored switch
    {
        Pending => Pending, Complete => Complete, _ => hadProfile ? Complete : Pending,
    };
    internal static bool IsLocale(string? code) => code!=null && WelcomeLanguages.Map.ContainsKey(code);
    internal static string Locale(object? saved,bool hadProfile,string uiCulture)
        => saved is string code && IsLocale(code) ? WelcomeLanguages.Map[code].Tag
        : hadProfile ? "ru" : "en";
}

static partial class Settings
{
    const string SetupKey = "Welcome2026Setup", LocaleKey = "UiLanguage";
    sealed class WelcomeState
    {
        internal int Setup;
        internal SeasonState Season;
        internal bool FirstLaunch;
        internal string Language = "ru";
        internal bool SystemLanguage;
    }
    static readonly Lazy<WelcomeState> Welcome = new(LoadWelcome);
    // Invoke before any startup service can save defaults; previous versions have no SetupKey.
    internal static void InitializeWelcome() => _ = Welcome.Value;
    static WelcomeState LoadWelcome()
    {
        var state = new WelcomeState { Setup = WelcomePolicy.Complete };
        try
        {
            // Profile-specific reads: the comparison profile must never inherit campaign flags.
            // Sample existence BEFORE creating the key. Even an old profile with default settings is preserved.
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey);
            bool existed = key is not null;
            var rawSetup = key?.GetValue(SetupKey);
            state.Setup = WelcomePolicy.Setup(rawSetup, existed);
            state.FirstLaunch=!existed;
            state.Season = SeasonPolicy.Read(key?.GetValue(SeasonPolicy.Key));
            var saved=key?.GetValue(LocaleKey);
            bool legacy=existed && state.Setup!=WelcomePolicy.Pending;
            state.SystemLanguage=key?.GetValue("UiLanguageMode") is "system";
            state.Language=state.SystemLanguage ? WelcomeLanguages.SystemChoice.Tag : WelcomePolicy.Locale(saved,legacy,WelcomeLanguages.SystemChoice.Tag);
            if (state.Setup==WelcomePolicy.Pending && rawSetup is not WelcomePolicy.Pending)
                Write(SetupKey, state.Setup);
        }
        catch (Exception ex) { App.Log(ex); }
        return state;
    }
    internal static bool FollowWindows=>Welcome.Value.SystemLanguage;
    internal static void SetLanguage(string tag,bool system)
    {
        Welcome.Value.SystemLanguage=system;
        Write("UiLanguageMode",system?"system":"manual",RegistryValueKind.String);
        UiLanguage=tag;
    }
    internal static bool NeedsWelcome => Welcome.Value.Setup == WelcomePolicy.Pending;
    internal static void CompleteWelcome()
    {
        var state = Welcome.Value;
        if (state.Setup != WelcomePolicy.Pending) return;
        // Pin the chosen (or suggested) language before completing first-run.
        Write(LocaleKey,state.Language,RegistryValueKind.String);
        Write(SetupKey,state.Setup = WelcomePolicy.Complete);
    }
    internal static string UiLanguage
    {
        get => Welcome.Value.Language;
        set
        {
            if (!WelcomePolicy.IsLocale(value)) return;
            var state = Welcome.Value;
            state.Language=value;
            Write(LocaleKey,state.Language,RegistryValueKind.String);
        }
    }
}
