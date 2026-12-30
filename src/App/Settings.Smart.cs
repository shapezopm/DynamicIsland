namespace DynamicIsland;

static partial class Settings
{
    internal static bool ShelfNotices => ReadyShelf && ShelfEnabled && Alerts && !GameMode;
    static bool _readyShelf = ReadSwitch(nameof(ReadyShelf), true);
    internal static bool ReadyShelf { get => _readyShelf; set => Write(nameof(ReadyShelf), _readyShelf = value); }
    static bool _outputNotice = ReadSwitch(nameof(OutputNotice), true);
    internal static bool OutputNotice { get => _outputNotice; set => Write(nameof(OutputNotice), _outputNotice = value); }
    static bool _privacy = ReadSwitch(nameof(Privacy), false);
    internal static bool Privacy { get => _privacy; set => Write(nameof(Privacy), _privacy = value); }
    static bool _hideMessages = ReadSwitch(nameof(HideMessages), true);
    internal static bool HideMessages { get => _hideMessages; set => Write(nameof(HideMessages), _hideMessages = value); }
    static bool _hideFiles = ReadSwitch(nameof(HideFiles), true);
    internal static bool HideFiles { get => _hideFiles; set => Write(nameof(HideFiles), _hideFiles = value); }
    static bool _hideMusic = ReadSwitch(nameof(HideMusic), true);
    internal static bool HideMusic { get => _hideMusic; set => Write(nameof(HideMusic), _hideMusic = value); }
    static int _ducking = Math.Clamp(Read(nameof(Ducking), 0), 0, 3);
    internal static int Ducking { get => _ducking; set => Write(nameof(Ducking), _ducking = value); }
    static int _lowPower = Math.Clamp(Read(nameof(LowPower), 2), 0, 3);
    internal static int LowPower { get => _lowPower; set => Write(nameof(LowPower), _lowPower = value); }
}
