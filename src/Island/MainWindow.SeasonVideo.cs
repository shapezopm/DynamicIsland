using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DynamicIsland;

public partial class MainWindow
{
    bool _seasonClosed,_seasonAutoPending,_seasonFinishing,_seasonHandoff,_seasonHandoffSwitch,_seasonFromFresh,_seasonCompleting,_seasonPreview;
#if SEASON_PREVIEW_BUTTON
    internal static bool ShowSeasonPreviewButton=>true;
#else
    internal static bool ShowSeasonPreviewButton=>false;
#endif
    sealed class NativeSeasonSession
    {
        internal readonly CancellationTokenSource Cancellation=new();
        internal readonly object Gate=new();
        internal VideoFrame? Pending;
        internal DispatcherOperation? Render;
        internal bool Stopped;
        internal Task? Worker;
    }
    NativeSeasonSession? _nativeSeason;
    Task? _seasonCleanup;
    // Visit identity protects a pending UI continuation from a later replay.
    int _seasonVisit;
    // Encoded crossfade spans 19.000..21.883 s. Normalize only the black matte
    // after that overlap. Smoothly uncrop the image before the first thread stroke.
    const double GreetingMatteTime=22.0, GreetingFitStart=18.8, GreetingFitEnd=19.2;
    const double LegacyGreetingEnd=26.14, LegacyFadeSeconds=.38, CompleteMovieTime=28.566667;
    internal string SeasonVideoStatus {get;private set;}="Idle";
    internal int SeasonVideoFrameCount {get;private set;}
    internal TimeSpan SeasonVideoPosition {get;private set;}
    internal bool SeasonAudioEnabled {get;set;}=true;
    internal static bool SeasonAssetPresent=>typeof(MainWindow).Assembly.GetManifestResourceInfo("Season2027.mp4")!=null;
    internal static async Task<string> ExtractSeasonMovieAsync(CancellationToken token)
    {
        string path=Path.Combine(Path.GetTempPath(),$"DynamicIsland.Season2027.{Environment.ProcessId}.{Guid.NewGuid():N}.mp4");
        try{
            using var source=typeof(MainWindow).Assembly.GetManifestResourceStream("Season2027.mp4")??throw new FileNotFoundException("Season movie resource");
            using(var target=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.Asynchronous|FileOptions.SequentialScan))
                await source.CopyToAsync(target,65536,token).ConfigureAwait(false);
            return path;
        }catch {DeleteSeasonMovie(path);throw;}
    }
    static void DeleteSeasonMovie(string? path)
    {
        if(path==null)return;
        try{File.Delete(path);}catch(Exception ex){App.Log(ex);}
    }
    bool SeasonStateBlocked=>_exiting||_hiddenByFullscreen||_sentAway||_pickingArea||_doNotDisturb==true
        ||Settings.GameMode||_discord.InCall||_obs.Capturing||_countdown.IsActive||_ringing||_showingUpdateFinish
        ||_transientView!=null||_draggingOut||_forcedView!=null||_dragOver||_grab!=Grab.None||_pickingFiles;
    bool SeasonBlocked=>SeasonStateBlocked||!IsolatedVisualProbe&&_hwnd!=IntPtr.Zero&&Native.TryGetForegroundFullscreen(_hwnd,out _,out _);
    void PollSeasonInterruption()
    {
        if(_panel==Panel.Season && SeasonBlocked)FinishSeason(false);
    }
    bool _cardOffered;
    void OpenSeasonCard()
    {
        if(_transientView!=View.SeasonCard)return;
        _transientTimeout.Cancel();
        _transientView=null;
        if(!SeasonBlocked && _seasonCleanup?.IsCompleted!=false && Settings.SeasonAvailable && Settings.OfferSeason()) StartSeason(false);
        else UpdateView();
    }
    void PollSeasonQueue()
    {
        if(_view==View.Settings)RefreshSeasonRow();
        if(!_cardOffered && !_seasonAutoPending && !_rehearsal && !IsolatedVisualProbe &&
           _ticks>=4*ClockUpdateTicks && _panel==Panel.None && !_morphing && !_pressed &&
           Settings.SeasonNoticeAvailable && !Settings.NeedsWelcome && SeasonAssetPresent && !UpdateLoading &&
           _activeNotification==null && !SeasonBlocked)
        {
            ShowTransient(View.SeasonCard,9);
            _cardOffered=_transientView==View.SeasonCard;
            // Persist the successful automatic offer, even if it times out unopened.
            // Offered keeps the manual gift available, but suppresses another automatic card.
            if(_cardOffered)Settings.OfferSeason();
        }
        if(!_seasonAutoPending || _panel!=Panel.None || _morphing || _pressed || SeasonBlocked || _seasonCleanup?.IsCompleted==false)return;
        _seasonAutoPending=false;
        if(!Settings.SeasonAvailable)return;
        if(!Settings.OfferSeason())return;
        if(!SeasonAssetPresent)return;
        StartSeason(true);
    }
    void RefreshSeasonRow()
    {
        if(!_views.TryGetValue(View.Settings,out var page))return;
        var row=WelcomePart<Button>(page,"SeasonGiftRow");
        bool visible=Settings.SeasonReplay && SeasonAssetPresent;
        var label=WelcomePart<TextBlock>(page,"SeasonGiftLabel");
        ApplySeasonGiftLocale(row, label);
        label.Foreground=Settings.SeasonAvailable?_orange:Brushes.White;
        SetUpdateRowInk(WelcomePart<DynamicIsland.Icon>(page,"GiftIcon"),WelcomePart<DynamicIsland.Icon>(page,"GiftArrow"),Settings.SeasonAvailable);
        row.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
        row.IsEnabled=!_seasonFinishing && _seasonCleanup?.IsCompleted!=false;
        var preview=WelcomePart<Button>(page,"SeasonPreviewRow");
        preview.Visibility=ShowSeasonPreviewButton && SeasonAssetPresent?Visibility.Visible:Visibility.Collapsed;
        preview.IsEnabled=preview.Visibility==Visibility.Visible && !Settings.NeedsWelcome && row.IsEnabled;
    }
    void SeasonGift_Click(object sender,RoutedEventArgs e)
    {
        e.Handled=true;
        if(_panel!=Panel.Settings || !Settings.SeasonReplay || SeasonBlocked || _seasonFinishing || _seasonCleanup?.IsCompleted==false)return;
        _seasonAutoPending=false;
        if(Settings.SeasonAvailable && !Settings.OfferSeason())return;
        // Button.Click is a mouse-up action; the parent pressed pose may still be set.
        _pressed=false;
        StartSeason(Settings.NeedsWelcome);
    }
    void SeasonPreview_Click(object sender,RoutedEventArgs e)
    {
        e.Handled=true;
        if(!ShowSeasonPreviewButton || !SeasonAssetPresent || _panel!=Panel.Settings ||
            Settings.NeedsWelcome || SeasonBlocked || _seasonFinishing || _seasonCleanup?.IsCompleted==false)return;
        _pressed=false;
        BeginSeasonVisit(false,true);
    }
    void StartSeason(bool firstRun)=>BeginSeasonVisit(firstRun,false);
    void BeginSeasonVisit(bool firstRun,bool preview)
    {
        if(_seasonClosed||_exiting||_nativeSeason!=null||_seasonCleanup?.IsCompleted==false)return;
        ++_seasonVisit;
        if(!preview)_cardOffered=true;
        _seasonFromFresh=firstRun;
        _seasonPreview=preview;
        _seasonHandoff=false;
        _seasonCompleting=false;
        _seasonFinishing=false;
        SeasonVideoStatus="Envelope"; SeasonVideoFrameCount=0; SeasonVideoPosition=TimeSpan.Zero;
        ShowPanel(Panel.Season);
        // Rehearsal tests the edit and native handoff directly, without opening the envelope.
        if(preview && _view==View.Season)StartNativeSeason();
    }
    void ChangeSeasonFace(View previous,View target)
    {
        if(previous==View.Season && target!=View.Season && !_seasonCompleting)
        {
            ++_seasonVisit;
            _seasonFinishing=true;
            _seasonHandoff=false;
            // A critical activity may force navigation while an ordinary finish
            // is already awaiting teardown. Never replace that outstanding task
            // with an already-completed second stop, or a replay may start early.
            var cleanup=StopSeasonPlayback();
            _=ForgetSeasonCleanupAsync(cleanup);
            _seasonFinishing=false;
            if(!_seasonPreview && _seasonFromFresh && Settings.NeedsWelcome)_guidePending=true;
            _seasonPreview=false;
            if(_panel==Panel.Season)_panel=Panel.None;
        }
        if(target==View.Settings)RefreshSeasonRow();
        if(target!=View.Season)return;
        var page=_views[target];
        ApplySeasonSkipLocale(page);
        WelcomePart<WelcomeHandwriting>(page,"SeasonInk").Visibility=Visibility.Collapsed;
        var envelope=WelcomePart<SeasonEnvelope>(page,"Envelope");
        var image=WelcomePart<Image>(page,"SeasonVideoFrame");
        image.Source=null;
        image.Opacity=1;
        image.Stretch=Stretch.Uniform;
        image.RenderTransformOrigin=new Point(.5,.5);
        image.RenderTransform=new ScaleTransform(1,1);
        envelope.Visibility=_seasonPreview?Visibility.Collapsed:Visibility.Visible;
        envelope.Reset();
        if(previous==View.SeasonCard){SetCardPress(false);TapEnvelope(envelope);}
        SeasonHover(page,null!);
    }
    void CardRelease(object sender,MouseEventArgs e)=>SetCardPress(false);
    void SetCardPress(bool down)
    {
        if(!SystemParameters.ClientAreaAnimation){
            CardPress.BeginAnimation(ScaleTransform.ScaleXProperty,null);
            CardPress.BeginAnimation(ScaleTransform.ScaleYProperty,null);
            CardPress.ScaleX=CardPress.ScaleY=1;
            return;
        }
        foreach(var axis in new[]{ScaleTransform.ScaleXProperty,ScaleTransform.ScaleYProperty}){
            double current=(double)CardPress.GetValue(axis);
            var pulse=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
            pulse.KeyFrames.Add(new DiscreteDoubleKeyFrame(current,TimeSpan.Zero));
            if(down || current>.992)
                pulse.KeyFrames.Add(new EasingDoubleKeyFrame(.978,TimeSpan.FromMilliseconds(down?90:48),new QuadraticEase{EasingMode=EasingMode.EaseOut}));
            if(!down){
                pulse.KeyFrames.Add(new EasingDoubleKeyFrame(1.004,TimeSpan.FromMilliseconds(175),new SineEase{EasingMode=EasingMode.EaseInOut}));
                pulse.KeyFrames.Add(new EasingDoubleKeyFrame(1,TimeSpan.FromMilliseconds(300),new SineEase{EasingMode=EasingMode.EaseInOut}));
            }
            CardPress.SetValue(axis,down ? .978 : 1d);
            CardPress.BeginAnimation(axis,pulse);
        }
    }
    void EnvelopeDown(object sender,MouseButtonEventArgs e)
    {
        e.Handled=true;
        var card=(SeasonEnvelope)sender;
        card.Focus();if(card.CaptureMouse())SetCardPress(true);
    }
    void EnvelopeUp(object sender,MouseButtonEventArgs e)
    {
        e.Handled=true;
        var card=(SeasonEnvelope)sender;
        if(!card.IsMouseCaptured)return;
        card.ReleaseMouseCapture();
        if(card.IsMouseOver)TapEnvelope(card);
    }
    void EnvelopeKey(object sender,KeyEventArgs e)
    {
        if(e.Key is not (Key.Space or Key.Enter) || e.IsRepeat)return;
        e.Handled=true;SetCardPress(false);TapEnvelope((SeasonEnvelope)sender);
    }
    void TapEnvelope(SeasonEnvelope card)
    {
        if(_seasonFinishing || _view!=View.Season || card.Taps>=5)return;
        int visit=_seasonVisit;
        card.Advance(()=>{
            if(visit==_seasonVisit && _view==View.Season && !_seasonFinishing && _nativeSeason==null &&
                ReferenceEquals(card,WelcomePart<SeasonEnvelope>(_views[View.Season],"Envelope")))StartNativeSeason();
        });
    }
    void SeasonHover(object sender,MouseEventArgs e)
    {
        if(sender is not FrameworkElement page)return;
        var skip=WelcomePart<Button>(page,"SeasonSkip");
        bool show=page.IsMouseOver;
        skip.IsHitTestVisible=show;
        skip.Focusable=show;
        double from=skip.Opacity;skip.BeginAnimation(OpacityProperty,null);
        skip.Opacity=show?1:0;
        if(SystemParameters.ClientAreaAnimation)skip.BeginAnimation(OpacityProperty,new DoubleAnimation(from,skip.Opacity,Motion.Ms(160)){FillBehavior=FillBehavior.Stop});
    }
    void SeasonSkip_Click(object sender,RoutedEventArgs e){e.Handled=true; if(_view==View.Season)FinishSeason(true,false);}
    void StartNativeSeason()
    {
        if(_seasonClosed||_exiting||_view!=View.Season||_seasonFinishing||_nativeSeason!=null||_seasonCleanup?.IsCompleted==false)return;
        if(!SeasonAssetPresent){SeasonVideoStatus="NoAsset";FinishSeason(false);return;}
        var session=new NativeSeasonSession();
        _nativeSeason=session;
        SeasonVideoStatus="NativeLoading";
        var token=session.Cancellation.Token;
        session.Worker=Task.Run(async()=>{
            Exception? failure=null;
            string? path=null;
            try{
                path=await ExtractSeasonMovieAsync(token).ConfigureAwait(false);
                await SeasonVideoReader.PlayAsync(path,f=>OfferNativeFrame(session,f),token,SeasonAudioEnabled&&!IsolatedVisualProbe).ConfigureAwait(false);
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested){}
            catch(Exception ex){failure=ex;}
            finally{DeleteSeasonMovie(path);}
            // Completion action has no frame/buffer, stale work is harmless.
            if(!token.IsCancellationRequested && !Dispatcher.HasShutdownStarted)
                _=Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
                    if(!ReferenceEquals(_nativeSeason,session))return;
                    if(failure!=null)App.Log(failure);
                    bool completed=failure==null&&SeasonVideoFrameCount>0&&SeasonVideoPosition.TotalSeconds>=CompleteMovieTime;
                    FinishSeason(completed,completed);
                }));
        });
    }
    void OfferNativeFrame(NativeSeasonSession session,VideoFrame frame)
    {
        // The title has a near-black matte. Normalize it on the decoder thread only.
        if(frame.Position.TotalSeconds>=GreetingMatteTime){
            var black=new System.Numerics.Vector<byte>(17);
            var pixels=frame.Pixels.AsSpan(0,frame.Stride*frame.Height);
            int size=System.Numerics.Vector<byte>.Count;
            while(pixels.Length>=size){
                var block=new System.Numerics.Vector<byte>(pixels);
                (block & System.Numerics.Vector.GreaterThan(block,black)).CopyTo(pixels);
                pixels=pixels[size..];
            }
            for(int i=0;i<pixels.Length;i++)if(pixels[i]<=17)pixels[i]=0;
        }
        lock(session.Gate){
            if(session.Stopped||Dispatcher.HasShutdownStarted){frame.Dispose();return;}
            session.Pending?.Dispose();
            session.Pending=frame;
            if(session.Render!=null)return;
            session.Render=Dispatcher.BeginInvoke(DispatcherPriority.Render,new Action(()=>PresentNativeFrame(session)));
        }
    }
    void PresentNativeFrame(NativeSeasonSession session)
    {
        VideoFrame? frame;
        lock(session.Gate){frame=session.Pending;session.Pending=null;session.Render=null;}
        using(frame){
            if(frame==null||!ReferenceEquals(_nativeSeason,session)||_view!=View.Season || _exiting)return;
            // Do not wait until a one-second queue poll to yield the decoder/audio.
            if(SeasonStateBlocked){FinishSeason(false);return;}
            bool legacy=!_seasonFromFresh && !_seasonPreview;
            if(legacy && frame.Position.TotalSeconds>=LegacyGreetingEnd){FinishSeason(true);return;}
        var image=WelcomePart<Image>(_views[View.Season],"SeasonVideoFrame");
        if(SeasonVideoFrameCount==0 && !_seasonPreview){
            var card=WelcomePart<SeasonEnvelope>(_views[View.Season],"Envelope");
            card.IsHitTestVisible=false;
            var fade=new DoubleAnimation(card.Opacity,0,Motion.Ms(220)){FillBehavior=FillBehavior.Stop};
            int visit=_seasonVisit;
            fade.Completed+=(_,_)=>
            {
                if(visit==_seasonVisit && ReferenceEquals(_nativeSeason,session))
                    card.Visibility=Visibility.Collapsed;
            };
            card.Opacity=0;
            if(SystemParameters.ClientAreaAnimation)card.BeginAnimation(OpacityProperty,fade);
            else card.Visibility=Visibility.Collapsed;
        }
        // Uniform at a center-anchored fill scale matches the former UniformToFill.
        // Leave the snowy opening uncropped gradually before the title, never jump
        // between two layout scaling modes during handwriting.
        if(image.RenderTransform is ScaleTransform fit){
            double x=image.Width/frame.Width, y=image.Height/frame.Height;
            double fill=Math.Max(x,y)/Math.Min(x,y);
            double t=Math.Clamp((frame.Position.TotalSeconds-GreetingFitStart)/(GreetingFitEnd-GreetingFitStart),0,1);
            double scale=1+(fill-1)*(1-t*t*(3-2*t));
            if(fit.ScaleX!=scale)fit.ScaleX=fit.ScaleY=scale;
        }
        // Returning users never enter the tutorial. Fade only the closing
        // greeting before Hello; let a first install continue the original movie.
        if(legacy && frame.Position.TotalSeconds>=LegacyGreetingEnd-LegacyFadeSeconds)
        {
            double t=Math.Clamp((frame.Position.TotalSeconds-LegacyGreetingEnd+LegacyFadeSeconds)/LegacyFadeSeconds,0,1);
            image.Opacity=1-t*t*(3-2*t);
        }

            try{
                if(image.Source is not WriteableBitmap bitmap||bitmap.PixelWidth!=frame.Width||bitmap.PixelHeight!=frame.Height){
                    bitmap=new WriteableBitmap(frame.Width,frame.Height,96,96,PixelFormats.Bgr32,null);
                    image.Source=bitmap;
                }
                bitmap.WritePixels(new Int32Rect(0,0,frame.Width,frame.Height),frame.Pixels,frame.Stride,0);
                SeasonVideoFrameCount++; SeasonVideoPosition=frame.Position;
                SeasonVideoStatus="NativePlaying";
            }catch(Exception ex){App.Log(ex);FinishSeason(false);}
        }
    }
    async void FinishSeason(bool seen,bool natural=false)
    {
        if(_seasonFinishing||_panel!=Panel.Season)return;
        int visit=_seasonVisit; _seasonFinishing=true;
        if(!_seasonPreview){
            _seasonAutoPending=false;
            if(seen)seen=Settings.FinishSeason();
            if(seen){RefreshSeasonRow();RefreshUpdatePage();}
        }
        // Keep only the matching vector pose for a first install or an isolated rehearsal.
        _seasonHandoff=natural&&(_seasonPreview||_seasonFromFresh&&Settings.NeedsWelcome);
        if(_seasonHandoff && _views.TryGetValue(View.Season,out var page)){
            var ink=WelcomePart<WelcomeHandwriting>(page,"SeasonInk");
            WelcomePart<Image>(page,"SeasonVideoFrame").Source=null;
            ink.ShowSeasonHello();ink.Visibility=Visibility.Visible;
        }
        var cleanup=StopSeasonPlayback();

        try{await cleanup.ConfigureAwait(false);}
        catch(Exception ex){App.Log(ex);}
        if(Dispatcher.HasShutdownStarted||_seasonClosed)return;
        await Dispatcher.InvokeAsync(()=>CompleteSeasonTransition(cleanup,seen,visit));
    }
    void CompleteSeasonTransition(Task cleanup,bool seen,int visit)
    {
        if(ReferenceEquals(_seasonCleanup,cleanup))_seasonCleanup=null;
        if(_seasonClosed||_exiting||visit!=_seasonVisit)return;
        SeasonVideoStatus=seen?"Ended":"Interrupted";
        _seasonFinishing=false;
        RefreshSeasonRow();
        bool preview=_seasonPreview;
        _seasonPreview=false;
        if(_panel!=Panel.Season || _view!=View.Season){_seasonHandoff=false;return;}
        _seasonCompleting=true;
        if((preview?seen:_seasonFromFresh&&Settings.NeedsWelcome) && !SeasonBlocked){
            if(preview){
                _rehearsal=true;
                _guideSuspended=false;
            }else _guidePending=false;
            _guideStep=0;ShowPanel(Panel.Welcome);
        }else{
            _seasonHandoff=false;
            if(!preview&&Settings.NeedsWelcome)_guidePending=true;
            ShowPanel(Panel.None);
        }
        _seasonCompleting=false;
    }
    async Task ForgetSeasonCleanupAsync(Task cleanup)
    {
        try{await cleanup.ConfigureAwait(false);}catch(Exception ex){App.Log(ex);}
        if(_seasonClosed||Dispatcher.HasShutdownStarted)return;
        await Dispatcher.InvokeAsync(()=>{
            if(ReferenceEquals(_seasonCleanup,cleanup))_seasonCleanup=null;
            RefreshSeasonRow();
        });
    }
    Task StopSeasonPlayback()
    {
        if(_seasonCleanup is {IsCompleted:false} pending)return pending;
        return _seasonCleanup=StopNativeSeasonAsync();
    }
    async Task StopNativeSeasonAsync()
    {
        var session=_nativeSeason;_nativeSeason=null;
        if(_views.TryGetValue(View.Season,out var page)){
            var paper=WelcomePart<SeasonEnvelope>(page,"Envelope");
            if(paper.IsMouseCaptured)paper.ReleaseMouseCapture();
            paper.CancelMotion();
            var img=WelcomePart<Image>(page,"SeasonVideoFrame");
            img.Source=null;
        }
        if(session==null)return;
        lock(session.Gate){
            session.Stopped=true;
            session.Pending?.Dispose();session.Pending=null;
            session.Render?.Abort();session.Render=null;
            session.Cancellation.Cancel();
        }
        try{if(session.Worker!=null)await session.Worker.ConfigureAwait(false);}
        finally{
            session.Cancellation.Dispose();
            session.Worker=null;
        }
    }
    void StopSeasonOnClose()
    {
        _seasonClosed=true;
        // Worker never awaits the UI, so closing the window can safely drain it.
        var stop=StopSeasonPlayback();
        try{Task.WhenAll(stop,_seasonCleanup??Task.CompletedTask).GetAwaiter().GetResult();}
        catch(Exception ex){App.Log(ex);}
    }
}
