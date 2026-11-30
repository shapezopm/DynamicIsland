# Graph Report - DynamicIsland-1.30.0  (2026-12-01)

## Corpus Check
- 194 files · ~149,865 words
- Verdict: corpus is large enough that graph structure adds value.
- Unclassified: 13 file(s) not represented in the graph (top: .otf 4, .ttf 4, (none) 3)

## Summary
- 4679 nodes · 11827 edges · 234 communities (144 shown, 90 thin omitted)
- Extraction: 90% EXTRACTED · 10% INFERRED · 0% AMBIGUOUS · INFERRED: 1186 edges (avg confidence: 0.85)
- Token cost: 0 input · 0 output

## Community Hubs (Navigation)
- MainWindow.AddClockAlarmRow
- Native
- IntPtr
- Window
- Glyph
- MainWindow
- Rect
- ClipboardShelfCapture
- SourceApp
- MediaService
- LyricsResult
- Settings
- FrameworkElement
- Grid
- MainWindow.UpdatePlayerLyrics
- ObsService
- MainWindow
- MainWindow.BuildWeatherHours
- Border
- DrawingContext
- Digits
- Shelf
- DynamicIsland
- View
- Settings
- MainWindow.MainWindow
- LineBar
- WeatherGesture
- Task
- Scrubber
- App.Log
- MainWindow.PublishWeather
- MainWindow
- Build-TrackIdentityIndex.py
- Icon
- Button
- LyricsNormalizer
- AudioService
- Color
- DynamicIslandDiscordBridge.plugin.js
- Task
- AudioService.RefreshDevice
- SpectrumService
- Updater
- Toggle
- Glass
- LyricsSources.Create
- steps
- RowList
- IPropertyStore.GetValue
- Uri
- Spring.Snap
- Digits
- Action
- DynamicIslandDiscordBridge
- steps
- StackPanel
- DiscordService
- MainWindow.SelectPanel
- LyricSource
- WaveBar
- Spring
- Panel
- NetworkService
- Settings.Read
- RoutedEventArgs
- PointerLyric
- WeatherActionBorder
- Toggle
- DateTimeOffset
- Line
- MainWindow.PublishWeather
- UniformGrid
- GradientStop
- PlayerBar
- MediaService.cs
- IAudioClient
- Gadget
- MainWindow
- LyricsMatcher
- MainWindow
- MainWindow
- Segments
- DllImport
- TrackShapeBar
- TimeSpan
- DynamicIsland
- Backdrop
- Ellipse
- DotMatrix
- StarField
- DiscordModels.cs
- Ring
- TextBox
- LyricsCache
- RotateTransform
- ScrollViewer
- Motion.Ms
- SpacePlaybackHook
- CoreAudio.cs
- ClockAlarmPage
- List
- Segments
- HoverPreview
- JsonElement
- Gadget.cs
- ClockAlarmDays
- DotMatrix
- CompactLyric
- Icon
- ReadOnlySpan
- GapSlider
- LookRows
- LyricA
- NextIcon
- SeekLines
- PointerLyricShape
- AGENTS.md
- ScaleTransform
- Art
- Body
- Eq
- Glow
- HeadsetGadget
- PART_Track
- PlayerLyricWait
- PlayerMatrix
- PlayerStars
- SeekTrackShape
- SeekWave
- ShelfZone
- TtmlParser.Parse
- Lyric
- PreserveSig
- LyricFxPlan.Sample
- DrawingSurfaces
- LyricsOffsetStore
- TranslateTransform
- Path
- FrameLoop
- DateTime
- PluginInstaller
- SoundCloudBrowser
- Что умеет
- ClockWheel
- WeatherService
- Geometry
- Result
- Stage
- _clockAlarmEditing
- AreaPicker
- LrclibOptions
- LyricsStatus
- CoverFallback
- LyricsWebSearch
- Cover
- youtube-preview-media-guard.user.js
- DiscordBridgeServer.Command
- LyricsCacheOptions
- MainWindow.BuildAddPage
- Vector
- Op
- SeekPreviewKind
- SoundCloudLike
- Canvas
- AdvanceStep
- AudioService.Sessions
- VoiceDeafenIcon
- Grab
- MessageAvatar
- v1.33.0.md
- Alarm
- DurationOrigin
- MediaSessionSelection.Pick
- Link
- NoticeLogo
- ToggleButton
- Settings.cs
- MediaKey
- DimBrush
- FaintBrush
- WeatherSubpageOpen
- WeatherTyping
- Headset.ChargeAsync

## God Nodes (most connected - your core abstractions)
1. `Window` - 542 edges
2. `DynamicIsland` - 164 edges
3. `MainWindow` - 136 edges
4. `MainWindow` - 118 edges
5. `MediaService` - 97 edges
6. `Native` - 90 edges
7. `TextBlock` - 87 edges
8. `TrackSnapshot` - 81 edges
9. `MainWindow` - 78 edges
10. `LyricsService` - 76 edges

## Surprising Connections (you probably didn't know these)
- `Dynamic Island для Vencord` --references--> `DynamicIslandDiscordBridge`  [INFERRED]
  src/Discord/Vencord/dynamicIslandBridge.desktop/README.md → src/Discord/Vencord/dynamicIslandBridge.desktop/bridge.js
- `AreaPicker` --inherits--> `Window`  [EXTRACTED]
  src/Windows/AreaPicker.cs → MainWindow.xaml
- `MainWindow` --inherits--> `Window`  [EXTRACTED]
  src/Island/MainWindow.Pointer.cs → MainWindow.xaml
- `Glass` --references--> `Window`  [EXTRACTED]
  src/UI/Effects/Glass.cs → MainWindow.xaml
- `SoundCloudBrowser` --inherits--> `Window`  [EXTRACTED]
  src/Media/SoundCloudBrowser.cs → MainWindow.xaml

## Import Cycles
- None detected.

## Communities (234 total, 90 thin omitted)

### Community 0 - "MainWindow.AddClockAlarmRow"
Cohesion: 0.04
Nodes (11): ClockAlarm, SnoozesUsed, ClockAlarmRow, MainWindow, ClockSettingsPage, Alarm, DateTime, Interval (+3 more)

### Community 1 - "Native"
Cohesion: 0.05
Nodes (17): MaterialgramWindowMode, Native, CursorPosition, DispatcherQueueOptions, DISPLAYMODE, ForegroundWindow, InputMessageSource, IsCtrlDown (+9 more)

### Community 2 - "IntPtr"
Cohesion: 0.11
Nodes (4): TaskbarHiddenOpacity, MonitorInfo, MediaWindow, ICompositorInterop

### Community 3 - "Window"
Cohesion: 0.04
Nodes (90): Content, Foreground, Tag, Text, AccentText, ArtistBig, BackdropText, BetterDiscordPluginActionText (+82 more)

### Community 4 - "Glyph"
Cohesion: 0.03
Nodes (59): Glyph, Back, Bars, Battery, Bell, Bolt, Bulge, Check (+51 more)

### Community 5 - "MainWindow"
Cohesion: 0.06
Nodes (11): MiniComponent, All, Hours, Minutes, None, Seconds, Weather, Weekday (+3 more)

### Community 6 - "Rect"
Cohesion: 0.19
Nodes (4): Liquid, Drop, At, Style

### Community 7 - "ClipboardShelfCapture"
Cohesion: 0.12
Nodes (3): ClipboardShelfCapture, ShelfCaptureStore, DefaultDirectory

### Community 9 - "SourceApp"
Cohesion: 0.09
Nodes (4): SourceApp, Destination, SoundCloudPlayer, WindowProc

### Community 10 - "MediaService"
Cohesion: 0.07
Nodes (23): MediaService, Accent, Album, Art, Artist, DisplayDuration, Duration, HasBarPosition (+15 more)

### Community 11 - "LyricsResult"
Cohesion: 0.08
Nodes (14): LyricsContentCleaner, LyricsResult, CacheSource, Empty, ErrorCode, MatchEvidence, ReasonCodes, RetryAt (+6 more)

### Community 12 - "Settings"
Cohesion: 0.10
Nodes (18): Settings, DiscordAvatarCount, DiscordAvatars, DiscordDm, DiscordEnabled, DiscordEveryone, DiscordInGames, DiscordMention (+10 more)

### Community 14 - "Grid"
Cohesion: 0.03
Nodes (73): AlarmCompactView, AlarmTimeUnits, ArtSpot, BrightnessView, BubbleAlarm, BubbleBody, BubbleRecord, BubbleShelfSegment (+65 more)

### Community 15 - "MainWindow.UpdatePlayerLyrics"
Cohesion: 0.08
Nodes (8): PlayerLine, DueAt, Middle, Row, Y, PlayerLyricsBuild, Lines, Rows

### Community 16 - "ObsService"
Cohesion: 0.10
Nodes (9): ObsService, Busy, Bytes, Elapsed, IsReady, Paused, Recording, Scene (+1 more)

### Community 17 - "MainWindow"
Cohesion: 0.05
Nodes (11): MainWindow, ClockAlarmBubbleWidth, ClockRailOnLeft, IsLyricSettling, ShowSeparateWeather, ShowShelfCount, TightAlarmWidth, TightStopwatchWidth (+3 more)

### Community 19 - "MainWindow.BuildWeatherHours"
Cohesion: 0.14
Nodes (3): SoundCloudHeartFill, Visuals, SolidColorBrush

### Community 20 - "Border"
Cohesion: 0.04
Nodes (49): ActualHeight, ChipCorners, ToolTip, Visibility, AccentTiles, AlarmUnitIndicator, ArtPress, BackdropTiles (+41 more)

### Community 21 - "DrawingContext"
Cohesion: 0.12
Nodes (4): Rect, SeekPreview, Kind, Shades

### Community 22 - "Digits"
Cohesion: 0.05
Nodes (40): AlarmCompactText, BigClock, BigTimer, BrightText, BubbleAlarmText, BubbleRecordText, BubbleShelfText, BubbleStopwatchText (+32 more)

### Community 23 - "Shelf"
Cohesion: 0.09
Nodes (13): Shelf, BITMAP, BITMAPINFOHEADER, IShellItemImageFactory, Item, IsPhoto, IsTextNote, Name (+5 more)

### Community 25 - "DynamicIsland"
Cohesion: 0.09
Nodes (5): DynamicIsland.Discord, Провайдеры, Тексты песен и источники, LyricsSecondaryQueries, LyricsDocumentIdentity

### Community 26 - "View"
Cohesion: 0.04
Nodes (46): View, AlarmCompact, Brightness, Charge, ClockAlarm, ClockAlarmAlert, ClockSettings, ClockStopwatch (+38 more)

### Community 27 - "Settings"
Cohesion: 0.09
Nodes (42): Settings, Accent, AppVolume, Backdrop, Clock24Hour, ClockActivitiesInline, ClockActivityPlacement, ClockAlarmFadeIn (+34 more)

### Community 29 - "LineBar"
Cohesion: 0.11
Nodes (13): LineBar, Column, Center, Left, Raised, Right, Rise, Text (+5 more)

### Community 30 - "WeatherGesture"
Cohesion: 0.11
Nodes (15): WeatherGesture, Active, Delta, Kind, Motion, City, Close, Days (+7 more)

### Community 31 - "Task"
Cohesion: 0.08
Nodes (8): Connection, Socket, DiscordRpcClient, HasPluginConnection, InCall, IsConnected, Me, Voice

### Community 32 - "Scrubber"
Cohesion: 0.19
Nodes (5): Scrubber, Maximum, Minimum, Step, Value

### Community 33 - "App.Log"
Cohesion: 0.23
Nodes (3): App, Application, App

### Community 35 - "MainWindow"
Cohesion: 0.04
Nodes (15): MainWindow, CallMediaEnabled, CallMediaMini, CallMediaPrimary, CallMediaTitleOnly, CallTrackInGracePeriod, HoldingCallTrack, MediaPillWidth (+7 more)

### Community 36 - "Build-TrackIdentityIndex.py"
Cohesion: 0.13
Nodes (4): reach(), key(), musicbrainz_index(), source_index()

### Community 37 - "Icon"
Cohesion: 0.06
Nodes (34): AccentChevron, BackdropChevron, BetterDiscordPluginActionIcon, BrightIcon, BubbleWeatherIcon, CompactTrackAccentChevron, EqualizerChevron, FocusIcon (+26 more)

### Community 39 - "Button"
Cohesion: 0.05
Nodes (41): BetterDiscordPluginAction, BetterDiscordPluginExport, ClockAlarmBack, ClockAlarmDeleteAfterRow, ClockAlarmNew, ClockAlarmSave, ClockAlarmSnoozeButton, ClockPlacementRow (+33 more)

### Community 40 - "LyricsNormalizer"
Cohesion: 0.06
Nodes (24): LyricsArtistAliases, LyricsNormalizer, LyricsQuery, Artist, Title, LyricsQueryKind, ArtistSplit, BaseTitleFallback (+16 more)

### Community 41 - "AudioService"
Cohesion: 0.20
Nodes (4): AudioService, Device, Output, IAudioMeterInformation

### Community 42 - "Color"
Cohesion: 0.15
Nodes (4): AvatarImages, LyricFxPaint, Outline, CoverPalette

### Community 43 - "DynamicIslandDiscordBridge.plugin.js"
Cohesion: 0.15
Nodes (25): avatarOf(), connect(), DEFAULTS, discordVersion(), err(), getSettingsPanel(), guard(), later() (+17 more)

### Community 44 - "Task"
Cohesion: 0.08
Nodes (18): TrackSnapshot, IdentityArtistAliases, IdentityPrimaryArtist, IdentityRequiresDuration, LyricsSearchPreference, LyricsSearchPreferences, LyricsService, Candidates (+10 more)

### Community 45 - "AudioService.RefreshDevice"
Cohesion: 0.22
Nodes (4): AudioEndpoint, IMMDevice, IMMDeviceEnumerator, MMDeviceEnumeratorCom

### Community 46 - "SpectrumService"
Cohesion: 0.23
Nodes (3): IAudioCaptureClient, SpectrumService, Active

### Community 47 - "Updater"
Cohesion: 0.07
Nodes (24): ReleaseNotes, Updater, CurrentVersion, DownloadedBytes, ExePath, LatestVersion, OldPath, Percent (+16 more)

### Community 48 - "Toggle"
Cohesion: 0.12
Nodes (3): SoundCloudHeartReveal, Toggle, RectangleGeometry

### Community 49 - "Glass"
Cohesion: 0.13
Nodes (6): Glass, Handle, IsOn, Pane, DesktopComposition, ICompositorDesktopInterop

### Community 50 - "LyricsSources.Create"
Cohesion: 0.08
Nodes (12): BetterLyricsProvider, ILyricsProvider, IProgressiveLyricsProvider, LrclibProvider, RequestResult, LrclibRequestCoordinator, LrcMuxProvider, LyricsCatalogueGroup (+4 more)

### Community 51 - "steps"
Cohesion: 0.08
Nodes (23): GH_TOKEN, TAG, UPDATE_REPOSITORY, jobs, release, name, on, push (+15 more)

### Community 52 - "RowList"
Cohesion: 0.13
Nodes (3): RowList, CellHighlightInset, IsHorizontal

### Community 53 - "IPropertyStore.GetValue"
Cohesion: 0.05
Nodes (35): Avatar, Dimmed, FullBleed, Label, Live, Source, Speaking, Status (+27 more)

### Community 54 - "Uri"
Cohesion: 0.21
Nodes (3): SoundCloudWaveform, Profile, TrackData

### Community 56 - "Spring.Snap"
Cohesion: 0.14
Nodes (3): ClockWheel, Count, Value

### Community 57 - "Digits"
Cohesion: 0.17
Nodes (6): LyricsPresentationControls, Digits, BlurRadius, RollDown, Text, TravelDistance

### Community 59 - "DynamicIslandDiscordBridge"
Cohesion: 0.10
Nodes (7): DynamicIslandDiscordBridge, MESSAGE_TYPES, logger, native, settings, start(), Dynamic Island для Vencord

### Community 60 - "steps"
Cohesion: 0.11
Nodes (18): runs-on, steps, timeout-minutes, jobs, build, name, on, pull_request (+10 more)

### Community 61 - "StackPanel"
Cohesion: 0.09
Nodes (23): BubbleShelf, BubbleShelfCount, BubbleWeather, ClockSettingsChoicesPage, ClockStopwatchLapRows, IdleComponents, IdleWeather, InfoBatRow (+15 more)

### Community 62 - "DiscordService"
Cohesion: 0.09
Nodes (13): DiscordService, ConnectionMode, DiscordVersion, InCall, IsBridgeConnected, IsRpcConnected, JoinedAt, Linked (+5 more)

### Community 64 - "LyricSource"
Cohesion: 0.11
Nodes (18): LyricSource, All, AmllTtmlDb, BetterLyrics, Deezer, Default, Genius, Karalyr (+10 more)

### Community 65 - "WaveBar"
Cohesion: 0.14
Nodes (11): SeekHover, Lift, Magnifier, Wave, WaveBar, Amplitude, Energy, Fill (+3 more)

### Community 66 - "Spring"
Cohesion: 0.13
Nodes (11): Spring, Damping, Stiffness, Target, Value, Velocity, Blob, At (+3 more)

### Community 67 - "Panel"
Cohesion: 0.07
Nodes (27): Panel, ClockAlarm, ClockSettings, ClockStopwatch, Discord, DiscordMessages, DiscordPlugin, DiscordVoice (+19 more)

### Community 68 - "NetworkService"
Cohesion: 0.20
Nodes (4): DelayedAction, NetworkService, State, Tunnels

### Community 69 - "Settings.Read"
Cohesion: 0.15
Nodes (9): ClockAlarms, LastClockTab, Shelf, TimerLastSeconds, TimerPresets, TimerPresetSlot, WeatherCities, WeatherHome (+1 more)

### Community 70 - "RoutedEventArgs"
Cohesion: 0.04
Nodes (3): MainWindow, LookOverflow, UpdateNotesOverflow

### Community 71 - "PointerLyric"
Cohesion: 0.11
Nodes (10): PointerLyric, Below, Gap, HalfHeight, Handle, InColumn, Now, Pose (+2 more)

### Community 72 - "WeatherActionBorder"
Cohesion: 0.06
Nodes (5): LyricsEdit, WeatherActionBorder, ActionPeer, FocusRing, InvokeAction

### Community 74 - "Toggle"
Cohesion: 0.06
Nodes (31): AppVolumeSwitch, AutostartSwitch, Clock24HourSwitch, ClockAlarmDeleteAfterSwitch, ClockAlarmFadeInSwitch, ClockAlarmNoticeSwitch, ClockPausedStopwatchSwitch, ClockWakeSwitch (+23 more)

### Community 75 - "DateTimeOffset"
Cohesion: 0.19
Nodes (8): CacheHeader, PlaybackClock, HasPosition, IsPlaying, LastTimelineReliable, Position, Rate, Stalled

### Community 76 - "Line"
Cohesion: 0.12
Nodes (8): Letter, Line, IsLeaving, LeftAt, Scroll, Seconds, StartedAt, Word

### Community 77 - "MainWindow.PublishWeather"
Cohesion: 0.20
Nodes (5): WeatherCities, WeatherLocation, WeatherPlace, DisplayName, Valid

### Community 78 - "UniformGrid"
Cohesion: 0.15
Nodes (13): AccentStrip, BackdropStrip, ClockAlarmAlertActions, CompactTrackAccentStrip, EqualizerStrip, HoverStrip, LyricChangeStrip, LyricFxStrip (+5 more)

### Community 80 - "GradientStop"
Cohesion: 0.15
Nodes (13): LookEdgeBottom, LookEdgeTop, LyricMaskIn, LyricMaskOut, ShelfEdgeLeft, ShelfEdgeRight, UpdateNotesEdgeBottom, UpdateNotesEdgeTop (+5 more)

### Community 81 - "PlayerBar"
Cohesion: 0.27
Nodes (3): PlayerBar, POINT, Reading

### Community 84 - "Gadget"
Cohesion: 0.15
Nodes (7): Motion, Gadget, Model, Earbuds, Headphones, Speaker, Turn

### Community 85 - "MainWindow"
Cohesion: 0.17
Nodes (7): MainWindow, SeekDisplay, Lines, Plain, TrackShape, Wave, UseTrackShape

### Community 86 - "LyricsMatcher"
Cohesion: 0.07
Nodes (19): LyricsIdentityHypothesis, RequiresConfirmation, RequiresDuration, LyricsMatch, LyricsMatcher, Scored, LyricsMatchEvidence, PreparedLyricsCandidate (+11 more)

### Community 87 - "MainWindow"
Cohesion: 0.07
Nodes (4): MainWindow, DiscordActive, ShowsVoice, VencordPluginConnected

### Community 88 - "MainWindow"
Cohesion: 0.22
Nodes (3): MainWindow, ClockStopwatchActive, ClockStopwatchInIsland

### Community 89 - "Segments"
Cohesion: 0.21
Nodes (7): Segments, Labels, Radius, SelectionColor, SelectionOpacity, SelectionRadius, TrackOpacity

### Community 90 - "DllImport"
Cohesion: 0.24
Nodes (3): QrReader, BITMAPINFOHEADER, Desktop

### Community 93 - "TimeSpan"
Cohesion: 0.13
Nodes (7): LyricTiming, FinalLine, LrcParseResult, TrackDuration, CanMatch, IsKnown, Unknown

### Community 95 - "Backdrop"
Cohesion: 0.40
Nodes (5): Backdrop, Glow, Matrix, MatrixAndStars, Stars

### Community 96 - "Ellipse"
Cohesion: 0.18
Nodes (11): BetterDiscordPluginDot, BubbleRecordDot, DiscordDot, RecordDot, RecordPauseDisc, Ring, TimerDisc, VencordPluginDot (+3 more)

### Community 97 - "DotMatrix"
Cohesion: 0.18
Nodes (4): DotMatrix, Column, Rounding, Squircle

### Community 98 - "StarField"
Cohesion: 0.07
Nodes (14): SpectrumLevels, Moved, this[], BandMeter, Heights, Equalizer, Bars, Dots (+6 more)

### Community 99 - "DiscordModels.cs"
Cohesion: 0.13
Nodes (9): ChatMessage, DeepLink, DiscordUser, HelloInfo, MessageAttachment, MessageAuthor, VoiceChannel, VoiceMember (+1 more)

### Community 101 - "Ring"
Cohesion: 0.33
Nodes (6): BigRing, BubbleRing, LoadingRing, TimerRing, UpdateRing, Ring

### Community 102 - "TextBox"
Cohesion: 0.25
Nodes (8): ClockAlarmLabel, LyricsEditor, LyricsManualArtist, LyricsManualTitle, LyricsSourceDiagnostics, QrInput, WeatherSearch, TextBox

### Community 103 - "LyricsCache"
Cohesion: 0.08
Nodes (13): ProviderSearchResult, NeedsRefresh, LyricsCache, CacheDocument, ByteSize, CreatedUtc, ExpiresUtc, Format (+5 more)

### Community 105 - "RotateTransform"
Cohesion: 0.40
Nodes (5): BoltTurn, FocusTurn, NoticeTurn, SysTurn, RotateTransform

### Community 106 - "ScrollViewer"
Cohesion: 0.20
Nodes (10): ClockAlarmList, ClockSettingsAlarmPage, ClockSettingsMainPage, ClockStopwatchLaps, LyricsSettingsScroll, LyricsSourceScroll, PART_ContentHost, PlayerPlainScroll (+2 more)

### Community 107 - "Motion.Ms"
Cohesion: 0.05
Nodes (10): Name, ShelfOverflow, ShelfTile, Item, Countdown, IsActive, IsRunning, Remaining (+2 more)

### Community 108 - "SpacePlaybackHook"
Cohesion: 0.17
Nodes (3): SpacePlaybackHook, HookProc, AlarmWakeTimer

### Community 109 - "CoreAudio.cs"
Cohesion: 0.35
Nodes (4): IPropertyStore, PropertyKey, PropertyStoreReader, PropVariant

### Community 110 - "ClockAlarmPage"
Cohesion: 0.33
Nodes (6): ClockAlarmPage, Editor, List, Options, Repeat, Tone

### Community 112 - "Segments"
Cohesion: 0.25
Nodes (8): ClockActivityDisplaySegments, ClockPlacementSegments, DiscordAvatarsSegments, DiscordMessageTimeSegments, LyricSourceSegments, MiniWeatherSegments, PointerLyricSegments, Segments

### Community 113 - "HoverPreview"
Cohesion: 0.16
Nodes (7): Hover, Disc, Flow, Magnet, HoverPreview, Kind, Waypoint

### Community 114 - "JsonElement"
Cohesion: 0.10
Nodes (10): CatalogueLyricsProvider, ProviderId, Site, Source, LyricsRemoteCoordinator, LyricsRemoteHttp, NetEaseLyricsProvider, YouTubeMusicLyricsProvider (+2 more)

### Community 115 - "Gadget.cs"
Cohesion: 0.18
Nodes (7): Откуда берутся картинки, Структура DynamicIsland, net8.0-windows10.0.19041.0, Microsoft.Data.Sqlite (8.0.32), Microsoft.Web.WebView2 (1.0.3537.50), ZXing.Net (0.16.11), Microsoft.NET.Sdk

### Community 116 - "ClockAlarmDays"
Cohesion: 0.50
Nodes (4): ClockAlarmDays, Daily, Once, Weekdays

### Community 117 - "DotMatrix"
Cohesion: 0.10
Nodes (6): Aura, Patch, BackdropPreview, Kind, Star, Shimmer

### Community 118 - "CompactLyric"
Cohesion: 0.04
Nodes (32): LyricChange, Drum, Smooth, Wave, CompactLyric, Centring, Cluster, Pieces (+24 more)

### Community 119 - "Icon"
Cohesion: 0.24
Nodes (3): Icon, Stage, Symbol

### Community 121 - "GapSlider"
Cohesion: 0.67
Nodes (3): GapSlider, SizeSlider, Scrubber

### Community 122 - "LookRows"
Cohesion: 0.17
Nodes (12): ClockAlarmDaysRow, ClockAlarmRepeatRows, ClockAlarmRows, ClockAlarmToneRows, ClockSettingsDatePage, ClockTabsRow, DiscordPluginRows, LookRows (+4 more)

### Community 123 - "LyricA"
Cohesion: 0.67
Nodes (3): LyricA, LyricB, CompactLyric

### Community 124 - "NextIcon"
Cohesion: 0.67
Nodes (3): NextIcon, PrevIcon, Skip

### Community 125 - "SeekLines"
Cohesion: 0.67
Nodes (3): SeekLines, SeekPlain, LineBar

### Community 126 - "PointerLyricShape"
Cohesion: 0.67
Nodes (3): PointerLyricShape, Column, Line

### Community 128 - "ScaleTransform"
Cohesion: 0.12
Nodes (14): ArtSize, BoltSize, BubbleScale, DiscordDetachedVoiceScale, FocusSize, InlineClockScale, IslandScale, NoticeSize (+6 more)

### Community 143 - "Lyric"
Cohesion: 0.13
Nodes (5): Lyric, EffectStrength, EffectVisible, Tempo, TextEffect

### Community 144 - "PreserveSig"
Cohesion: 0.13
Nodes (3): IAudioEndpointVolume, IAudioSessionControl2, ISimpleAudioVolume

### Community 145 - "LyricFxPlan.Sample"
Cohesion: 0.20
Nodes (7): LyricFx, Glow, Off, Shimmer, LyricFxFrame, LyricFxLetter, LyricFxPlan

### Community 146 - "DrawingSurfaces"
Cohesion: 0.11
Nodes (6): DrawingSurfaces, Box, ICompositionDrawingSurfaceInterop, Offset, SetMultithreadProtectedCall, UpdateSubresourceCall

### Community 149 - "TranslateTransform"
Cohesion: 0.10
Nodes (20): AlarmUnitMove, ArtMove, BubbleMove, ClockNavigationShift, ClockTabMove, DiscordDetachedVoiceMove, EqMove, InlineClockMove (+12 more)

### Community 151 - "Path"
Cohesion: 0.13
Nodes (15): ClockStopwatchLapMark, ClockStopwatchPauseMark, ClockStopwatchPlayMark, ClockStopwatchResetMark, MessageMark, NoticeMark, NoticeTitleMark, PauseIcon (+7 more)

### Community 152 - "FrameLoop"
Cohesion: 0.12
Nodes (6): FrameLoop, Running, TextEffectPreview, Kind, Preview, Puddle

### Community 153 - "DateTime"
Cohesion: 0.06
Nodes (27): WeatherWebData, HourSlot, SystemSlot, Sky, Clear, Cloudy, Fog, Overcast (+19 more)

### Community 154 - "PluginInstaller"
Cohesion: 0.33
Nodes (5): PluginInstaller, BetterDiscordPath, HasBetterDiscord, HasBetterDiscordPlugin, HasVencord

### Community 159 - "Что умеет"
Cohesion: 0.09
Nodes (18): Галерея DynamicIsland, Островок в движении, Экраны, Шрифты, Discord, Dynamic Island для Windows, QR-код с экрана и погода, Запись в OBS (+10 more)

### Community 161 - "ClockWheel"
Cohesion: 0.33
Nodes (6): AlarmHours, AlarmMinutes, AlarmSeconds, TimerMinutesWheel, TimerSecondsWheel, ClockWheel

### Community 162 - "WeatherService"
Cohesion: 0.13
Nodes (4): WeatherService, Now, PlaceName, State

### Community 164 - "Geometry"
Cohesion: 0.17
Nodes (6): Goo, BubbleInside, ClockRailInside, Light, OppositeBubbleInside, PillInside

### Community 165 - "Result"
Cohesion: 0.22
Nodes (5): SpacePlaybackGesture, Result, Consume, Pass, Toggle

### Community 167 - "Stage"
Cohesion: 0.33
Nodes (6): Stage, Failed, Loading, NoPlace, Off, Ready

### Community 171 - "LrclibOptions"
Cohesion: 0.20
Nodes (10): LrclibOptions, DefaultCooldown, MaxBodyBytes, MaxCandidates, MaxRequests, RefinePlain, RequestSpacing, RequestTimeout (+2 more)

### Community 173 - "LyricsStatus"
Cohesion: 0.09
Nodes (21): LyricsDiagnosticEntry, Providers, LyricsDiagnostics, LyricsProviderDiagnostic, LyricsStatus, Ambiguous, AwaitingVerification, Disabled (+13 more)

### Community 175 - "LyricsWebSearch"
Cohesion: 0.16
Nodes (3): LiriQoProvider, ProviderJson, LyricsWebSearch

### Community 176 - "Cover"
Cohesion: 0.17
Nodes (4): TurnEase, Cover, OutBackEase, Radius

### Community 177 - "youtube-preview-media-guard.user.js"
Cohesion: 0.53
Nodes (4): get(), isVideoPage(), set(), syncRoute()

### Community 179 - "DiscordBridgeServer.Command"
Cohesion: 0.12
Nodes (3): DiscordBridgeServer, IsConnected, Port

### Community 180 - "LyricsCacheOptions"
Cohesion: 0.18
Nodes (11): LyricsCacheOptions, HitTtl, MaxCandidates, MaxDiskBytes, MaxDiskEntries, MaxFileBytes, MaxMemoryBytes, MaxMemoryCandidates (+3 more)

### Community 181 - "MainWindow.BuildAddPage"
Cohesion: 0.12
Nodes (3): LyricMask, WeatherSearchCursor, LinearGradientBrush

### Community 184 - "Op"
Cohesion: 0.15
Nodes (12): Link, Closed, Disabled, Ready, Refused, Op, Event, Hello (+4 more)

### Community 187 - "SeekPreviewKind"
Cohesion: 0.29
Nodes (7): SeekPreviewKind, Lift, Lines, Magnifier, Ripple, TrackShape, Wave

### Community 189 - "SoundCloudLike"
Cohesion: 0.29
Nodes (7): SoundCloudLike, Liked, Pending, SignInRequired, TrackButtonMissing, Unknown, Unliked

### Community 190 - "Canvas"
Cohesion: 0.29
Nodes (7): LyricBox, PlayerLyricLines, PlayerTimedViewport, Shared, WeatherDays, WeatherHours, Canvas

### Community 195 - "VoiceDeafenIcon"
Cohesion: 0.67
Nodes (3): VoiceDeafenIcon, VoiceMuteIcon, VoiceIcon

### Community 196 - "Grab"
Cohesion: 0.40
Nodes (5): Grab, Held, Lean, None, Pull

### Community 198 - "MessageAvatar"
Cohesion: 0.67
Nodes (3): MessageAvatar, NoticeAvatar, Avatar

### Community 205 - "Alarm"
Cohesion: 0.24
Nodes (6): Alarm, AlarmTone, Alternate, Default, Silent, Soft

### Community 215 - "DurationOrigin"
Cohesion: 0.40
Nodes (5): DurationOrigin, LyricsEstimate, MediaSession, ProgressEstimate, Unknown

### Community 219 - "Link"
Cohesion: 0.40
Nodes (5): Link, Mobile, None, Wifi, Wired

### Community 226 - "NoticeLogo"
Cohesion: 0.67
Nodes (3): NoticeLogo, QrGeneratedImage, Image

### Community 228 - "ToggleButton"
Cohesion: 0.50
Nodes (4): MiniHours, MiniMinutes, MiniSeconds, ToggleButton

### Community 229 - "Settings.cs"
Cohesion: 0.40
Nodes (4): DiscordMusicState, Compact, Mini, Normal

### Community 232 - "MediaKey"
Cohesion: 0.40
Nodes (5): MediaKey, NextTrack, PreviousTrack, VolumeDown, VolumeUp

## Knowledge Gaps
- **662 isolated node(s):** `Radius`, `SystemSlot`, `SnoozesUsed`, `Accent`, `Album` (+657 more)
  These have ≤1 connection - possible missing edges or undocumented components. (Counts symbols only; 1057 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **90 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `MainWindow` connect `MainWindow` to `IntPtr`, `Window`, `MainWindow`, `Rect`, `ClipboardShelfCapture`, `MediaService`, `FrameworkElement`, `ObsService`, `MainWindow`, `MainWindow.BuildWeatherHours`, `FrameLoop`, `DateTime`, `View`, `MainWindow.MainWindow`, `Task`, `Color`, `RowList`, `PointerLyric.cs`, `Spring.Snap`, `Action`, `MainWindow.SelectPanel`, `Panel`, `Grab`, `RoutedEventArgs`, `PointerLyric`, `MainWindow.RefreshClockStopwatch`, `DynamicIsland`, `TimeSpan`, `MainWindow.StartShapeLoop`, `Motion.Ms`, `List`, `DotMatrix`?**
  _High betweenness centrality (0.222) - this node is a cross-community bridge._
- **What connects `Radius`, `SystemSlot`, `SnoozesUsed` to the rest of the system?**
  _662 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `MainWindow.AddClockAlarmRow` be split into smaller, more focused modules?**
  _Cohesion score 0.04446608244076598 - nodes in this community are weakly interconnected._
- **Why does `Window` connect `Window` to `ScaleTransform`, `Art`, `Body`, `Eq`, `Glow`, `HeadsetGadget`, `PART_Track`, `PlayerLyricWait`, `PlayerMatrix`, `PlayerStars`, `SeekTrackShape`, `SeekWave`, `ShelfZone`, `Grid`, `MainWindow.BuildWeatherHours`, `Border`, `TranslateTransform`, `Digits`, `Path`, `SoundCloudBrowser`, `ClockWheel`, `MainWindow`, `Icon`, `Button`, `AreaPicker`, `Toggle`, `Glass`, `MainWindow.BuildAddPage`, `Action`, `StackPanel`, `Canvas`, `VoiceDeafenIcon`, `MessageAvatar`, `Toggle`, `UniformGrid`, `GradientStop`, `Ellipse`, `NoticeLogo`, `ToggleButton`, `Ring`, `TextBox`, `RotateTransform`, `ScrollViewer`, `Segments`, `GapSlider`, `LookRows`, `LyricA`, `NextIcon`, `SeekLines`?**
  _High betweenness centrality (0.171) - this node is a cross-community bridge._
- **Should `Native` be split into smaller, more focused modules?**
  _Cohesion score 0.05322947095098994 - nodes in this community are weakly interconnected._
- **Why does `DynamicIsland` connect `DynamicIsland` to `system_windows_threading`, `LyricsResult`, `Settings`, `LyricFxPlan.Sample`, `system_globalization`, `DynamicIsland`, `Result`, `LyricsNormalizer`, `LyricsStatus`, `LyricsSources.Create`, `PointerLyric.cs`, `Spring`, `DynamicIsland`, `App.xaml.cs`, `MediaService.cs`, `IAudioClient`, `MediaSessionSelection.Pick`, `TimeSpan`, `StarField`, `Settings.cs`, `Motion.Ms`, `CoreAudio.cs`, `Gadget.cs`, `Headset.ChargeAsync`?**
  _High betweenness centrality (0.116) - this node is a cross-community bridge._
- **Should `IntPtr` be split into smaller, more focused modules?**
  _Cohesion score 0.10526315789473684 - nodes in this community are weakly interconnected._