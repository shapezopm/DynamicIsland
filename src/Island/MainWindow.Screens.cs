using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DynamicIsland;

static partial class Settings
{
    static readonly Dictionary<string,int> _content = new(StringComparer.OrdinalIgnoreCase);
    internal static int MonitorContent(string id)
    {
        if (!_content.TryGetValue(id,out int value)) _content[id] = value = Read("MonitorContent."+id,0) & 3;
        return value;
    }
    internal static void MonitorContent(string id,int value) => Write("MonitorContent."+id,_content[id]=value);
    static bool _everywhere = ReadSwitch(nameof(Everywhere),false);
    static bool _move = ReadSwitch(nameof(MoveIslands),true);
    internal static bool Everywhere { get => _everywhere; set => Write(nameof(Everywhere),_everywhere=value); }
    internal static bool MoveIslands { get => _move; set => Write(nameof(MoveIslands),_move=value); }
    internal static int HiddenRoles(string id) => Read("HiddenRoles."+id,0);
    internal static void HiddenRoles(string id,int value) => Write("HiddenRoles."+id,value);
    internal static int Slot(string id,int role) => Math.Clamp(Read($"IslandSlot.{id}.{role}",-1),-1,2);
    internal static void Slot(string id,int role,int value) => Write($"IslandSlot.{id}.{role}",value);
    // Convert the previously implicit home to an explicit enabled screen once.
    // Preserve all existing role bits and disconnected display preferences.
    internal static void MigrateLegacyPinnedDisplay(string alias,string id)
    {
        if(ReadSwitch("MonitorVisibilityExplicit",false) || Read("Display","")!=alias) return;
        Layout(id,Layout(id)|1);
        Write("MonitorVisibilityExplicit",1);
    }
    internal static void InitializeMonitorVisibility(DisplayInfo[] screens)
    {
        if(screens.Length==0 || ReadSwitch("MonitorVisibilityExplicit",false)) return;
        string legacy=Read("Display","");
        if(legacy.Length==0 || legacy=="@active") legacy=screens[MainWindow.ChooseScreen(screens)].Id;
        // A legacy Windows device-name pin is resolved during enumeration;
        // absent aliases must not become permanent settings for a different EDID.
        if(legacy.StartsWith(@"\\.\DISPLAY",StringComparison.OrdinalIgnoreCase) && !screens.Any(d=>d.Id==legacy)) return;
        Layout(legacy,Layout(legacy)|1);
        Write("MonitorVisibilityExplicit",1);
    }
    internal static int Layout(string id) => Read("Layout."+id,0);
    internal static void Layout(string id,int value) => Write("Layout."+id,value);
}

public partial class MainWindow
{
    [Flags] enum Role { Main=1, Weather=2, Discord=4, Notices=8, Clock=16, Timer=32, Record=64 }
    static readonly (Role Kind,string Name,Glyph Icon)[] Roles = [
        (Role.Main,"Остров",Glyph.Rim), (Role.Weather,"Погода",Glyph.Cloud),
        (Role.Discord,"Discord",Glyph.DiscordBrand), (Role.Notices,"Уведомления",Glyph.Bell),
        (Role.Clock,"Часы",Glyph.Clock), (Role.Timer,"Таймер",Glyph.Timer), (Role.Record,"Запись OBS",Glyph.Record)];
    bool ClockPill => _displays.Length > 0 && (Settings.MonitorContent(Home.Id) & 1) != 0;
    static Panel DisplayPanel(string id) => (Settings.MonitorContent(id) & 2) != 0 ? Panel.ClockFace : Panel.Player;

    void MonitorContent_Click(object sender,RoutedEventArgs e)
    {
        if ((uint)_layoutIndex >= (uint)_displays.Length || sender is not Button { Tag:string key } || key is not ("MonitorOpen" or "MonitorClosed")) return;
        var id = _displays[_layoutIndex].Id;
        int bit = key == "MonitorOpen" ? 2 : 1;
        var segments = (Segments)FlexView.FindName(key);
        int picked = segments.PickUnderPointer();
        int before = Settings.MonitorContent(id), after = (before & ~bit) | (picked * bit);
        if (before == after) return;
        Settings.MonitorContent(id,after);
        segments.Set(picked,true);
        // Click routing reads this preference at click time. Only a remote compact
        // pill has an actual satellite window whose geometry/icon needs rebuilding.
        if (bit == 1 && id != Home.Id && IslandShown(_layoutIndex)) RebuildScreens();
        else if (bit == 1 && id == Home.Id) { UpdateClock(); UpdateView(); UpdateTargets(); }
    }

    int _layoutIndex = -1;
    bool _synchronizingMonitorControls;
    readonly Dictionary<string,Role> _layouts = new();
    readonly Dictionary<(string,Role),int> _slots = new();
    Role _away, _movingRole, _hiddenHome;
    const int CenterSlot = 1;
    int SlotOf(DisplayInfo d,Role role) => role==Role.Main ? CenterSlot : _slots.GetValueOrDefault((d.Id,role),CenterSlot);

    Role NativeRoles
    {
        get
        {
            Role roles=Role.Timer|Role.Record;
            if (Settings.Alerts) roles|=Role.Notices;
            if (Settings.Weather && Settings.MiniComponents.HasFlag(MiniComponent.Weather)) roles|=Role.Weather;
            if ((Settings.MiniComponents & (MiniComponent.Hours|MiniComponent.Minutes|MiniComponent.Seconds))!=0) roles|=Role.Clock;
            if (DiscordActive && Settings.DiscordVoice) roles|=Role.Discord;
            return roles;
        }
    }

    Role EffectiveRoles(DisplayInfo d)
    {
        Role roles=LayoutOf(d);
        if (d==Home) roles|=NativeRoles & ~_away;
        if(IslandShown(Array.IndexOf(_displays,d))) roles|=Role.Main;
        else roles&=~Role.Main;
        return roles;
    }

    void AssignRole(DisplayInfo d,Role role,bool enabled)
    {
        var flags=(Role)Settings.Layout(d.Id);
        Settings.Layout(d.Id,(int)(enabled ? flags|role : flags&~role));
        // An explicit choice belongs to the selected display, not whichever
        // monitor happens to own the full Island window at this moment.
        var hidden=(Role)Settings.HiddenRoles(d.Id);
        Settings.HiddenRoles(d.Id,(int)(enabled ? hidden&~role : hidden|role));
        if (!enabled) Settings.Slot(d.Id,(int)role,-1);
    }

    bool MovedAway(Role role) => (_away & role) != 0;
    Role LayoutOf(DisplayInfo display) => _layouts.GetValueOrDefault(display.Id);

    void AllScreens_Click(object sender,RoutedEventArgs e)
    {
        Settings.Everywhere = !Settings.Everywhere;
        ApplyMonitorPresence();
        if(_monitorPickerOpen) SyncMapVisuals(true);
    }

    void DragScreens_Click(object sender,RoutedEventArgs e)
    {
        Settings.MoveIslands = !Settings.MoveIslands;
        RefreshFlex();
    }

    bool ExplicitlyEnabled(string id)=>(Settings.Layout(id)&(int)Role.Main)!=0;
    bool HasEnabledDisplays()=>_displays.Any(d=>ExplicitlyEnabled(d.Id));
    bool IslandShown(int index) => (uint)index<(uint)_displays.Length &&
        (Settings.Everywhere || ExplicitlyEnabled(_displays[index].Id) ||
            (!HasEnabledDisplays() && index==SystemPrimaryIndex));
    int EnabledDisplayCount()=>Enumerable.Range(0,_displays.Length).Count(IslandShown);
    int FirstEnabledDisplay()=>IslandShown(SystemPrimaryIndex)?SystemPrimaryIndex:
        Enumerable.Range(0,_displays.Length).First(IslandShown);

    static void SetIslandPresence(string id, bool visible)
    {
        int flags=Settings.Layout(id);
        int next=visible ? flags | (int)Role.Main : flags & ~(int)Role.Main;
        if (next!=flags) Settings.Layout(id,next);
    }

    void LeaveAllScreens()
    {
        if(!Settings.Everywhere) return;
        foreach(var screen in _displays) SetIslandPresence(screen.Id,true);
        Settings.Everywhere=false;
    }

    void MaterializeFallback()
    {
        // Only a deliberate change can turn an emergency fallback into a saved
        // choice. Unplug/replug alone never changes the disconnected preference.
        if(!Settings.Everywhere && !HasEnabledDisplays()) SetIslandPresence(_displays[SystemPrimaryIndex].Id,true);
    }

    void ApplyMonitorPresence()
    {
        if(!IslandShown(_primaryIndex) && !_hostForActivity)
        {
            _hostDisplayId=null;
            CenterOnScreen();
            CheckFullscreen();
        }
        else
        {
            RebuildScreens();
            RefreshFlex();
            UpdateView();
            UpdateTargets();
        }
    }

    bool SetMonitorPresence(int index,bool visible)
    {
        if ((uint)index>=(uint)_displays.Length || visible==IslandShown(index) ||
            (!visible && EnabledDisplayCount()<=1)) return false;
        LeaveAllScreens();
        MaterializeFallback();
        SetIslandPresence(_displays[index].Id,visible);
        ApplyMonitorPresence();
        return true;
    }

    void MoveIslandBetweenDisplays(string source,string target)
    {
        int a=Array.FindIndex(_displays,d=>d.Id==source),b=Array.FindIndex(_displays,d=>d.Id==target);
        if(a<0 || b<0 || a==b || !IslandShown(a)) return;
        LeaveAllScreens();
        MaterializeFallback();
        SetIslandPresence(target,true);
        SetIslandPresence(source,false);
        if(a==_primaryIndex)
        {
            _hostDisplayId=target;
            _hostForActivity=false;
            CenterOnScreen();
            CheckFullscreen();
            UpdateTargets();
        }
        else ApplyMonitorPresence();
    }

    void ChangeRole(Role role,bool enabled)
    {
        AssignRole(_displays[_layoutIndex],role,enabled);
        RebuildScreens();
        // Preserve the live glyphs and their entrance clocks during rapid toggles.
        foreach (var (key,glyph) in _mapGlyphs)
        {
            if (key.Kind!=role) continue;
            double target=(EffectiveRoles(_displays[key.Index])&role)!=0 ? 1 : .24;
            if ((double)glyph.GetAnimationBaseValue(OpacityProperty)==target) continue;
            double from=glyph.Opacity;
            glyph.Opacity=target;
            glyph.BeginAnimation(OpacityProperty,SystemParameters.ClientAreaAnimation
                ? new DoubleAnimation(from,target,Motion.Ms(250)) {
                    EasingFunction=new CubicEase { EasingMode=EasingMode.EaseOut }, FillBehavior=FillBehavior.Stop }
                : null);
        }
        UpdateView();
        UpdateTargets();
    }

    void MonitorSegments_KeyDown(object sender,KeyEventArgs e)
    {
        if (sender is not System.Windows.Controls.Primitives.UniformGrid group ||
            e.OriginalSource is not RadioButton focused || e.Key is not (Key.Left or Key.Right or Key.Home or Key.End)) return;
        var choices=group.Children.OfType<RadioButton>().Where(choice=>choice.IsEnabled).ToArray();
        int at=Array.IndexOf(choices,focused);
        if(at<0) return;
        int target=e.Key switch { Key.Home=>0, Key.End=>choices.Length-1,
            Key.Left=>(at+choices.Length-1)%choices.Length, _=>(at+1)%choices.Length };
        var chosen=choices[target];
        chosen.Focus();
        chosen.IsChecked=true;
        e.Handled=true;
    }

    FrameworkElement RoleSymbol(Role role,Glyph icon,double size,Brush fill)
    {
        return new Icon { Kind=icon,Width=size,Height=size,Fill=role==Role.Record ? Brushes.Salmon : fill };
    }

    void EditLayout(int index,bool redrawMap=true)
    {
        _layoutIndex=index;
        var d=_displays[index];
        SetMonitorScaleMode(_displayDiagramInlineOpen);
        var label = DisplayCaption(index) + "  ·  " + DisplayResolution(d);
        ScreenPickerBack.Content = ShellCase(label, ShellLanguage, upper: true);
        System.Windows.Automation.AutomationProperties.SetName(ScreenPickerBack, label);
        ScreenOptions.Children.Clear();
        var unifiedRows=(RowList)FlexView.FindName("MonitorUnifiedRows");
        if (unifiedRows.NestedRow is null)
        {
            var upperRows=new[] {"MonitorDockRow","DockRotationRow"}
                .Select(name=>(FrameworkElement)FlexView.FindName(name)).ToArray();
            unifiedRows.NestedRow=hit=>
            {
                foreach (var row in upperRows)
                {
                    if (!row.IsVisible || (hit!=row && !row.IsAncestorOf(hit))) continue;
                    // The RowList owns hover and press. The RadioButton still owns
                    // its own click and selection: there is no parent Button.
                    DependencyObject? target=hit;
                    while (target!=null && target!=row && target is not RadioButton)
                        target=VisualTreeHelper.GetParent(target);
                    if (target is RadioButton part) RowList.SetHoverButton(row,part);
                    else row.ClearValue(RowList.HoverButtonProperty);
                    return row;
                }
                return null;
            };
        }
        int content = Settings.MonitorContent(d.Id);
        ((Segments)FlexView.FindName("MonitorClosed")).Set(content & 1,false);
        ((Segments)FlexView.FindName("MonitorOpen")).Set(content >> 1,false);
        SyncDock(d);
        var enabled=EffectiveRoles(d);
        foreach (var (role,name,icon) in Roles)
        {
            if (role==Role.Main) continue;
            var localized = RoleLabel(role, name);
            var card=new MonitorActivityCard(icon,localized,role==Role.Record,
                ((SolidColorBrush)_dim).Color,((SolidColorBrush)FindResource("Green")).Color)
            {
                IsChecked=(enabled&role)!=0, Style=(Style)FindResource("MonitorActivityCard"), Margin=new Thickness(3),
            };
            System.Windows.Automation.AutomationProperties.SetName(card,localized);
            SetShellLabel(card.Label, localized, ShellLanguage);
            card.Label.TextTrimming = TextTrimming.CharacterEllipsis;
            card.ToolTip = localized;
            card.Checked+=(_,_)=>ChangeRole(role,true);
            card.Unchecked+=(_,_)=>ChangeRole(role,false);
            ScreenOptions.Children.Add(card);
        }
        if(redrawMap) DrawDisplayMap();
        else SyncDisplayDiagramOptions();
    }

    sealed record Satellite(DisplayInfo Display, Role Kind, Window Window, TextBlock Text, IntPtr Handle,int Dock,bool ClockOnly,bool Inverted)
    {
        public WinterSurface? Decor;
        public int LastY = int.MinValue;
        public int FadeGeneration;
    }
    readonly List<Satellite> _screens=[];
    readonly List<Satellite> _retiringScreens=[];
    Rect _blockedDisplay = Rect.Empty;
    long _noticeEnd;
    string _remoteNotice="";
    Action? _remoteAction;

    bool RouteNotice(View view,double seconds)
    {
        if (!_screens.Any(s=>s.Kind==Role.Notices)) return false;
        _remoteNotice=view==View.Message ? $"{MessageAuthor.Text} · {MessageText.Text}" : $"{NoticeTitle.Text} · {NoticeText.Text}";
        _remoteAction=view==View.Message ? _messageOpen : _noticeOpen;
        _noticeEnd=_clock.ElapsedMilliseconds+(long)(seconds*1000);
        RefreshScreens();
        return MovedAway(Role.Notices);
    }

    void CloseScreens()
    {
        foreach (var s in _screens.Concat(_retiringScreens)) { ++s.FadeGeneration; s.Window.Close(); }
        _screens.Clear();
        _retiringScreens.Clear();
        _away=0;
    }

    void RebuildScreens()
    {
        _layouts.Clear();
        _slots.Clear();
        if (_displays.Length==0) { CloseScreens(); return; }
        _hiddenHome=(Role)Settings.HiddenRoles(Home.Id);
        foreach (var d in _displays)
        {
            _layouts[d.Id]=(Role)Settings.Layout(d.Id);
            foreach (var (role,_,_) in Roles)
            {
                if (role==Role.Main || (LayoutOf(d)&role)==0) continue;
                int slot=Settings.Slot(d.Id,(int)role);
                if (slot>=0) _slots[(d.Id,role)]=slot;
            }
        }
        if (IsLoaded) BuildScreens();
    }

    void BuildScreens()
    {
        var old=_screens.ToList();
        _screens.Clear();
        foreach (var d in _displays)
        {
            var flags=LayoutOf(d);

            if (IslandShown(Array.IndexOf(_displays,d))) flags|=Role.Main;
            else flags&=~Role.Main;
            if (d==Home)
            {
                flags &= ~Role.Main;
                foreach (var (role,_,_) in Roles)
                    if (SlotOf(d,role)==CenterSlot && (NativeRoles&role)!=0) flags &= ~role;
                if (!DiscordActive || !Settings.DiscordVoice) flags &= ~Role.Discord;
            }
            foreach (var (kind,name,icon) in Roles)
            {
                if ((flags&kind)==0) continue;
                bool clockOnly = kind==Role.Main && (Settings.MonitorContent(d.Id)&1)!=0;
                int dock=kind==Role.Main?Settings.Dock(d.Id):0;
                bool inverted=kind==Role.Main && Settings.DockInverted(d.Id);
                var reused=old.FirstOrDefault(q=>q.Display==d && q.Kind==kind && q.Dock==dock && q.ClockOnly==clockOnly && q.Inverted==inverted);
                if(reused!=null)
                {
                    old.Remove(reused);
                    reused.LastY=int.MinValue;
                    _screens.Add(reused);
                    continue;
                }
                reused=_retiringScreens.FirstOrDefault(q=>q.Display==d && q.Kind==kind && q.Dock==dock && q.ClockOnly==clockOnly && q.Inverted==inverted);
                if(reused!=null)
                {
                    _retiringScreens.Remove(reused);
                    ++reused.FadeGeneration;
                    double current=reused.Window.Opacity;
                    reused.Window.BeginAnimation(OpacityProperty,null);
                    reused.Window.Opacity=1;
                    if(SystemParameters.ClientAreaAnimation) reused.Window.BeginAnimation(OpacityProperty,new DoubleAnimation(current,1,Motion.Ms(155)){FillBehavior=FillBehavior.Stop});
                    reused.Window.IsHitTestVisible=true;
                    Native.IgnoreFullscreenClicks(reused.Handle,false);
                    reused.LastY=int.MinValue;
                    _screens.Add(reused);
                    continue;
                }
                var text=new TextBlock { FontSize=13,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,
                    TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(26,0,0,0) };
                SetShellLabel(text, "", ShellLanguage);
                var content=new Grid();
                var badge=RoleSymbol(clockOnly ? Role.Clock : kind,clockOnly ? Glyph.Clock : icon,16,Brushes.White);
                badge.HorizontalAlignment=HorizontalAlignment.Left;
                content.Children.Add(badge);
                content.Children.Add(text);
                var body=new Border { Background=new SolidColorBrush(Color.FromArgb(245,13,13,15)),
                    BorderBrush=new SolidColorBrush(Color.FromArgb(56,255,255,255)),BorderThickness=new Thickness(1),
                    CornerRadius=new CornerRadius(17),Padding=new Thickness(13,0,13,0),Child=content,Cursor=Cursors.Hand,
                    ToolTip=ScreenMoveTip(kind, name) };
                var w=new Window { Width=kind switch { Role.Main=>clockOnly ? 118 : 210, Role.Notices=>330, Role.Discord=>185, _=>118 },
                    Height=34, WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,
                    Background=Brushes.Transparent,ShowActivated=false,ShowInTaskbar=false,Topmost=true,Content=body,
                    FontFamily=FontFamily,Title="Dynamic Island · " + RoleLabel(kind, name) };
                if(kind==Role.Main)
                {
                    int angle=DockOrientation.Angle(dock,inverted);
                    if(angle!=0) body.LayoutTransform=new RotateTransform(angle);
                    if(dock>=2) { w.Height=w.Width; w.Width=34; }
                }
                w.SetBinding(IconPackTheme.PackProperty, new System.Windows.Data.Binding
                {
                    Source = _iconPackRoot, Path = new PropertyPath(IconPackTheme.PackProperty)
                });
                var handle=new WindowInteropHelper(w).EnsureHandle();
                w.MouseLeftButtonDown+=(_,e)=>{
                    if (BeginMove(w,kind,d,e)) return;
                    if (kind==Role.Notices) { _remoteAction?.Invoke(); _noticeEnd=0; RefreshScreens(); return; }
                    OpenOnMonitor(d.Id,kind switch { Role.Timer=>Panel.Timer, Role.Record=>Panel.Record, Role.Discord=>Panel.Discord,
                        Role.Weather=>Panel.Weather, Role.Clock=>Panel.ClockSettings, _=>DisplayPanel(d.Id) });
                };
                _screens.Add(new(d,kind,w,text,handle,dock,clockOnly,inverted));
            }
        }
        foreach(var obsolete in old)
        {
            // Fade only a deliberately disabled, connected extra main. Replaced
            // geometry or host handoff must close immediately to avoid duplicate HWNDs.
            int index=Array.FindIndex(_displays,d=>d.Id==obsolete.Display.Id);
            bool hide=obsolete.Kind==Role.Main && index>=0 && !IslandShown(index);
            if(hide && obsolete.Window.IsVisible && SystemParameters.ClientAreaAnimation)
            {
                _retiringScreens.Add(obsolete);
                int revision=++obsolete.FadeGeneration;
                obsolete.Window.IsHitTestVisible=false;
                Native.IgnoreFullscreenClicks(obsolete.Handle,true);
                var fade=new DoubleAnimation(obsolete.Window.Opacity,0,Motion.Ms(150));
                fade.Completed+=(_,_)=>{
                    if(revision==obsolete.FadeGeneration && _retiringScreens.Remove(obsolete))
                        obsolete.Window.Close();
                };
                obsolete.Window.BeginAnimation(OpacityProperty,fade);
            }
            else obsolete.Window.Close();
        }
        // Unplug / host handoff cannot leave an obsolete fading topmost replica.
        foreach(var obsolete in _retiringScreens.ToArray())
            if(!_displays.Any(d=>d.Id==obsolete.Display.Id) || obsolete.Display.Id==Home.Id ||
                _screens.Any(s=>s.Display.Id==obsolete.Display.Id&&s.Kind==obsolete.Kind))
            {
                _retiringScreens.Remove(obsolete);
                ++obsolete.FadeGeneration;
                obsolete.Window.Close();
            }
        _away = _hiddenHome & ~LayoutOf(Home);
        foreach (var satellite in _screens)
            if (satellite.Display==Home) _away|=satellite.Kind;
        UpdateClock();
        RefreshScreens();
    }

    void RefreshScreens()
    {
        if (_clock.ElapsedMilliseconds>=_noticeEnd) { _remoteNotice=""; _remoteAction=null; }
        DisplayInfo? last=null;
        Span<int> offsets=stackalloc int[3];
        foreach (var s in _screens)
        {
            if (last!=s.Display)
            {
                last=s.Display;
                offsets.Clear();
                if (last==Home) offsets[CenterSlot]=(int)Math.Ceiling(_height.Value * Settings.Scale/100d)+7;
            }
            int slot=SlotOf(s.Display,s.Kind);
            int offset=offsets[slot];
            string label=s.Kind switch {
                Role.Main when (Settings.MonitorContent(s.Display.Id)&1)!=0 => MiniClockText(DateTime.Now, MiniComponent.Hours | MiniComponent.Minutes),
                Role.Main => IsMediaActive ? (PrivateMusic ? IslandLocale.T("settings.privateMusic", "Музыка") : _media.Title) : HasActivity ? (PrivateFiles ? IslandLocale.T("settings.privateOperation", "Операция") : _activities[0].Name)+"  "+_activities[0].Value : DateTime.Now.ToString("HH:mm"),
                Role.Clock => MiniClockText(DateTime.Now, MiniComponent.Hours | MiniComponent.Minutes),
                Role.Weather when MiniWeatherReport() is { } weather => DescribeDegrees(weather.Degrees),
                Role.Timer when _countdown.IsActive => TimerText.Text,
                Role.Record when _obs.Recording => BubbleRecordText.Text,
                Role.Discord when DiscordActive && Settings.DiscordVoice && _discord.InCall => IslandLocale.F("settings.discordMembers", "Discord · В звонке: {0}", _discord.Voice.Members.Count()),
                Role.Notices => _remoteNotice,
                _ => ""
            };
            var w=s.Window;
            if (string.IsNullOrEmpty(label) || _sentAway || (s.Display!=Home && _blockedDisplay.Contains(s.Display.Center)) || (s.Display==Home && (HiddenByFullscreen || _atEdge)))
            {
                if (w.IsVisible) w.Hide();
                continue;
            }
            if (s.Text.Text!=label) s.Text.Text=label;
            int y=offset+Settings.Gap;
            if (s.LastY!=y || !w.IsVisible)
            {
                double dpi=Native.ScaleAt(s.Display.Center);
                int dock=s.Kind==Role.Main ? Settings.Dock(s.Display.Id) : 0;
                var bounds=s.Display.Bounds;
                var center=s.Display.ActivitySlotCenter(slot,dpi);
                double top=dock==1 ? bounds.Bottom-(y+w.Height)*dpi : bounds.Top+y*dpi;
                if(dock>=2)
                {
                    center.X=dock==2 ? bounds.Left+(y+w.Width/2)*dpi : bounds.Right-(y+w.Width/2)*dpi;
                    top=bounds.Top+Math.Max(0,bounds.Height-w.Height*dpi)/2;
                }
                Native.PlaceAt(s.Handle,center,top,w.Width,w.Height,dpi);
                s.LastY=y;
            }
            if (!w.IsVisible)
            {
                w.Show();
                if (SystemParameters.ClientAreaAnimation) w.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,Motion.Ms(160)));
            }
            offsets[slot]+=40;
        }
        if(_screens.Count>0 && Settings.Holiday.Enabled)SyncHoliday();
    }

    void StartIslandMove(object sender,MouseButtonEventArgs e)
    {
        if (_panel!=Panel.None || _displays.Length < 2 || !Settings.MoveIslands || !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) return;
        var rail=InlineClockRail.IsMouseOver ? InlineClockRail : Bubble;
        Panel part=rail.IsMouseOver ? BubblePointerPanel(rail,e.GetPosition(rail)) : Panel.None;
        var role=part==Panel.Timer || BubbleTimer.IsMouseOver || _view==View.Timer ? Role.Timer :
            part==Panel.Weather || BubbleWeather.IsMouseOver || IdleWeather.IsMouseOver ? Role.Weather :
            DiscordDetachedVoice.IsMouseOver || _view==View.Voice ? Role.Discord :
            part==Panel.Record || BubbleRecord.IsMouseOver || _view==View.Record ? Role.Record :
            _view is View.Notice or View.Message ? Role.Notices : Role.Main;
        BeginMove(this,role,Home,e);
    }

    bool BeginMove(Window source,Role role,DisplayInfo from,MouseButtonEventArgs e)
    {
        if (role!=Role.Main || !Settings.MoveIslands || _displays.Length<2 || !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || _movingRole!=0) return false;
        e.Handled=true;
        if (!source.CaptureMouse()) return true;
        _movingRole=role;
        var hint=new ToolTip { Placement=System.Windows.Controls.Primitives.PlacementMode.Mouse,PlacementTarget=source,
            Background=Brushes.Black,Foreground=Brushes.White,Content=IslandLocale.T("settings.dragCenter", "К центру экрана · Esc для отмены"),IsOpen=true };
        var loop=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(30) };
        loop.Tick+=(_,_)=>{
            var p=Native.CursorPosition;
            var dest=_displays.FirstOrDefault(d=>d.Id!=from.Id && d.Accepts(p));
            bool cancel=!source.IsMouseCaptured || Native.Down(27) || Native.Down(2) || !source.IsVisible;
            hint.Content=dest==null ? IslandLocale.T("settings.dragCenter", "К центру экрана · Esc для отмены") : IslandLocale.F("settings.dropOnScreen", "Отпустите здесь: {0}", DisplayCaption(Array.IndexOf(_displays,dest)));
            if (!cancel && Native.Down(1)) return;
            loop.Stop();
            hint.IsOpen=false;
            if (source.IsMouseCaptured) source.ReleaseMouseCapture();
            _movingRole=0;
            if (cancel || dest==null) return;
            MoveIslandBetweenDisplays(from.Id,dest.Id);
        };
        loop.Start();
        return true;
    }
}
