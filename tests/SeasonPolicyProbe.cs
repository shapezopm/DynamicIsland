using DynamicIsland;
using Microsoft.Win32;

internal static partial class HolidayProbe
{
    static int CheckSeasonPolicy()
    {
        var dates=new[]{new DateTime(2026,1,1),new DateTime(2026,12,28),new DateTime(2026,12,30),new DateTime(2026,12,31),new DateTime(2027,1,1)};
        foreach(var date in dates)
        {
            Check(SeasonPolicy.Auto(true,SeasonState.Unseen,date),"fresh unseen eligible regardless of date "+date.ToShortDateString());
            Check(!SeasonPolicy.Auto(false,SeasonState.Unseen,date),"existing profile uses non-blocking offer");
            Check(!SeasonPolicy.Auto(true,SeasonState.Offered,date) && !SeasonPolicy.Auto(true,SeasonState.Seen,date),"automatic offer never repeats");
        }
        SeasonPolicy.LocalClock=()=>dates[0];
        Settings.InitializeWelcome();
        Check(Settings.NeedsWelcome && Settings.SeasonAuto && Settings.SeasonNoticeAvailable && Settings.SeasonReplay,"clean profile: automatic envelope and manual replay independent of date");
        Check(Settings.OfferSeason() && !Settings.SeasonAuto && !Settings.SeasonNoticeAvailable && Settings.SeasonAvailable && Settings.SeasonReplay,"offered once but manually accessible even unopened");
        using(var key=Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey))
            Check((int?)key?.GetValue(SeasonPolicy.Key)==(int)SeasonState.Offered,"offer persisted in isolated profile");
        Check(Settings.FinishSeason() && !Settings.SeasonAuto && !Settings.SeasonNoticeAvailable && !Settings.SeasonAvailable && Settings.SeasonReplay,"viewed/skip complete, manual replay remains");
        using(var key=Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey))
            Check((int?)key?.GetValue(SeasonPolicy.Key)==(int)SeasonState.Seen,"seen persisted");
        return 0;
    }
}