
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland;

sealed partial class WindowProbe
{
    // Tests the real expanded player and visible glyph bounds only in an offscreen
    // host with private settings. No source requests or system playback changes.
    int PlayerReading()
    {
        Settings.Glass=false;
        var media=(MediaService)Field("_media").GetValue(window)!;
        var lyrics=(LyricsService)Field("_lyrics").GetValue(window)!;
        var clock=(PlaybackClock)typeof(MediaService).GetField("_clock",Flags)!.GetValue(media)!;
        void Set(string name,object value)=>typeof(MediaService).GetField(name,Flags)!.SetValue(media,value);
        var apply=Method("UpdatePlayerLyrics").CreateDelegate<Action<bool>>(window);
        var advance=Method("AdvancePlayerLyrics").CreateDelegate<Action<double,double>>(window);
        var refreshSource=Method("RefreshLyricsSourceButton").CreateDelegate<Action<LyricsResult>>(window);
        var result=typeof(LyricsService).GetProperty("Result")!;
        var words=typeof(Lyric).GetField("_words",Flags)!;
        var player=window.MediaBigView;
        if(player.Parent is Panel panel)panel.Children.Remove(player);
        else if(player.Parent is ContentControl content)content.Content=null;
        else if(player.Parent is Decorator decorator)decorator.Child=null;
        double scale=Environment.GetCommandLineArgs().Contains("--max-scale")?1.30:1;
        double width=player.Width,height=294;
        player.Height=height;player.Visibility=Visibility.Visible;player.Opacity=1;player.RenderTransform=Transform.Identity;
        var board=new Border{Child=player,Width=width,Height=height,Background=new SolidColorBrush(Color.FromRgb(22,22,25)),
            CornerRadius=new CornerRadius(32),LayoutTransform=new ScaleTransform(scale,scale)};
        var host=new Window{Resources=window.Resources,Content=board,Width=width*scale,Height=height*scale,
            Left=SystemParameters.VirtualScreenLeft-5000,Top=SystemParameters.VirtualScreenTop-5000,
            WindowStyle=WindowStyle.None,ShowActivated=false,ShowInTaskbar=false,AllowsTransparency=true,
            Background=Brushes.Transparent,ResizeMode=ResizeMode.NoResize,FontFamily=window.FontFamily,Foreground=Brushes.White};

        int checks=0;
        void Check(bool yes,string what){if(!yes)throw new Exception("Player reading: "+what);checks++;}
        void Settle(){host.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle); host.UpdateLayout();}
        void Feed(LyricsResult next,double sec)
        {
            result.SetValue(lyrics,next);
            clock.AnchorPosition(TimeSpan.FromSeconds(sec));
            apply(true);
            refreshSource(next);
            Settle();
            window.PlayerLyricBox.BeginAnimation(UIElement.OpacityProperty,null);
            window.PlayerLyricBox.Opacity=1;
            window.PlayerLyricSourcesAction.BeginAnimation(UIElement.OpacityProperty,null);
            window.PlayerLyricSourcesAction.Opacity=1;
            RenderFor(130);Settle();
        }
        IEnumerable<Lyric> Rows()=>window.PlayerLyricLines.Children.OfType<Lyric>();
        Lyric Row(string text)=>Rows().Single(row=>Equals(words.GetValue(row),text));
        Rect Relative(FrameworkElement el,FrameworkElement target)=>
            el.TransformToAncestor(target).TransformBounds(new Rect(el.RenderSize));
        BitmapSource Snapshot()
        {
            int w=(int)Math.Ceiling(width*scale),h=(int)Math.Ceiling(height*scale);
            var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            var dv=new DrawingVisual();
            using(var dc=dv.RenderOpen())dc.DrawRectangle(new VisualBrush(board){Stretch=Stretch.Fill,ViewboxUnits=BrushMappingMode.Absolute,
                Viewbox=new Rect(0,0,width*scale,height*scale)},null,new Rect(0,0,w,h));
            bmp.Render(dv);
            return bmp;
        }
        int Ink(BitmapSource pixels,Rect rect)
        {
            double sx=pixels.PixelWidth/width,sy=pixels.PixelHeight/height;
            int x=Math.Max(0,(int)Math.Ceiling(rect.Left*sx));
            int y=Math.Max(0,(int)Math.Ceiling(rect.Top*sy));
            int w=Math.Min(pixels.PixelWidth-x,(int)Math.Floor(rect.Right*sx)-x);
            int h=Math.Min(pixels.PixelHeight-y,(int)Math.Floor(rect.Bottom*sy)-y);
            if(w<=0||h<=0)return 0;
            byte[] data=new byte[w*h*4];
            pixels.CopyPixels(new Int32Rect(x,y,w,h),data,w*4,0);
            return Enumerable.Range(0,w*h).Count(i=>data[i*4+1]>78);
        }
        void Save(BitmapSource image,string stem)
        {
            string? output=Environment.GetEnvironmentVariable("DYNAMICISLAND_PLAYER_READING_PREVIEW");
            if(string.IsNullOrEmpty(output)) return;
            Directory.CreateDirectory(output);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
            using var stream=File.Create(Path.Combine(output,$"{stem}-{scale*100:F0}.png"));encoder.Save(stream);
        }
        (bool TopClean,bool BottomClean,bool Painted) TimedPixels(FrameworkElement viewport)
        {
            // Compare complete player frames (same arranged origin and antialias grid),
            // not a render of the detached viewport whose offset would differ.
            var bounds=Relative(viewport,player);
            var image=Snapshot();
            var topSoft=window.PlayerLyricTopSoftEdge;
            var bottomSoft=window.PlayerLyricBottomSoftEdge;
            window.PlayerLyricLines.Opacity=topSoft.Opacity=bottomSoft.Opacity=0;
            var background=Snapshot();
            window.PlayerLyricLines.Opacity=topSoft.Opacity=bottomSoft.Opacity=1;
            double sy=image.PixelHeight/height,sx=image.PixelWidth/width;
            int x=(int)Math.Ceiling(bounds.Left*sx),w=(int)Math.Floor(bounds.Right*sx)-x;
            int top=(int)Math.Ceiling(bounds.Top*sy), bottom=(int)Math.Floor(bounds.Bottom*sy)-1;
            byte[] painted=new byte[w*4], unpainted=new byte[w*4];
            int Delta(int y)
            {
                var rect=new Int32Rect(x,y,w,1);
                image.CopyPixels(rect,painted,w*4,0);background.CopyPixels(rect,unpainted,w*4,0);
                int max=0;
                for(int i=0;i<painted.Length;i++) max=Math.Max(max,Math.Abs(painted[i]-unpainted[i]));
                return max;
            }
            // A fractional screen transform can sample inside the very first faded
            // pixel. Allow rounding noise, never a legible cut glyph at the rim.
            int topDelta=Delta(top),bottomDelta=Delta(bottom);
            if(topDelta>4||bottomDelta>4)
                Console.WriteLine($"Rim pixel delta {topDelta}/{bottomDelta} scale={scale} y={top}..{bottom}");
            return (topDelta<=4,bottomDelta<=4,
                Enumerable.Range(top+2,bottom-top-4).Any(y=>Delta(y)>8));
        }
        try
        {
            typeof(Settings).GetField("_lyrics",BindingFlags.Static|BindingFlags.NonPublic)!.SetValue(null,true);
            typeof(Settings).GetField("_lyricEffects",BindingFlags.Static|BindingFlags.NonPublic)!.SetValue(null,true);
            typeof(Settings).GetField("_textEffect",BindingFlags.Static|BindingFlags.NonPublic)!.SetValue(null,LyricFx.Off);
            Settings.UnsyncedLyrics=true;
            Settings.Mode=IslandMode.Normal;
            var duration=TimeSpan.FromSeconds(30);
            Set("_title","Улицы после дождя");Set("_artist","Тестовый исполнитель");Set("_duration",duration);
            Set("_sourceDuration",new TrackDuration(duration,DurationOrigin.MediaSession));
            Set("_positionQuality",PositionQuality.MediaSession);
            window.TitleBig.Text=media.Title;window.ArtistBig.Text=media.Artist;
            window.PosText.Text="0:04";window.RemText.Text="0:26";
            string first="На пустой остановке ветер листает бумагу, а в окнах напротив уже загорается свет";
            string following="Я запомню дорогу домой под последним дождём, когда растворяются тени домов";
            string genuine="作词是一种快乐，我走在街上";
            var raw=new[]{new LyricsService.Line(TimeSpan.Zero,"作词: Псевдоним"),
                new LyricsService.Line(TimeSpan.FromSeconds(3),first),
                new LyricsService.Line(TimeSpan.FromSeconds(7),following),
                new LyricsService.Line(TimeSpan.FromSeconds(11),genuine),
                new LyricsService.Line(TimeSpan.FromSeconds(17),"作曲: Псевдоним")};
            var rendered=LyricsContentCleaner.Lines(raw);
            var doc=new LyricsCandidate("DemoSource",17,media.Title,media.Artist,"",30,17,raw,null,false){HasValidSync=true};
            var synced=new LyricsResult(media.Snapshot,LyricsStatus.Synced,rendered,doc);
            var presentation=LyricsPresentation.FromResult(synced,DateTimeOffset.UtcNow);
            host.Show();RenderFor(110);
            string[] shortPhrases=["Всё стихает перед ночью","В окнах горит тёплый свет","Город слушает дождь",
                "Шаги растворяются вдали","Тихо становится дома"];
            var intro = rendered.Select((line,i) => new LyricsService.Line(TimeSpan.FromSeconds(3+i*4), shortPhrases[i])).ToArray();
            var introResult = new LyricsResult(media.Snapshot,LyricsStatus.Synced,intro,doc);
            foreach (int time in new[]{0,4,8})
            {
                Feed(introResult,time);
                int activeIndex = time < 7 ? 0 : 1;
                Rect middle = Relative(Row(shortPhrases[activeIndex]),window.PlayerTimedViewport);
                Rect below = Relative(Row(shortPhrases[activeIndex+1]),window.PlayerTimedViewport);
                Check(Math.Abs(middle.Top + middle.Height/2 - 35)<1 && below.Bottom<=67,
                    $"centered intro at {time}: {middle}, preview {below}");
            }
            Feed(synced,4);
            var viewport=window.PlayerTimedViewport;

            var currentFlag=typeof(Lyric).GetField("_current",Flags)!;
            (Rect Bounds,double Scale,double Alpha) Pose(Lyric row)=>
                (Relative(row,viewport),((ScaleTransform)((TransformGroup)row.RenderTransform).Children[0]).ScaleX,row.Opacity);
            void CheckOpening(LyricsResult song,string firstText,string laterText,string tag)
            {
                Feed(song,0.5);
                var seen=Row(firstText);
                var before=Pose(seen);
                Check(before.Bounds.Top>=3&&before.Bounds.Bottom<=viewport.Height-3&&before.Scale==1&&before.Alpha==1&&
                    seen.Progress==0&&currentFlag.GetValue(seen) is false,$"{tag}: first readable phrase starts in its final pose, without karaoke progress");
                clock.AnchorPosition(TimeSpan.FromSeconds(2.5));apply(false);Settle();
                Check(Pose(seen)==before&&seen.Progress==0&&currentFlag.GetValue(seen) is false,
                    $"{tag}: no early highlighting in the half second before the first phrase");
                Save(Snapshot(),"Player-First-Wait-"+tag);
                clock.AnchorPosition(TimeSpan.FromSeconds(3.2));apply(false);Settle();
                Check(ReferenceEquals(Row(firstText),seen)&&Pose(seen)==before&&seen.Progress>0&&currentFlag.GetValue(seen) is true&&
                    Field("_playerScrolling").GetValue(window) is false,$"{tag}: first tick paints progress without moving or scaling any part of the phrase");
                Save(Snapshot(),"Player-First-Sung-"+tag);
                Feed(song,8);
                Check(Row(laterText).Opacity==1&&Row(laterText).Progress>0&&Row(firstText).Opacity<1,
                    $"{tag}: opening in the middle reads the actually timed phrase instead of forcing the intro");
                clock.AnchorPosition(TimeSpan.FromSeconds(1));apply(true);Settle();
                var rewound=Row(firstText);
                Check(Pose(rewound)==before&&rewound.Progress==0&&currentFlag.GetValue(rewound) is false,
                    $"{tag}: seeking back restores precisely the intro pose and clears the old sweep");
                clock.AnchorPosition(TimeSpan.FromSeconds(3.25));apply(false);Settle();
                Check(Pose(rewound)==before&&rewound.Progress>0&&Field("_playerScrolling").GetValue(window) is false,
                    $"{tag}: after seeking back, the first vocal starts again without a size/position jump");
            }
            CheckOpening(introResult,shortPhrases[0],shortPhrases[1],"delay");
            CheckOpening(synced,first,following,"markers");
            Feed(synced,4);

            Check(viewport.Visibility==Visibility.Visible&&Math.Abs(viewport.ActualHeight-70)<.5&&
                window.PlayerLyricSource.Visibility==Visibility.Collapsed&&window.PlayerLyricSource.Text.Length==0,
                "timed playback reserves the empty 14 DIP footer");
            Check(window.PlayerLyricSourcesAction.IsEnabled&&
                Equals(window.PlayerLyricSourcesAction.Content,"Источники ›"),"source action uses a generic label, not a provider name");
            Check(window.OpenKaraoke.IsVisible&&Math.Abs(window.OpenKaraoke.ActualHeight-84)<.5,
                "the blank footer remains part of the Karaoke hit target");
            Check(Relative(viewport,player).Bottom<=Relative(window.PlayerSeekTimeline,player).Top,
                "lyric viewport stops before playback progress");
            var current=Row(first);var next=Row(following);
            Check(current.Opacity>.99&&current.Progress>0&&next.Opacity<current.Opacity&&next.Effect==null,
                "current lyric keeps timed progress; following lyric is distinct but readable");
            Rect active=Relative(current,viewport),upcoming=Relative(next,viewport);
            Check(active.Height>=35&&upcoming.Height>=33&&active.Top>=3&&upcoming.Top+16<=68&&upcoming.Top>=active.Bottom,
                $"active wrapped lyric and next baseline fit: active={active} following={upcoming}");
            var clippedArea=Relative(next,player);
            Check(Ink(Snapshot(),new Rect(clippedArea.Left,clippedArea.Top,clippedArea.Width,16))>=18,
                "the first baseline of the upcoming wrapped phrase actually paints");
            Feed(introResult,8);
            var introFrame=Snapshot();
            Save(introFrame,"Player-Three-Lines");
            foreach(string phrase in shortPhrases.Take(3))
            {
                var row=Row(phrase);
                var rect=Relative(row,viewport);
                int ink=Ink(introFrame,Relative(row,player));
                Check(rect.Top>=3&&rect.Bottom<=67&&row.Effect==null&&ink>=18,
                    $"straight first/active/next set displays all three crisp lines: {phrase} {rect} ink={ink} effect={row.Effect}");
            }
            string shortPreview="А после было тихо";
            string previousWrap="В старых переулках медленно зажигались витрины, и повсюду отражались фонари";
            string trailer="Никто больше не ждёт";
            var motionLines=new[]{new LyricsService.Line(TimeSpan.FromSeconds(1),previousWrap),
                new LyricsService.Line(TimeSpan.FromSeconds(5),first),new LyricsService.Line(TimeSpan.FromSeconds(9),shortPreview),
                new LyricsService.Line(TimeSpan.FromSeconds(13),following),new LyricsService.Line(TimeSpan.FromSeconds(17),trailer)};
            var motionDoc=doc with {Lines=motionLines};
            var motionResult=new LyricsResult(media.Snapshot,LyricsStatus.Synced,motionLines,motionDoc);
            Feed(motionResult,6);
            Check(Relative(Row(first),viewport).Height>=35&&Relative(Row(shortPreview),viewport).Bottom<67,
                "2+1 layout maintains the full active phrase plus the short preview without phrase hiding");
            var previewInPlayer=Relative(Row(shortPreview),player);
            Check(Ink(Snapshot(),previewInPlayer)>=18,"the full short preview actually paints");
            Save(Snapshot(),"Player-Reading");
            var mainClock=(System.Diagnostics.Stopwatch)Field("_clock").GetValue(window)!;
            var topSoft=window.PlayerLyricTopSoftEdge;
            var bottomSoft=window.PlayerLyricBottomSoftEdge;
            Check(topSoft.ActualHeight==5&&bottomSoft.ActualHeight==5&&viewport.Effect is null&&
                Rows().All(row=>row.Effect is null),"blur is attached only to two small strips, not the reading area or any lyric");
            bool topBlur=false,bottomBlur=false;
            void DifferenceAtEdges()
            {
                var a=Snapshot();
                topSoft.Opacity=bottomSoft.Opacity=0;
                var b=Snapshot();
                topSoft.Opacity=bottomSoft.Opacity=1;
                var bounds=Relative(viewport,player);
                double sy=a.PixelHeight/height,sx=a.PixelWidth/width;
                int x=(int)Math.Ceiling(bounds.Left*sx),w=(int)Math.Floor(bounds.Right*sx)-x;
                int y=(int)Math.Ceiling(bounds.Top*sy),h=(int)Math.Floor(bounds.Bottom*sy)-y;
                byte[] p=new byte[w*h*4],q=new byte[p.Length];
                var region=new Int32Rect(x,y,w,h);
                a.CopyPixels(region,p,w*4,0);b.CopyPixels(region,q,w*4,0);
                int margin=(int)Math.Ceiling(5*sy),stride=w*4;
                topBlur|=!p.AsSpan(0,margin*stride).SequenceEqual(q.AsSpan(0,margin*stride));
                bottomBlur|=!p.AsSpan((h-margin)*stride).SequenceEqual(q.AsSpan((h-margin)*stride));
                int strong=0,maxDelta=0,minY=h,maxY=-1;
                for(int i=margin*stride;i<(h-margin)*stride;i++)
                {
                    int delta=Math.Abs(p[i]-q[i]);
                    if(delta==0) continue;
                    minY=Math.Min(minY,i/stride);maxY=Math.Max(maxY,i/stride);
                    maxDelta=Math.Max(maxDelta,delta);
                    if(delta>2) strong++;
                }
                if(strong>0)
                    throw new Exception($"Optical edge treatment changed central pixels: y={minY}..{maxY} / {h} m={margin}, max={maxDelta}, strong={strong}.");
            }
            void Animate(double at,string text,string label)
            {
                var tracked=Row(text);
                double previous=Relative(tracked,viewport).Top;
                clock.AnchorPosition(TimeSpan.FromSeconds(at));
                apply(false);
                double now=mainClock.Elapsed.TotalSeconds;
                bool enteringEdge=false,moved=false,painted=false,cleanBits=true;
                string failure="";
                double from=previous;
                for(int frame=0;frame<88;frame++)
                {
                    now+=1d/120;
                    advance(now,1d/120);
                    var y=Relative(tracked,viewport).Top;
                    moved |= Math.Abs(y-previous)>.015 && Math.Abs(y-from)>.5;
                    previous=y;
                    foreach(var row in Rows())
                    {
                        var bounds=Relative(row,viewport);
                        enteringEdge |= bounds.Top<0&&bounds.Bottom>4 || bounds.Top<viewport.Height-4&&bounds.Bottom>viewport.Height;
                    }
                    if(frame%4==0) DifferenceAtEdges();
                    var pixels=TimedPixels(viewport);
                    if(!(pixels.TopClean&&pixels.BottomClean)&&cleanBits)
                    {
                        failure+=$" frame={frame} top={pixels.TopClean} bottom={pixels.BottomClean}";
                        Save(Snapshot(),"Player-Edge-"+label);
                    }
                    cleanBits &= pixels.TopClean&&pixels.BottomClean;
                    painted |= pixels.Painted;
                    if(frame==22) Save(Snapshot(),"Player-Motion-"+label);
                }
                Check(moved && Math.Abs(previous-from)>3,$"{label}: intermediate spring positions and substantial travel");
                Check(enteringEdge,$"{label}: geometry travels continuously through the edge rather than hiding a phrase");
                Check(cleanBits&&painted,$"{label}: real frame ink fades to zero only at the very rim ({cleanBits}/{painted}){failure}");
            }
            Animate(10,shortPreview,"forward");
            Animate(6,first,"backward");
            Check(topBlur&&bottomBlur,"both optical strips make a measured difference to moving ink, never to the center");
            foreach(var mode in new[]{IslandMode.Economy,IslandMode.Game})
            {
                Settings.Mode=mode; apply(false); Settle();
                Check(topSoft.Visibility==Visibility.Collapsed&&bottomSoft.Visibility==Visibility.Collapsed&&viewport.OpacityMask is not null,
                    $"{mode} releases both blur strips and retains the no-filter edge fade");
            }
            Settings.Mode=IslandMode.Normal;
            Feed(synced,4);
            clock.AnchorPosition(TimeSpan.FromSeconds(8));apply(true);Settle();
            Check(Row(following).Opacity>.99&&Row(genuine).Opacity<1,
                "seek updates active/next and leaves a Chinese lyric without a metadata delimiter untouched");
            Check(presentation.Credits.Contains("作词 / 作曲: Псевдоним")&&
                presentation.Attribution.Contains("DemoSource")&&ReferenceEquals(doc.Lines,raw)&&
                rendered[0].Text==""&&rendered[^1].Text==""&&rendered[0].Time==raw[0].Time&&rendered[^1].Time==raw[^1].Time,
                "leading and trailing authors remain in the original document without altering lyric timestamps");
            var parts=new MainWindow.LyricsPresentationControls(window.PlayerLyricBox,viewport,window.PlayerPlainScroll,
                window.PlayerPlainText,window.PlayerLyricStatus,window.PlayerLyricMessage,window.PlayerLyricSource,
                window.PlayerLyricRetryAction,window.PlayerLyricRetryCompact);
            MainWindow.ApplyLyricsPresentation(presentation,true,parts);Settle();
            Check(viewport.Visibility==Visibility.Collapsed&&window.PlayerPlainScroll.IsVisible&&window.PlayerLyricSource.IsVisible&&
                window.PlayerLyricSource.Text.Contains("DemoSource")&&window.PlayerLyricSource.Text.Contains("作词"),
                "full text keeps attribution and uses its own viewport");
            var plain=doc with{PlainLyrics="Lyrics by: Author\nПервая строка\nВторая строка",HasValidSync=false};
            Feed(new(media.Snapshot,LyricsStatus.Plain,[],plain),0);
            Check(viewport.Visibility==Visibility.Collapsed&&!window.OpenKaraoke.IsVisible&&window.PlayerPlainScroll.IsVisible&&
                Math.Abs(window.PlayerPlainScroll.ActualHeight-64)<.5&&window.PlayerPlainText.Text.StartsWith("Первая")&&
                window.PlayerLyricSource.IsVisible&&window.PlayerLyricSource.Text.Contains("Lyrics by: Author")&&
                window.PlayerLyricSource.Text.Contains("DemoSource")&& Equals(window.PlayerLyricSourcesAction.Content,"DemoSource ›"),
                "unsynced lyrics, source footer and existing scroll layout remain intact");
            Feed(synced,4);
            Check(Row(first).Opacity>.99&&viewport.IsVisible&&!window.PlayerLyricSource.IsVisible,
                "plain-to-synced transition restores next-line preview and hides metadata again");
            Console.WriteLine($"PASS {checks} expanded player reading assertions {scale:P0}; offscreen, no shell or media services.");
            return 0;
        }
        finally {Method("ClearPlayerLyricsRows").Invoke(window,null);host.Close();}
    }
}
