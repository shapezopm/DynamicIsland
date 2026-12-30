using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Drawing=System.Drawing;
using Imaging=System.Drawing.Imaging;

namespace DynamicIsland;

internal sealed record CustomArtwork(BitmapSource[] Frames,int[] Delays)
{
    internal static CustomArtwork Decode(string path,CancellationToken cancel)
    {
        using var stream=File.OpenRead(path);
        if(stream.Length is 0 or > 25165824) throw new InvalidDataException();
        using var source=Drawing.Image.FromStream(stream,true,false);
        if((long)source.Width*source.Height>32000000) throw new InvalidDataException();
        bool gif=source.RawFormat.Guid==Imaging.ImageFormat.Gif.Guid;
        int n=gif ? source.GetFrameCount(Imaging.FrameDimension.Time) : 1;
        if(n is <1 or >600 || (long)n*source.Width*source.Height>220000000) throw new InvalidDataException();
        // Keep only one square thumbnail per frame. The total decoded frame budget is 12 MiB.
        int size=Math.Min(n==1 ? 384 : 192,(int)Math.Sqrt(12*1024*1024/(4*n)));
        int side=Math.Min(source.Width,source.Height);
        var crop=new Drawing.Rectangle((source.Width-side)/2,(source.Height-side)/2,side,side);
        byte[]? times=gif && source.PropertyIdList.Contains(0x5100) ? source.GetPropertyItem(0x5100)?.Value : null;
        var frames=new BitmapSource[n];
        var delays=new int[n];
        using var target=new Drawing.Bitmap(size,size,Imaging.PixelFormat.Format32bppPArgb);
        var rect=new Drawing.Rectangle(0,0,size,size);
        for(int i=0;i<n;i++)
        {
            cancel.ThrowIfCancellationRequested();
            if(n>1) source.SelectActiveFrame(Imaging.FrameDimension.Time,i);
            using(var g=Drawing.Graphics.FromImage(target))
            {
                g.Clear(Drawing.Color.Transparent);
                g.InterpolationMode=Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(source,rect,crop,Drawing.GraphicsUnit.Pixel);
            }
            var data=target.LockBits(rect,Imaging.ImageLockMode.ReadOnly,Imaging.PixelFormat.Format32bppPArgb);
            try
            {
                frames[i]=BitmapSource.Create(size,size,96,96,PixelFormats.Pbgra32,null,data.Scan0,size*data.Stride,data.Stride);
                frames[i].Freeze();
            }
            finally { target.UnlockBits(data); }
            int delay=times!=null && times.Length>=4*i+4 ? BitConverter.ToInt32(times,i*4) : 10;
            delays[i]=Math.Clamp(delay,3,65535)*10;
        }
        return new(frames,delays);
    }
}

public partial class MainWindow
{
    CustomArtwork? _customArt;
    CancellationTokenSource? _coverLoading;
    readonly DispatcherTimer _coverTimer=new(DispatcherPriority.Background);
    int _frameIndex;
    bool _coverInitialized, _coverFailed, _coverClosed;
    string _coverError="";

    void EnsureCustomCover()
    {
        if(_coverInitialized || _coverClosed) return;
        _coverInitialized=true;
        Art.IsVisibleChanged+=(_,_)=>RunCoverFrames();
        _coverTimer.Tick+=(_,_)=>{
            if(!CanPlayCover() || Art.Background is not ImageBrush brush || _customArt==null)
            { _coverTimer.Stop(); return; }
            _frameIndex=(_frameIndex+1)%_customArt.Frames.Length;
            brush.ImageSource=_customArt.Frames[_frameIndex];
            _coverTimer.Interval=TimeSpan.FromMilliseconds(_customArt.Delays[_frameIndex]);
        };
        if(Settings.CustomCoverPath.Length>0) _=LoadCustomCover(Settings.CustomCoverPath,false);
    }

    bool CanPlayCover()=>!_coverClosed && _customArt is { Frames.Length:>1 } &&
        ReferenceEquals(_cover,_customArt.Frames[0]) && Art.IsVisible && Art.Opacity>0 && !_atEdge && !HiddenByFullscreen &&
        !_sentAway && SystemParameters.ClientAreaAnimation && !Settings.GameMode;

    void RunCoverFrames()
    {
        if(!CanPlayCover()) { _coverTimer.Stop(); return; }
        if(_coverTimer.IsEnabled) return;
        _coverTimer.Interval=TimeSpan.FromMilliseconds(_customArt!.Delays[_frameIndex]);
        _coverTimer.Start();
    }

    void StopCustomCover()
    {
        _coverClosed=true;
        _coverLoading?.Cancel();
        _coverTimer.Stop();
        _customArt=null;
    }

    async Task LoadCustomCover(string path,bool save)
    {
        _coverLoading?.Cancel();
        using var request=new CancellationTokenSource();
        _coverLoading=request;
        _coverError="";
        SyncCoverControls();
        try
        {
            var art=await Task.Run(()=>CustomArtwork.Decode(path,request.Token),request.Token);
            if(request.IsCancellationRequested) return;
            if(save) Settings.CustomCoverPath=path;
            _coverTimer.Stop();
            _frameIndex=0;
            _customArt=art;
            _coverFailed=false;
            SyncMediaCover();
        }
        catch(OperationCanceledException) { }
        catch(Exception ex)
        {
            if(request.IsCancellationRequested) return;
            _coverFailed=true;
            _coverError=ex is InvalidDataException ? "media.fileLarge" : "media.fileUnavailable";
            App.Log("Custom cover: "+ex.GetType().Name);
        }
        finally
        {
            if(_coverLoading==request) { _coverLoading=null; SyncCoverControls(); }
        }
    }

    void SyncCoverControls()
    {
        if(!LoadedPage(View.Look) || _coverClosed) return;
        EnsureCustomCover();
        var page=LookView;
        var preview=(Border)page.FindName("CoverSample");
        var pick=(Button)page.FindName("PickCustomCover");
        bool chosen=Settings.CustomCoverPath.Length>0;
        _refreshCoverBadge?.Invoke();
        ((Grid)page.FindName("CoverPlaceholder")).SetVisible(_customArt==null);
        if(_customArt==null) preview.Background=null;
        else if((preview.Background as ImageBrush)?.ImageSource!=_customArt.Frames[0])
            preview.Background=new ImageBrush(_customArt.Frames[0]) { Stretch=Stretch.UniformToFill };
        string pickName=chosen?IslandLocale.T("media.coverReplace", "Заменить свою обложку"):IslandLocale.T("media.coverPick", "Выбрать свою обложку");
        AutomationProperties.SetName(pick,pickName);
        pick.ToolTip=_coverLoading!=null?IslandLocale.T("media.loading", "Загрузка…"):_coverFailed?IslandLocale.T(_coverError,_coverError=="media.fileLarge"?"Слишком большой файл":"Файл недоступен"):pickName+" (PNG, JPEG, BMP, GIF)";
        ((Button)page.FindName("CoverLabel")).ToolTip=pick.ToolTip;
        var segments=(Segments)page.FindName("CoverModes");
        segments.Set(Settings.ReplaceCover?1:0,page.IsVisible);
        var fallback=(Button)page.FindName("CoverFallbackButton");
        var always=(Button)page.FindName("CoverAlwaysButton");
        AutomationProperties.SetItemStatus(fallback,!Settings.ReplaceCover?IslandLocale.T("media.selected", "Выбрано"):"");
        AutomationProperties.SetItemStatus(always,Settings.ReplaceCover?IslandLocale.T("media.selected", "Выбрано"):"");
    }

    Action? _refreshCoverBadge;

    void WireLookCover(FrameworkElement page)
    {
        var cluster=(Grid)page.FindName("CoverCluster");
        var badge=(Button)page.FindName("RemoveCustomCover");
        var scale=new ScaleTransform(.8,.8);
        ((FrameworkElement)page.FindName("CoverRemoveGlyph")).RenderTransform=scale;
        bool pointerFocus=false, open=false;
        int transition=0;

        void ApplyBase(bool show)
        {
            badge.BeginAnimation(OpacityProperty,null);
            scale.AnimateScale(null);
            badge.Opacity=show ? 1 : 0;
            scale.ScaleX=scale.ScaleY=show ? 1 : .8;
            badge.Visibility=show ? Visibility.Visible : Visibility.Collapsed;
        }

        void Refresh()
        {
            if(!page.IsVisible || Settings.CustomCoverPath.Length==0)
            {
                ++transition;
                open=false;
                badge.IsHitTestVisible=badge.IsEnabled=false;
                ApplyBase(false);
                return;
            }

            // WPF focuses a Button even on a mouse click. Such focus must not keep
            // the badge visible after the pointer has physically left the thumbnail.
            bool show=(bool)cluster.GetValue(IsMouseOverProperty) || ((bool)cluster.GetValue(IsKeyboardFocusWithinProperty) && !pointerFocus);
            if(show==open) return;
            open=show;
            int id=++transition;
            double fromOpacity=badge.Opacity, fromScale=scale.ScaleX;
            if(show)
            {
                badge.Opacity=Math.Max(.12,fromOpacity);
                badge.Visibility=Visibility.Visible;
            }
            badge.IsHitTestVisible=badge.IsEnabled=show;
            if(!SystemParameters.ClientAreaAnimation || Settings.GameMode)
            {
                ApplyBase(show);
                return;
            }

            var duration=Motion.Ms(show ? 150 : 130);
            var ease=new CubicEase { EasingMode=show ? EasingMode.EaseOut : EasingMode.EaseInOut };
            var fade=new DoubleAnimation(show ? Math.Max(.12,fromOpacity) : fromOpacity,show ? 1 : 0,duration) { EasingFunction=ease };
            fade.Completed+=(_,_)=>{ if(id==transition) ApplyBase(show); };
            scale.AnimateScale(new DoubleAnimation(fromScale,show ? 1 : .8,duration) { EasingFunction=ease });
            badge.BeginAnimation(OpacityProperty,fade);
        }

        _refreshCoverBadge=Refresh;
        cluster.MouseEnter+=(_,_)=>Refresh();
        cluster.MouseLeave+=(_,_)=>Refresh();
        cluster.IsKeyboardFocusWithinChanged+=(_,_)=>Refresh();
        cluster.AddHandler(Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler((_,_)=>{pointerFocus=true;Refresh();}),true);
        page.AddHandler(Keyboard.PreviewKeyDownEvent,new KeyEventHandler((_,_)=>{pointerFocus=false;Refresh();}),true);
        cluster.GotKeyboardFocus+=(_,_)=>{
            if(InputManager.Current.MostRecentInputDevice is KeyboardDevice) {pointerFocus=false;Refresh();}
        };
        page.IsVisibleChanged+=(_,_)=>Refresh();
    }

    // The test host injects a picker instead of opening a user's desktop dialog.
    internal Func<Window,string?> ChooseCustomCoverFile { get; set; } = owner =>
    {
        var dialog=new OpenFileDialog {Title=IslandLocale.T("media.cover", "Своя обложка"),Filter=IslandLocale.T("media.images", "Изображения")+" (PNG, JPEG, BMP, GIF)|*.png;*.jpg;*.jpeg;*.bmp;*.gif",CheckFileExists=true};
        return dialog.ShowDialog(owner)==true ? dialog.FileName : null;
    };

    async void PickCustomCover_Click(object sender,RoutedEventArgs e)
    {
        if(_pickingFiles) return;
        _pickingFiles=true;
        string? path=null;
        try { path=ChooseCustomCoverFile(this); }
        catch(Exception ex) { App.Log(ex); }
        finally { _pickingFiles=false; ResyncPointer(LongCollapseDelay); }
        if(!string.IsNullOrEmpty(path)) await LoadCustomCover(path,true);
    }

    void RemoveCustomCover_Click(object sender,RoutedEventArgs e)
    {
        e.Handled=true;
        if(sender is Button { IsKeyboardFocused:true }) ((Button)LookView.FindName("PickCustomCover")).Focus();
        _coverLoading?.Cancel();
        Settings.CustomCoverPath="";
        _customArt=null;
        _coverFailed=false;
        SyncMediaCover();
        SyncCoverControls();
    }

    void CoverMode_Click(object sender,RoutedEventArgs e)
    {
        if(sender is not Button { Tag:string mode } || mode is not ("0" or "1")) return;
        // The policy is useful before a picture has been chosen; only the image and label open the picker.
        Settings.ReplaceCover=mode=="1";
        SyncMediaCover();
        SyncCoverControls();
    }
}
