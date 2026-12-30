using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland;

sealed partial class WindowProbe
{
    // --icon-packs-probe --player-lyric-offset-chrome-probe [--max-scale]
    int PlayerLyricOffsetChrome()
    {
        Settings.Glass=false;
        Settings.UnsyncedLyrics=true;
        Settings.Mode=IslandMode.Normal;
        typeof(Settings).GetField("_lyrics",BindingFlags.Static|BindingFlags.NonPublic)!.SetValue(null,true);
        var media=(MediaService)Field("_media").GetValue(window)!;
        var lyrics=(LyricsService)Field("_lyrics").GetValue(window)!;
        var clock=(PlaybackClock)typeof(MediaService).GetField("_clock",Flags)!.GetValue(media)!;
        var apply=Method("UpdatePlayerLyrics").CreateDelegate<Action<bool>>(window);
        var result=typeof(LyricsService).GetProperty("Result")!;
        var stored=new Dictionary<string,int>();
        Field("_lyricOffsets").SetValue(window,new LyricsOffsetStore(key=>stored.TryGetValue(key,out int ms)?ms:null,
            (key,ms)=>{if(ms.HasValue)stored[key]=ms.Value;else stored.Remove(key);}));
        Field("_view").SetValue(window,Enum.Parse(Field("_view").FieldType,"MediaBig"));

        void Set(string name,object value)=>typeof(MediaService).GetField(name,Flags)!.SetValue(media,value);
        var duration=TimeSpan.FromSeconds(110);
        Set("_title","Улицы после дождя"); Set("_artist","Тестовый исполнитель"); Set("_duration",duration);
        Set("_sourceDuration",new TrackDuration(duration,DurationOrigin.MediaSession));
        Set("_positionQuality",PositionQuality.MediaSession);

        var player=window.MediaBigView;
        if(player.Parent is Panel panel)panel.Children.Remove(player);
        else if(player.Parent is ContentControl content)content.Content=null;
        else if(player.Parent is Decorator decorator)decorator.Child=null;
        double scale=Environment.GetCommandLineArgs().Contains("--max-scale")?1.30:1;
        double width=player.Width;
        const double height=294;
        player.Height=height; player.Visibility=Visibility.Visible; player.Opacity=1; player.RenderTransform=Transform.Identity;
        window.TitleBig.Text=media.Title; window.ArtistBig.Text=media.Artist;
        var board=new Border
        {
            Child=player,Width=width,Height=height,CornerRadius=new CornerRadius(32),
            Background=new SolidColorBrush(Color.FromRgb(22,22,25)),LayoutTransform=new ScaleTransform(scale,scale),
        };
        var host=new Window
        {
            Resources=window.Resources,Content=board,Width=width*scale,Height=height*scale,
            Left=SystemParameters.VirtualScreenLeft-5000,Top=SystemParameters.VirtualScreenTop-5000,
            WindowStyle=WindowStyle.None,ShowActivated=false,ShowInTaskbar=false,AllowsTransparency=true,
            Background=Brushes.Transparent,ResizeMode=ResizeMode.NoResize,FontFamily=window.FontFamily,Foreground=Brushes.White,
        };

        int checks=0;
        void Require(bool good,string detail)
        {
            if(!good)throw new Exception("Main lyric offset chrome: "+detail);
            Console.WriteLine("OK "+detail); checks++;
        }
        void Feed(LyricsResult next)
        {
            result.SetValue(lyrics,next);
            clock.AnchorPosition(TimeSpan.FromSeconds(6.6));
            apply(true);
            host.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
            window.PlayerLyricBox.BeginAnimation(UIElement.OpacityProperty,null);
            window.PlayerLyricBox.Opacity=1;
            RenderFor(130); host.UpdateLayout();
        }
        static void Hover(UIElement element,bool enter)=>element.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount)
        {
            RoutedEvent=enter?UIElement.MouseEnterEvent:UIElement.MouseLeaveEvent,
        });
        static bool Wheel(UIElement element,int delta)
        {
            var e=new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,delta){RoutedEvent=UIElement.PreviewMouseWheelEvent};
            element.RaiseEvent(e); return e.Handled;
        }
        int Advance()=>(int)Field("_lyricAdvanceMs").GetValue(window)!;
        void Shot(string stem)
        {
            string? output=Environment.GetEnvironmentVariable("DYNAMICISLAND_PLAYER_OFFSET_CHROME_QA");
            if(string.IsNullOrEmpty(output))return;
            double w=window.PlayerLyricBox.ActualWidth,h=window.PlayerLyricBox.ActualHeight;
            var bmp=new RenderTargetBitmap((int)Math.Ceiling(w*scale),(int)Math.Ceiling(h*scale),96*scale,96*scale,PixelFormats.Pbgra32);
            var art=new DrawingVisual();
            using(var dc=art.RenderOpen())
            {
                var clip=new Rect(0,0,w,h);
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(22,22,25)),null,clip,10,10);
                dc.DrawRectangle(new VisualBrush(window.PlayerLyricBox){Stretch=Stretch.Fill},null,clip);
            }
            bmp.Render(art);
            Directory.CreateDirectory(output);
            var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
            using var stream=File.Create(Path.Combine(output,$"player-offset-{stem}-{scale*100:F0}.png"));
            png.Save(stream);
        }
        try
        {
            host.Show(); RenderFor(110);
            string[] phrases=["Всё стихает перед ночью","В окнах горит тёплый свет","Город слушает дождь",
                "Шаги растворяются вдали","Тихо становится дома","Первый луч у порога"];
            var lines=Enumerable.Range(0,30).Select(i=>new LyricsService.Line(
                TimeSpan.FromSeconds(3*i),phrases[i%phrases.Length])).ToArray();
            var doc=new LyricsCandidate("DemoSource",17,media.Title,media.Artist,"",110,17,lines,null,false){HasValidSync=true};
            var synced=new LyricsResult(media.Snapshot,LyricsStatus.Synced,lines,doc);
            Feed(synced);
            var hotspot=window.PlayerLyricSyncHotspot;
            var capsule=window.PlayerLyricSyncBox;
            var gutter=window.PlayerLyricsGutter;
            var buttons=PackDescendants<Button>(capsule).ToArray();
            var reset=buttons.Single(x=>AutomationProperties.GetName(x)=="Сбросить сдвиг текста");
            bool Hidden()=>!capsule.IsHitTestVisible && capsule.Opacity<.01;
            Require(hotspot.IsVisible&&Hidden(),"synced lyrics retain a transparent, noninteractive offset area");
            Require(hotspot.ActualWidth is >=105 and <115 && hotspot.ActualHeight==24 &&
                Math.Abs(hotspot.TranslatePoint(new Point(hotspot.ActualWidth,0),window.PlayerLyricBox).X-window.PlayerLyricBox.ActualWidth)<1,
                "hotspot is exactly the compact upper-right capsule, not the entire lyric header");
            Require(buttons.Length==3 && buttons.All(b=>b.Focusable&&b.IsTabStop&&!b.IsHitTestVisible),"keyboard targets remain navigable; invisible pointer targets do not");
            Shot("idle");

            Hover(window.OpenKaraoke,true); RenderFor(180);
            Require(Hidden(),"merely hovering the main timed lyrics does not show the offset");
            Hover(window.OpenKaraoke,false);
            Require(!Wheel(reset,120)&&Advance()==0,"even a routed wheel event cannot adjust a hidden capsule");

            Hover(hotspot,true); RenderFor(190);
            Require(capsule.IsHitTestVisible&&capsule.Opacity>.99,"hovering that area fades only the capsule in");
            Require(!gutter.IsHitTestVisible&&gutter.Opacity<.01,"offset hover does not show the lyrics scrollbar");
            Require(Wheel(reset,120)&&Advance()==100,"revealed capsule still owns the original wheel adjustment");
            RenderFor(430); Shot("hover");
            Require(Wheel(reset,60)&&Advance()==100,"a partial wheel delta does not adjust");
            Hover(hotspot,false);
            Require(!capsule.IsHitTestVisible && !Wheel(reset,120) && Advance()==100,"mouse-out immediately disconnects offset hit targets during fade");
            RenderFor(260);
            Require(Hidden(),"capsule finishes fade after leaving the hotspot");

            Hover(hotspot,true); RenderFor(185);
            Require(Wheel(reset,60)&&Advance()==100,"a separate hover starts with a clean wheel remainder");
            Require(Wheel(reset,60)&&Advance()==200,"next whole notch works after re-entry");
            reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,reset));
            Require(Advance()==0,"mouse reset keeps the native action");
            Hover(hotspot,false); RenderFor(255);

            Require(Wheel(window.OpenKaraoke,-120),"timed lyrics still take their own scroll event");
            RenderFor(195);
            Require(gutter.IsHitTestVisible&&gutter.Opacity>.99&&Hidden()&&Advance()==0,
                "scrolling the timed text reveals only the scrollbar, never the offset");
            Shot("lyrics-scroll");

            var plain=doc with{HasValidSync=false,PlainLyrics="Первая строка\nВторая строка"};
            Feed(new(media.Snapshot,LyricsStatus.Plain,[],plain));
            Require(!hotspot.IsVisible&&Hidden(),"unsynchronized text has no offset hotspot");
            Feed(synced);
            Require(hotspot.IsVisible&&Hidden(),"synced document reopen does not restore stale reveal state");
            Hover(hotspot,true); RenderFor(195);
            player.Visibility=Visibility.Collapsed; RenderFor(60);
            Require(!hotspot.IsVisible&&Hidden(),"leaving the main player snaps all capsule state inactive");
            Require(Field("_karaokePage").GetValue(window) is null,"karaoke stays untouched and unloaded");
            Console.WriteLine($"PASS {checks} main offset chrome checks at {scale:P0}");
            return 0;
        }
        finally { host.Close(); }
    }
}
