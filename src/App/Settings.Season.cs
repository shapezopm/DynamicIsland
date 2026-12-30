using Microsoft.Win32;
namespace DynamicIsland;

internal enum SeasonState { Unseen, Offered, Seen }
internal static class SeasonPolicy
{
    internal const string Key="Season2027";
    internal static Func<DateTime> LocalClock=()=>DateTime.Now;
    // Campaign availability is independent of the calendar.
    internal static SeasonState Read(object? stored)=>stored is int n && Enum.IsDefined((SeasonState)n)?(SeasonState)n:SeasonState.Unseen;
    internal static bool Auto(bool fresh,SeasonState state,DateTime now)=>fresh&&state==SeasonState.Unseen;
}
static partial class Settings
{
    internal static bool SeasonAvailable => Welcome.Value.Season!=SeasonState.Seen && SeasonReplay;
    internal static bool SeasonNoticeAvailable => Welcome.Value.Season==SeasonState.Unseen && SeasonReplay;
    internal static bool SeasonReplay => true;
    internal static bool SeasonAuto => SeasonPolicy.Auto(Welcome.Value.FirstLaunch,Welcome.Value.Season,SeasonPolicy.LocalClock());
    static bool PersistSeason(SeasonState value)
    {
        try{
            using var key=Registry.CurrentUser.CreateSubKey(AppProfile.SettingsKey);
            key.SetValue(SeasonPolicy.Key,(int)value);
            Welcome.Value.Season=value;
            Welcome.Value.FirstLaunch=false;
            return true;
        }catch(Exception ex){App.Log(ex);return false;}
    }
    internal static bool OfferSeason()=>Welcome.Value.Season==SeasonState.Offered || Welcome.Value.Season==SeasonState.Unseen&&PersistSeason(SeasonState.Offered);
    internal static bool FinishSeason()=>PersistSeason(SeasonState.Seen);
}
