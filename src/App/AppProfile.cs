namespace DynamicIsland;

// An opt-in comparison build reads the usual preferences until overridden.
// Preserve the same mutex, so two islands never compete for the media hooks.
internal static class AppProfile
{
    internal static readonly bool Comparison =
        AppContext.TryGetSwitch("DynamicIsland.Comparison", out var enabled) && enabled;
    internal static string Name => Comparison ? "DynamicIsland.Comparison" : "DynamicIsland";
    internal static readonly string SettingsKey = @"Software\" + Name;
}
