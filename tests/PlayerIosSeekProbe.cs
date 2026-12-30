using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland;

sealed partial class WindowProbe
{
    // --icon-packs-probe --player-ios-seek-probe [--max-scale]
    int PlayerIosSeek()
    {
        Settings.Glass=false;
        Settings.Lyrics=false;
        Settings.Mode=IslandMode.Normal;
        Settings.SeekIos=true;
        var media=(MediaService)Field("_media").GetValue(window)!;
        var clock=(PlaybackClock)typeof(MediaService).GetField("_clock",Flags)!.GetValue(media)!;
        var scrub=Field("_scrubbing");
        var fraction=Field("_scrubFraction");
        void Set(string name,object value)=>typeof(MediaService).GetField(name,Flags)!.SetValue(media,value);
        var duration=TimeSpan.FromSeconds(182);
        Set("_duration",duration);
        Set("_sourceDuration",new TrackDuration(duration,DurationOrigin.MediaSession));
        Set("_positionQuality",PositionQuality.MediaSession);
        clock.AnchorPosition(duration*.58);
        var player=window.MediaBigView;
        if(player.Parent is Panel panel)panel.Children.Remove(player);
        else if(player.Parent is ContentControl content)content.Content=null;
        else if(player.Parent is Decorator decorator)decorator.Child=null;
        double scale=Environment.GetCommandLineArgs().Contains("--max-scale")?1.30:1;
        double width=player.Width,height=294;
        player.Height=height;player.Visibility=Visibility.Visible;player.Opacity=1;player.RenderTransform=Transform.Identity;
        var board=new Border{Child=player,Width=width,Height=height,Background=new SolidColorBrush(Color.FromRgb(25,25,29)),
            CornerRadius=new CornerRadius(32),LayoutTransform=new ScaleTransform(scale,scale),ClipToBounds=true};
        var host=new Window{Resources=window.Resources,Content=board,Width=width*scale,Height=height*scale,
            Left=SystemParameters.VirtualScreenLeft-5000,Top=SystemParameters.VirtualScreenTop-5000,
            WindowStyle=WindowStyle.None,ShowActivated=false,ShowInTaskbar=false,AllowsTransparency=true,
            Background=Brushes.Transparent,ResizeMode=ResizeMode.NoResize,FontFamily=window.FontFamily,Foreground=Brushes.White};
        int checks=0, commits=0;
        Field("_view").SetValue(window,Enum.Parse(Field("_view").FieldType,"MediaBig"));
        var sync=Method("SyncSeekStyle").CreateDelegate<Action<bool>>(window);
        var advance=Method("AdvanceSeek").CreateDelegate<Func<double,bool>>(window);
        var bar=window.SeekIosBar;
        void Require(bool good,string detail)
        {
            if(!good)throw new Exception("Player iOS seek: "+detail);
            checks++;
        }
        void Button(RoutedEvent name) => window.SeekArea.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=name});
        RenderTargetBitmap Shot(string name)
        {
            var full=new RenderTargetBitmap((int)Math.Ceiling(width*scale),(int)Math.Ceiling(height*scale),96,96,PixelFormats.Pbgra32);
            var art=new DrawingVisual();
            using(var dc=art.RenderOpen())
            {
                var bounds=new Rect(0,0,width*scale,height*scale);
                dc.DrawRectangle(new VisualBrush(board){Stretch=Stretch.Fill,ViewboxUnits=BrushMappingMode.Absolute,Viewbox=bounds},null,bounds);
            }
            full.Render(art);
            var timeline=window.PlayerSeekTimeline;
            var at=timeline.TranslatePoint(new Point(),player);
            var rect=new Int32Rect((int)Math.Floor(at.X*scale),(int)Math.Floor(at.Y*scale),
                  (int)Math.Ceiling(timeline.ActualWidth*scale),(int)Math.Ceiling(timeline.ActualHeight*scale));
            string? shots=Environment.GetEnvironmentVariable("DYNAMICISLAND_PLAYER_IOS_QA");
            if(!string.IsNullOrEmpty(shots))
            {
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(new CroppedBitmap(full,rect)));
                Directory.CreateDirectory(shots);
                using var output=File.Create(Path.Combine(shots,$"player-ios-{scale*100:0}-{name}.png"));
                png.Save(output);
            }
            return full;
        }

        host.Show();
        try
        {
            RenderFor(135);sync(false);
            for (int i=0;i<75;i++)advance(1.0/60);
            RenderFor(70);
            Require(bar.Opacity>.99 && window.SeekWave.Opacity<.01&&window.SeekTrackShape.Opacity<.01&&window.SeekPlain.Opacity<.01,
                "iOS owns the actual player rail");
            Require(bar.ActualWidth>=120 && bar.Lift==0 && bar.ThumbCenter>bar.ActualWidth*.5,"idle thumb at playback position");
            var idle=Shot("idle");
            Settings.SeekAccent=Colors.LightSkyBlue;
            Method("SyncSeekAccent").Invoke(window,null);
            Require(bar.Accent==Colors.LightSkyBlue,"shares the main track rail accent");
            Settings.SeekAccent=Colors.White;
            Method("SyncSeekAccent").Invoke(window,null);
            Settings.SeekIosMagnifier=true;
            var centerBeforeHover=bar.ThumbCenter;
            var pointer=bar.ActualWidth*.25;
            for(int i=0;i<60;i++)bar.AdvanceMagnifier(1.0/60,pointer,animate:true);
            RenderFor(60);
            Require(bar.MagnifierLevel>.99 && bar.Lift==0 && bar.ThumbCenter==centerBeforeHover,"hover magnifies the rail without raising the pill or seeking");
            var zoom=Shot("magnifier");
            var target=bar.TranslatePoint(new(pointer,bar.ActualHeight*.5),player);
            byte Red(RenderTargetBitmap bmp, Point point)
            {
                var data=new byte[4];
                bmp.CopyPixels(new Int32Rect((int)Math.Floor(point.X*scale),(int)Math.Floor(point.Y*scale),1,1),data,4,0);
                return data[2];
            }
            Require(Red(zoom,target-new Vector(0,4))>Red(idle,target-new Vector(0,4))+100,
                "same localized curved enlargement shows in actual rendered pixels");
            Require(Red(zoom,target+new Vector(bar.ActualWidth*.42,-4))==Red(idle,target+new Vector(bar.ActualWidth*.42,-4)),
                "magnification is local and leaves the distant rail alone");
            for(int i=0;i<65;i++)bar.AdvanceMagnifier(1.0/60,null,animate:true);
            Require(bar.MagnifierLevel==0 && !bar.AdvanceMagnifier(1.0/60,null,animate:true),"pointer exit settles and no hover work remains");
            bar.AdvanceMagnifier(0,pointer,animate:false);
            Require(bar.MagnifierLevel==1,"reduced animation uses a static hover response");
            Button(UIElement.MouseLeftButtonDownEvent);RenderFor(375);
            Require(window.SeekArea.IsMouseCaptured&&(bool)scrub.GetValue(window)!&&bar.Lift>.99&&bar.MagnifierLevel==0,
                "native capture raises glass and suppresses magnification");
            // Do not move the physical cursor; feed a known sample through the real scrub model.
            fraction.SetValue(window,.58);RenderFor(650);
            for (int i=0;i<70;i++)advance(1.0/60);
            var glass=Shot("glass");
            var pos=bar.TranslatePoint(new(bar.ThumbCenter,bar.ActualHeight*.5),player);
            byte X(RenderTargetBitmap bmp,double x,double y)
            {
                var data=new byte[4];
                bmp.CopyPixels(new Int32Rect((int)Math.Floor((pos.X+x)*scale),(int)Math.Floor((pos.Y+y)*scale),1,1),data,4,0);
                return data[2];
            }
            Require(X(idle,-4,0)>215&&X(idle,4,0)>215,"idle pill is opaque across the rail center");
            Require(X(glass,-4,0)>X(glass,4,0)+65,"raised glass shows the boundary below it");
            Require(X(idle,0,-3)>X(glass,0,-3)+100,"captured material really changes in pixels");
            window.SeekArea.ReleaseMouseCapture();RenderFor(245);
            window.CompleteScrub(_=>commits++);
            Require(!window.SeekArea.IsMouseCaptured&&!(bool)scrub.GetValue(window)!&&bar.Lift<.01&&commits==0,"capture loss never commits");
            Button(UIElement.MouseLeftButtonDownEvent);RenderFor(40);fraction.SetValue(window,.46);
            window.CompleteScrub(f=>{ Require(Math.Abs(f-.46)<.01,"release commits current fraction");commits++;});
            window.CompleteScrub(_=>commits++);
            RenderFor(230);
            Require(!window.SeekArea.IsMouseCaptured&&bar.Lift<.01&&commits==1,"one release produces exactly one seek request");
            Button(UIElement.MouseLeftButtonDownEvent); player.Visibility=Visibility.Hidden; RenderFor(70);
            Require(!window.SeekArea.IsMouseCaptured&&!(bool)scrub.GetValue(window)!&&bar.Lift==0,"hide cancels capture / material");
            window.CompleteScrub(_=>commits++);
            Require(commits==1 && !advance(.016),"hidden page has no pending commits or seek frame work");
            player.Visibility=Visibility.Visible; RenderFor(60);
            Set("_sourceDuration",new TrackDuration(duration,DurationOrigin.Unknown));
            Button(UIElement.MouseLeftButtonDownEvent);
            Require(!window.SeekArea.IsMouseCaptured&&bar.Lift==0&&!media.Seekable,"unseekable track cannot be grabbed");
            Settings.SeekWavePulse=true;
            Settings.SeekHover=SeekHover.Wave;
            Settings.SeekIos=false; Settings.SeekWave=true; sync(false); RenderFor(45);
            Require(bar.Opacity<.01 && window.SeekWave.Opacity>.99&&Settings.SeekWavePulse&&Settings.SeekHover==SeekHover.Wave,
                "existing wave and line preferences are unaffected");
            Settings.SeekIos=true; sync(false); RenderFor(45);
            Require(Settings.SeekIosMagnifier&&bar.Opacity>.99&&bar.MagnifierLevel==0,"iOS remembers its choice but cannot hover while unseekable");
            using var prefs = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(AppProfile.SettingsKey);
            Require(prefs?.GetValue(nameof(Settings.SeekIosMagnifier)) is int saved&&saved==1,"iOS magnifier persists in its own key");
            Console.WriteLine($"PASS {checks} real player iOS assertions at {scale:P0}");
            return 0;
        }
        finally { host.Close(); ((FrameLoop)Field("_seekLoop").GetValue(window)!).Stop(); }
    }
}
