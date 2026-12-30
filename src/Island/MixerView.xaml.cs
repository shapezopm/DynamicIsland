using System.Windows;
using System.Windows.Controls;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows.Media;

namespace DynamicIsland;

public partial class MixerView : UserControl
{
    sealed class Row(AudioService.Channel channel) : INotifyPropertyChanged
    {
        public AudioService.Channel Channel { get; private set; } = channel;
        ImageSource? _picture;
        public event PropertyChangedEventHandler? PropertyChanged;
        public void Update(AudioService.Channel channel)
        {
            if (Channel == channel) return;
            Channel = channel;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        }

        public void SetPicture(ImageSource picture)
        {
            _picture = picture;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Badge)));
        }

        public string Name => Channel.Name;
        public string Label => Channel.Percent + "%";
        public object Badge => Channel.ProcessId switch
        {
            null => Channel.Muted || Channel.Percent == 0 ? Glyph.Mute : Channel.Percent < 50 ? Glyph.Quiet : Glyph.Loud,
            0 => Glyph.Windows,
            _ when Channel.ProcessId == Environment.ProcessId => Glyph.Rim,
            _ => (object?)_picture ?? StringInfo.GetNextTextElement(Name).ToUpperInvariant(),
        };
        public Brush Tint => Channel.Muted ? Brushes.Salmon : Brushes.White;
    }

    readonly HashSet<string> _hidden = new(Settings.HiddenChannels,StringComparer.OrdinalIgnoreCase);
    readonly FrameLoop _wheelLoop;
    double _targetOffset;
    bool Managing;
    double _channelHeight;
    ScrollViewer CurrentScroll => Managing ? ManageScroll : Scroll;

    Row? _wheelRow;
    int _remainder;
    internal static int WheelLevel(int level, int steps) => Math.Clamp(level + 2 * steps,0,100);

    internal Scrubber? WheelTarget(Point pointer)
    {
        if (Managing || IsMouseCaptureWithin) return null;
        var hit = VisualTreeHelper.HitTest(this,pointer)?.VisualHit;
        for (; hit != null && hit != this; hit = VisualTreeHelper.GetParent(hit))
        {
            if (hit is not Button { Content: Scrubber slider }) continue;
            return new Rect(slider.RenderSize).Contains(TranslatePoint(pointer,slider)) ? slider : null;
        }
        return null;
    }

    void SmoothWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (WheelTarget(e.GetPosition(this)) is { DataContext: Row row } slider)
        {
            _wheelLoop.Stop();
            if (_wheelRow != row) { _wheelRow = row; _remainder = 0; }
            _remainder += e.Delta;
            int steps = _remainder / 120;
            _remainder %= 120;
            if (steps == 0) return;
            int level = WheelLevel(row.Channel.Percent,steps);
            _readVersion++;
            _audio?.SetChannel(row.Channel.ProcessId,level,false);
            row.Update(row.Channel with { Percent=level, Muted=false });
            slider.Set(level,true);
            return;
        }
        var scroll = CurrentScroll;
        if (!_wheelLoop.Running) _targetOffset = scroll.VerticalOffset;
        _targetOffset = Math.Clamp(_targetOffset - e.Delta * .55,0,scroll.ScrollableHeight);
        if (SystemParameters.ClientAreaAnimation) _wheelLoop.Start();
        else scroll.ScrollToVerticalOffset(_targetOffset);
    }

    bool Step(double dt)
    {
        var scroll = CurrentScroll;
        _targetOffset = Math.Min(_targetOffset,scroll.ScrollableHeight);
        double delta = _targetOffset - scroll.VerticalOffset;
        double step = delta * (1 - Math.Exp(-22 * dt));
        scroll.ScrollToVerticalOffset(Math.Abs(delta) < 1 ? _targetOffset :
            scroll.VerticalOffset + Math.CopySign(Math.Min(Math.Abs(delta), Math.Max(1,Math.Abs(step))),delta));
        return Math.Abs(delta) >= 1;
    }

    internal void CloseSources()
    {
        _wheelLoop.Stop();
        if (Management.Visibility == Visibility.Visible) Height = _channelHeight;
        Managing = false;
        MainWindow.SwitchSubpage(ChannelPage, Management, false, Sources.Children.Clear, false);
    }

    internal void ReleaseRows()
    {
        _wheelLoop.Stop();
        _wheelRow = null;
        _remainder = 0;
        _targetOffset = 0;
        _rows = null;
        _audio = null;
        _readVersion++;
        _channels = [];
        Master.Content = null;
        Apps.ItemsSource = null;
    }

    internal bool BackFromSources()
    {
        if (!Managing) return false;
        _wheelLoop.Stop();
        Managing = false;
        MainWindow.SwitchSubpage(ChannelPage, Management, false, () =>
        {
            Sources.Children.Clear();
            Height = _channelHeight;
            if (_audio != null) Refresh(_audio);
        });
        return true;
    }

    void Manage_Click(object sender, RoutedEventArgs e)
    {
        if (BackFromSources() || _audio == null) return;
        _wheelLoop.Stop();
        var names = _channels.Where(c=>c.ProcessId.HasValue).Select(c=>c.Name)
            .Union(_hidden,StringComparer.OrdinalIgnoreCase).OrderBy(n=>n).ToArray();
        if (Management.Visibility != Visibility.Visible) _channelHeight = Height;
        Managing = true;
        Sources.Children.Clear();
        Height = 60 + 40 * Math.Clamp(names.Length, 2, 7);
        MainWindow.SwitchSubpage(Management, ChannelPage, true, () => { });
        ManageScroll.ScrollToHome();
        foreach (var name in names)
        {
            var toggle = new Toggle { Style=(Style)FindResource("RowSwitch") };
            toggle.Set(!_hidden.Contains(name),false);
            var grid = new Grid();
            grid.Children.Add(new TextBlock { Text=name, Margin=new Thickness(0,0,58,0), TextTrimming=TextTrimming.CharacterEllipsis, VerticalAlignment=VerticalAlignment.Center });
            grid.Children.Add(toggle);
            var button = new Button { Height=40, Style=(Style)FindResource("RowButton"), Content=grid, ToolTip=IslandLocale.T("system.inMixer","Показывать в микшере") };
            button.Click += (_,_) =>
            {
                if (!_hidden.Add(name)) _hidden.Remove(name);
                Settings.HiddenChannels = _hidden.ToArray();
                toggle.Set(!_hidden.Contains(name),true);
            };
            Sources.Children.Add(button);
        }
        if (names.Length == 0) Sources.Children.Add(new TextBlock { Text=IslandLocale.T("system.noSource","Нет источников"),HorizontalAlignment=HorizontalAlignment.Center });
    }

    Row[]? _rows;
    readonly ImageCache<(uint Id, string Name), ImageSource> _icons = new(24);
    readonly HashSet<(uint Id, string Name)> _loading = [];
    AudioService? _audio;
    public event Action? Back;
    public MixerView()
    {
        InitializeComponent();
        _wheelLoop = new FrameLoop(Step);
        IsVisibleChanged += (_,_) => { if (!IsVisible) CloseSources(); };
        Rows.NestedRow = hit => Master.IsAncestorOf(hit) ? Master : Apps.ContainerFromElement(hit) as FrameworkElement;
    }

    void Scroll_Changed(object sender, ScrollChangedEventArgs e)
    {
        if (Rows.IsMouseOver) Rows.FollowPointer();
    }

    List<AudioService.Channel> _channels = [];
    int _readVersion;
    bool _reading;
    internal void Refresh(AudioService audio)
    {
        if (Management.IsVisible || IsMouseCaptureWithin) return;
        _audio = audio;
        if (_reading) return;
        _reading = true;
        int version = _readVersion;
        if (_rows == null) EditSources.IsEnabled = false;
        // Dispatcher entry also covers callers without a SynchronizationContext.
        Dispatcher.InvokeAsync(() =>
        {
            if (_audio == audio) _ = ReadChannelsAsync(audio, version);
            else _reading = false;
        });
    }

    async Task ReadChannelsAsync(AudioService audio, int version)
    {
        try
        {
            var list = await Task.Run(AudioService.ApplicationChannels);
            if (version != _readVersion || _audio != audio || Managing || IsMouseCaptureWithin) return;
            if (audio.TryGetVolume(out float level, out bool muted))
                list.Insert(0, new(null, IslandLocale.T("system.master","Общая громкость"), (int)Math.Round(level * 100), muted));
            _channels = list;
            ShowChannels(list);
        }
        catch (Exception ex) { App.Log(ex); }
        finally
        {
            _reading = false;
            EditSources.IsEnabled = true;
            if (version != _readVersion && _audio != null && IsVisible) Refresh(_audio);
        }
    }

    bool SameChannels(List<AudioService.Channel> channels)
    {
        if (_rows == null || channels.Count != _rows.Length) return false;
        for (int i = 0; i < _rows.Length; i++)
            if (_rows[i].Channel.ProcessId != channels[i].ProcessId || _rows[i].Name != channels[i].Name)
                return false;
        return true;
    }

    void CompleteIcon(AudioService.Channel channel, ImageSource? icon)
    {
        var key = (channel.ProcessId!.Value, channel.Name);
        _loading.Remove(key);
        if (icon == null) return;
        _icons.Remember(key, icon);
        if (_rows == null) return;
        foreach (var row in _rows)
            if (row.Channel.ProcessId == channel.ProcessId && row.Name == channel.Name)
                row.SetPicture(icon);
    }

    internal void RefreshLocale()
    {
        // Refresh already materialized rows only; do not enumerate devices or start a service.
        if (_rows is not null)
        {
            foreach (var row in _rows) if (!row.Channel.ProcessId.HasValue) row.Update(row.Channel with {Name=IslandLocale.T("system.master","Общая громкость")});
            Hint.Text = Master.Content == null ? IslandLocale.T("system.noOutput","Нет устройства вывода") : _hidden.Count > 0 ? IslandLocale.T("system.checkSources","Проверьте список источников") : IslandLocale.T("system.playApp","Запустите звук в приложении");
        }
        foreach (var child in Sources.Children)
        {
            if (child is Button button) button.ToolTip = IslandLocale.T("system.inMixer","Показывать в микшере");
            else if (child is TextBlock empty) empty.Text = IslandLocale.T("system.noSource","Нет источников");
        }
    }

    internal void ShowChannels(List<AudioService.Channel> channels)
    {
        if (_hidden.Count != 0)
            channels = channels.Where(c => c.ProcessId == null || !_hidden.Contains(c.Name)).ToList();
        if (SameChannels(channels))
        {
            for (int i = 0; i < channels.Count; i++) _rows![i].Update(channels[i]);
            return;
        }
        var existing = (_rows ?? []).ToDictionary(r => (r.Channel.ProcessId, r.Name));
        var pending = new List<AudioService.Channel>();
        var rows = channels.Select(channel =>
        {
            if (existing.TryGetValue((channel.ProcessId, channel.Name), out var row))
                row.Update(channel);
            else
            {
                row = new Row(channel);
                if (channel.ProcessId is uint id && id > 0 && id != Environment.ProcessId)
                {
                    var key = (id, channel.Name);
                    if (_icons.Get(key) is { } icon) row.SetPicture(icon);
                    else if (_loading.Add(key)) pending.Add(channel);
                }
            }
            return row;
        }).ToArray();
        _rows = rows;
        if (pending.Count > 0)
            ShellImages.RunInBackground(() =>
            {
                foreach (var channel in pending)
                {
                    var icon = LoadIcon(channel);
                    Dispatcher.InvokeAsync(() => CompleteIcon(channel, icon));
                }
            });
        Master.Content = rows.FirstOrDefault(r => r.Channel.ProcessId == null);
        Master.SetVisible(Master.Content != null);
        var apps = rows.Where(r => r.Channel.ProcessId.HasValue).ToArray();
        Apps.ItemsSource = apps;
        Hint.Text = Master.Content == null ? IslandLocale.T("system.noOutput","Нет устройства вывода") : _hidden.Count > 0 ? IslandLocale.T("system.checkSources","Проверьте список источников") : IslandLocale.T("system.playApp","Запустите звук в приложении");
        Hint.SetVisible(apps.Length == 0);
        Height = 98 + 42 * Math.Clamp(apps.Length, 1, 6);
    }

    internal static ImageSource? LoadIcon(AudioService.Channel channel)
    {
        if (channel.ProcessId is not uint id) return null;
        try
        {
            using var process = Process.GetProcessById((int)id);
            if (process.ProcessName != channel.Name) return null;
            return process.MainModule?.FileName is { } path ? ShellImages.Icon(path, 40) : null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or ArgumentException or UnauthorizedAccessException)
        {
            // Protected apps and sessions that ended during lookup keep their initial.
            return null;
        }
    }

    void Back_Click(object sender, RoutedEventArgs e) => Back?.Invoke();

    void Slider_Changed(object? sender, EventArgs e)
    {
        if (sender is not Scrubber { DataContext: Row row } slider) return;
        _readVersion++;
        _audio?.SetChannel(row.Channel.ProcessId, (int)slider.Value, false);
        row.Update(row.Channel with { Percent = (int)slider.Value, Muted = false });
    }

    void Mute_Click(object sender, RoutedEventArgs e)
    {
        if (_audio == null || sender is not Button { DataContext: Row row }) return;
        _readVersion++;
        _audio.SetChannel(row.Channel.ProcessId, null, !row.Channel.Muted);
        Refresh(_audio);
    }
}
