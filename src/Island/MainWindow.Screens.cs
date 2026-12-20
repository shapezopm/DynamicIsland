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
    internal static int Anchor(string id) => Math.Clamp(Read("Anchor."+id,1),0,2);
    internal static void Anchor(string id,int value) => Write("Anchor."+id,value);
    static bool _everywhere = ReadSwitch(nameof(Everywhere),false);
    static bool _move = ReadSwitch(nameof(MoveIslands),true);
    internal static bool Everywhere { get => _everywhere; set => Write(nameof(Everywhere),_everywhere=value); }
    internal static bool MoveIslands { get => _move; set => Write(nameof(MoveIslands),_move=value); }
    internal static int HiddenRoles(string id) => Read("HiddenRoles."+id,0);
    internal static void HiddenRoles(string id,int value) => Write("HiddenRoles."+id,value);
    internal static int Slot(string id,int role) => Math.Clamp(Read($"IslandSlot.{id}.{role}",-1),-1,2);
    internal static void Slot(string id,int role,int value) => Write($"IslandSlot.{id}.{role}",value);
    internal static int Layout(string id) => Read("Layout."+id,0);
    internal static void Layout(string id,int value) => Write("Layout."+id,value);
}

public partial class MainWindow
{
    [Flags] enum Role { Main=1, Weather=2, Discord=4, Notices=8, Clock=16, Timer=32, Record=64 }
    static readonly (Role Kind,string Name,Glyph Icon)[] Roles = [
        (Role.Main,"Остров",Glyph.Rim), (Role.Weather,"Погода",Glyph.Cloud),
        (Role.Discord,"Discord",Glyph.Headphones), (Role.Notices,"Уведомления",Glyph.Bell),
        (Role.Clock,"Часы",Glyph.Clock), (Role.Timer,"Таймер",Glyph.Timer), (Role.Record,"Запись OBS",Glyph.Record)];
    int _layoutIndex = -1;
    readonly Dictionary<string,Role> _layouts = new();
    readonly Dictionary<(string,Role),int> _slots = new();
    Role _away, _movingRole, _hiddenHome;
    int SlotOf(DisplayInfo d,Role role) => role==Role.Main ? d.Anchor : _slots.GetValueOrDefault((d.Id,role),d.Anchor);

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
        if (d==Home) roles|=Role.Main | (NativeRoles & ~_away);
        if (Settings.Everywhere) roles|=Role.Main;
        return roles;
    }

    void AssignRole(DisplayInfo d,Role role,bool enabled,bool transfer=false)
    {
        var flags=LayoutOf(d);
        Settings.Layout(d.Id,(int)(enabled ? flags|role : flags&~role));
        if (d==Home)
            Settings.HiddenRoles(d.Id,(int)(enabled || transfer ? _hiddenHome&~role : _hiddenHome|role));
        if (!enabled) Settings.Slot(d.Id,(int)role,-1);
    }

    bool MovedAway(Role role) => (_away & role) != 0;
    Role LayoutOf(DisplayInfo display) => _layouts.GetValueOrDefault(display.Id);

    void AllScreens_Click(object sender,RoutedEventArgs e)
    {
        Settings.Everywhere = !Settings.Everywhere;
        RefreshFlex();
        RebuildScreens();
    }

    void DragScreens_Click(object sender,RoutedEventArgs e)
    {
        Settings.MoveIslands = !Settings.MoveIslands;
        RefreshFlex();
    }

    void MainCard_Click(object sender,RoutedEventArgs e)
    {
        if (_layoutIndex >= 0) ChangeRole(Role.Main,MainCard.IsChecked==true);
    }

    void ChangeRole(Role role,bool enabled)
    {
        AssignRole(_displays[_layoutIndex],role,enabled);
        RebuildScreens();
        DrawDisplayMap();
        UpdateView();
        UpdateTargets();
    }

    void Position_Click(object sender,RoutedEventArgs e)
    {
        if (_layoutIndex<0) return;
        var d=_displays[_layoutIndex];
        int anchor=LayoutPosition.PickUnderPointer();
        Settings.Anchor(d.Id,anchor);
        d=_displays[_layoutIndex]=d with { Anchor=anchor };
        LayoutPosition.Set(anchor,true);
        if (_layoutIndex==_primaryIndex)
        {
            double dpi=Native.ScaleAt(d.Center);
            Native.PlaceAt(_hwnd,d.IslandCenter(dpi),d.Bounds.Top,Width,Height,dpi);
            _glass.Place();
        }
        RebuildScreens();
        DrawDisplayMap();
    }

    FrameworkElement RoleSymbol(Role role,Glyph icon,double size,Brush fill)
    {
        if(role==Role.Discord)
            return new System.Windows.Shapes.Path { Style=(Style)FindResource("DiscordLogo"),
                Width=size,Height=size,Fill=fill,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0) };
        return new Icon { Kind=icon,Width=size,Height=size,Fill=role==Role.Record ? Brushes.Salmon : fill };
    }

    void EditLayout(int index)
    {
        _layoutIndex=index;
        var d=_displays[index];
        ScreenPickerBack.Content=$"ЭКРАН {DisplayNumber(index)}  ·  {d.Bounds.Width} × {d.Bounds.Height}";
        ScreenOptions.Children.Clear();
        PinMonitor.Content=$"На экран {DisplayNumber(index)}";
        Highlight(SystemMonitor,Settings.Display=="");
        Highlight(FollowMonitor,Settings.Display==Follow);
        Highlight(PinMonitor,Settings.Display==d.Id);
        static void Highlight(Button button,bool active)
        {
            if (active) button.Background=new SolidColorBrush(Color.FromArgb(78,255,255,255));
            else button.ClearValue(Control.BackgroundProperty);
            button.Foreground=active ? Brushes.White : Brushes.LightGray;
        }
        LayoutPosition.Set(d.Anchor,false);
        var enabled=EffectiveRoles(d);
        MainCard.IsChecked=(enabled&Role.Main)!=0;
        MainCard.IsEnabled=index!=_primaryIndex && !Settings.Everywhere;
        foreach (var (role,name,icon) in Roles)
        {
            if (role==Role.Main) continue;
            var grid=new Grid();
            var card=new System.Windows.Controls.Primitives.ToggleButton {
                IsChecked=(enabled&role)!=0, Style=(Style)FindResource("IslandCard"), Margin=new Thickness(3),Content=grid };
            var symbol=RoleSymbol(role,icon,16,_dim);
            symbol.HorizontalAlignment=HorizontalAlignment.Left;
            symbol.VerticalAlignment=VerticalAlignment.Top;
            symbol.Margin=new Thickness(10,9,0,0);
            grid.Children.Add(symbol);
            grid.Children.Add(new TextBlock { Text=name,Margin=new Thickness(9,0,2,8),VerticalAlignment=VerticalAlignment.Bottom });
            System.Windows.Automation.AutomationProperties.SetName(card,name);
            card.Click+=(_,_)=>ChangeRole(role,card.IsChecked==true);
            ScreenOptions.Children.Add(card);
        }
        DrawDisplayMap();
    }

    sealed record Satellite(DisplayInfo Display, Role Kind, Window Window, TextBlock Text, IntPtr Handle)
    {
        public int LastY = int.MinValue;
    }
    readonly List<Satellite> _screens=[];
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
        foreach (var s in _screens) s.Window.Close();
        _screens.Clear();
        _away=0;
    }

    void RebuildScreens()
    {
        CloseScreens();
        _layouts.Clear();
        _slots.Clear();
        if (_displays.Length==0 || !IsLoaded) return;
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
        BuildScreens(Settings.Everywhere);
    }

    void BuildScreens(bool everywhere)
    {
        foreach (var d in _displays)
        {
            var flags=LayoutOf(d);
            if (d!=Home) _away|=flags;
            if (everywhere) flags|=Role.Main;
            if (d==Home)
            {
                flags &= ~Role.Main;
                foreach (var (role,_,_) in Roles)
                    if (SlotOf(d,role)==d.Anchor && (NativeRoles&role)!=0) flags &= ~role;
                if (!DiscordActive || !Settings.DiscordVoice) flags &= ~Role.Discord;
            }
            foreach (var (kind,name,icon) in Roles)
            {
                if ((flags&kind)==0) continue;
                var text=new TextBlock { FontSize=13,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,
                    TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(26,0,0,0) };
                var content=new Grid();
                var badge=RoleSymbol(kind,icon,16,Brushes.White);
                badge.HorizontalAlignment=HorizontalAlignment.Left;
                content.Children.Add(badge);
                content.Children.Add(text);
                var body=new Border { Background=new SolidColorBrush(Color.FromArgb(245,13,13,15)),
                    BorderBrush=new SolidColorBrush(Color.FromArgb(56,255,255,255)),BorderThickness=new Thickness(1),
                    CornerRadius=new CornerRadius(17),Padding=new Thickness(13,0,13,0),Child=content,Cursor=Cursors.Hand,
                    ToolTip=name+" · Shift + ЛКМ для переноса" };
                var w=new Window { Width=kind switch { Role.Main=>210, Role.Notices=>330, Role.Discord=>185, _=>118 },
                    Height=34, WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,
                    Background=Brushes.Transparent,ShowActivated=false,ShowInTaskbar=false,Topmost=true,Content=body,
                    FontFamily=FontFamily,Title="Dynamic Island · "+name };
                var handle=new WindowInteropHelper(w).EnsureHandle();
                w.MouseLeftButtonDown+=(_,e)=>{
                    if (BeginMove(w,kind,d,e)) return;
                    if (kind==Role.Notices) { _remoteAction?.Invoke(); _noticeEnd=0; RefreshScreens(); return; }
                    if (d!=Home) { Settings.Display=d.Id; Settings.SaveDisplay(); CenterOnScreen(); CheckFullscreen(); }
                    ShowPanel(kind switch { Role.Timer=>Panel.Timer, Role.Record=>Panel.Record, Role.Discord=>Panel.Discord,
                        Role.Weather=>Panel.Weather, Role.Clock=>Panel.ClockSettings, _=>Panel.Player });
                };
                _screens.Add(new(d,kind,w,text,handle));
            }
        }
        _away = (_away | _hiddenHome) & ~LayoutOf(Home);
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
                if (last==Home) offsets[Home.Anchor]=(int)Math.Ceiling(_height.Value * Settings.Scale/100d)+7;
            }
            int slot=SlotOf(s.Display,s.Kind);
            int offset=offsets[slot];
            string label=s.Kind switch {
                Role.Main => IsMediaActive ? _media.Title : HasActivity ? _activities[0].Name+"  "+_activities[0].Value : DateTime.Now.ToString("HH:mm"),
                Role.Clock => DateTime.Now.ToString(Settings.Clock24Hour?"HH:mm":"h:mm tt"),
                Role.Weather when MiniWeatherReport() is { } weather => DescribeDegrees(weather.Degrees),
                Role.Timer when _countdown.IsActive => TimerText.Text,
                Role.Record when _obs.Recording => BubbleRecordText.Text,
                Role.Discord when DiscordActive && Settings.DiscordVoice && _discord.InCall => "Discord · "+_discord.Voice.Members.Count()+" в звонке",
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
                Native.PlaceAt(s.Handle,(s.Display with {Anchor=slot}).IslandCenter(dpi),s.Display.Bounds.Top+y*dpi,w.Width,w.Height,dpi);
                s.LastY=y;
            }
            if (!w.IsVisible)
            {
                w.Show();
                if (SystemParameters.ClientAreaAnimation) w.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,Motion.Ms(160)));
            }
            offsets[slot]+=40;
        }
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
        if (!Settings.MoveIslands || _displays.Length<2 || !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || _movingRole!=0) return false;
        e.Handled=true;
        if (!source.CaptureMouse()) return true;
        _movingRole=role;
        var hint=new ToolTip { Placement=System.Windows.Controls.Primitives.PlacementMode.Mouse,PlacementTarget=source,
            Background=Brushes.Black,Foreground=Brushes.White,Content="К центру экрана · Esc для отмены",IsOpen=true };
        var loop=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(30) };
        loop.Tick+=(_,_)=>{
            var p=Native.CursorPosition;
            var dest=_displays.FirstOrDefault(d=>d.Id!=from.Id && d.Accepts(p));
            bool cancel=!source.IsMouseCaptured || Native.Down(27) || Native.Down(2) || !source.IsVisible;
            hint.Content=dest==null ? "К центру экрана · Esc для отмены" : $"Отпустите на экране {DisplayNumber(Array.IndexOf(_displays,dest))}";
            if (!cancel && Native.Down(1)) return;
            loop.Stop();
            hint.IsOpen=false;
            if (source.IsMouseCaptured) source.ReleaseMouseCapture();
            _movingRole=0;
            if (cancel || dest==null) return;
            if (role==Role.Main)
            {
                Settings.Display=dest.Id;
                Settings.SaveDisplay();
            }
            else
            {
                AssignRole(from,role,false,true);
                AssignRole(dest,role,true);
            }
            CenterOnScreen();
            CheckFullscreen();
            UpdateView();
            UpdateTargets();
        };
        loop.Start();
        return true;
    }
}
