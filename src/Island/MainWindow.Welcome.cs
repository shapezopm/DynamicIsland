using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DynamicIsland;

public partial class MainWindow
{
    static readonly string[] HelloWords = WelcomeHandwriting.Words;
    bool _guidePending;
    int _guideStep, _helloIndex;
    long _nextWelcomeClick;
    static T WelcomePart<T>(FrameworkElement page, string name) where T : FrameworkElement => (T)page.FindName(name);
    bool WelcomeBlocked => _exiting || _hiddenByFullscreen || _sentAway || _pickingArea ||
        _doNotDisturb == true || Settings.GameMode || _discord.InCall || _obs.Capturing || _countdown.IsActive ||
        _ringing || _showingUpdateFinish || _transientView != null || _draggingOut || _forcedView != null ||
        _hwnd != IntPtr.Zero && Native.TryGetForegroundFullscreen(_hwnd, out _, out _);

    void PollWelcomeQueue()
    {
        if(_seasonAutoPending || !_guidePending || _panel!=Panel.None || _morphing || _dragOver || _pressed || _grab!=Grab.None || _pickingFiles || (_rehearsal ? _exiting || _hiddenByFullscreen || _ringing : WelcomeBlocked))return;
        _guidePending=false; _guideSuspended=false; _guideStep=0; ShowPanel(Panel.Welcome);
    }
    void ChangeWelcomeFace(View previous, View target)
    {
        if(previous==View.Welcome)
        {
            // A forced view can temporarily take over while the panel still belongs to the guide.
            _guideSuspended=_panel==Panel.Welcome && !_exiting;
            StopWelcomeEffects();
        }
        if(target!=View.Welcome)return;
        BeginGuide(_views[target]);
        if(_guideStep!=0)_seasonHandoff=false; // resumed draft must not inject the first-run greeting later
        RefreshLanguageFace(_views[target],true,false);
    }
    void StopWelcomeEffects()
    {
        if(!_views.TryGetValue(View.Welcome,out var page))return;
        StopGuide();++_welcomeMotionRevision;_welcomeVisualStep=-1;_chooserSliding=false;
        WelcomePart<WelcomeHandwriting>(page,"HelloInk").Stop();
    }
    string _pendingWelcomeLanguage="en";
    bool _syncingLanguage, _chooserSliding;
    int _welcomeVisualStep=-1, _welcomeMotionRevision;
    string _drawnChooserLanguage="";
    static int LocaleWheelValue(string code) => WelcomeLanguages.Index(code);
    static string LocaleWheelCode(int value) => WelcomeLanguages.All[value].Tag;
    static int GreetingWord(string code) => Array.IndexOf(HelloWords,WelcomeLanguages.Map[code].Strings["welcome.hello"]);

    void RefreshLanguageFace(FrameworkElement page, bool setup, bool animate)
    {
        bool intro=_guideStep==0, language=_guideStep==1;
        PrepareGuidePage(page);
        var ink=WelcomePart<WelcomeHandwriting>(page,"HelloInk");
        var drum=WelcomePart<FrameworkElement>(page,"LanguageFace");
        if(_welcomeVisualStep!=_guideStep)
        {
            int old=_welcomeVisualStep; _welcomeVisualStep=_guideStep;
            int revision=++_welcomeMotionRevision; _chooserSliding=false;
            if(intro)
            {
                drum.Visibility=Visibility.Collapsed;
                drum.Opacity=0;
                Part<Viewbox>("OtherHello").SetVisible(false);
                SetGreetingPose(ink,0,1,old==1);
                _drawnChooserLanguage="";
                if(_seasonHandoff){_seasonHandoff=false;_seasonHandoffSwitch=true;ink.StartSeasonIntro();} else if(_introBack)ink.ShowGreeting(1,false); else if(SystemParameters.ClientAreaAnimation) ink.StartIntro();
                else { ink.ShowGreeting(1,false); AdvanceIntro(false); }
            }
            else if(language)
            {
                ink.Stop(); // Finish the current stroke before sliding the same object left.
                drum.Visibility=Visibility.Visible;
                RevealLanguageDrum(drum,old==0);
                if(old==0 && SystemParameters.ClientAreaAnimation)
                {
                    _chooserSliding=true;
                    SetGreetingPose(ink,-78,.62,true,()=> {
                        if(_view==View.Welcome && _guideStep==1 && revision==_welcomeMotionRevision)
                        {
                            _chooserSliding=false;
                            DrawChooserGreeting(ink,true);
                        }
                    });
                }
                else { SetGreetingPose(ink,-78,.62,false); DrawChooserGreeting(ink,false); }
            }
            else
            {
                ink.Stop();
                drum.Visibility=Visibility.Collapsed;
                drum.Opacity=0;
            }
        }
        else if(language && !_chooserSliding && _drawnChooserLanguage!=_pendingWelcomeLanguage)
        {
            ++_welcomeMotionRevision; DrawChooserGreeting(ink,true);
        }
    }

    void FadeWelcomeElement(FrameworkElement element,double target,int milliseconds)
    {
        if ((double)element.GetAnimationBaseValue(OpacityProperty)==target)return;
        double from=element.Opacity; element.BeginAnimation(OpacityProperty,null); element.Opacity=target;
        if(SystemParameters.ClientAreaAnimation && element.IsVisible)
            element.BeginAnimation(OpacityProperty,new DoubleAnimation(from,target,TimeSpan.FromMilliseconds(milliseconds))
                { EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop });
    }
    void DrawChooserGreeting(WelcomeHandwriting ink,bool animate)
    {
        _drawnChooserLanguage=_pendingWelcomeLanguage;
        int word=GreetingWord(_pendingWelcomeLanguage);
        bool drawn=word>=0;
        bool wasDrawn=ink.Visibility==Visibility.Visible;
        ink.SetVisible(drawn);
        var native=Part<Viewbox>("OtherHello");
        native.SetVisible(!drawn);
        Part<TextBlock>("NativeGreeting").Text=Tr("hello");
        if(drawn)
        {
            if(!wasDrawn)ink.ShowGreeting(word,animate);
            else ink.ChangeGreeting(word,animate);
        }
        else if(animate && SystemParameters.ClientAreaAnimation)
            native.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(180))
                {EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
    }
    void SetGreetingPose(WelcomeHandwriting ink,double offset,double size,bool animate,Action? finished=null)
    {
        var old=ink.RenderTransform as TransformGroup;
        double fromSize=old?.Children[0] is ScaleTransform previousScale ? previousScale.ScaleX : 1;
        double fromX=old?.Children[1] is TranslateTransform previousShift ? previousShift.X : 0;
        var scale=new ScaleTransform(size,size); var shift=new TranslateTransform(offset,0);
        ink.RenderTransform=new TransformGroup { Children={ scale,shift } };
        if(!animate || !SystemParameters.ClientAreaAnimation) { finished?.Invoke(); return; }
        var time=TimeSpan.FromMilliseconds(590);
        DoubleAnimation Move(double from,double to)=>new(from,to,time)
            { EasingFunction=new QuarticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,Move(fromSize,size));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty,Move(fromSize,size));
        var slide=Move(fromX,offset); slide.Completed+=(_,_)=>finished?.Invoke();
        shift.BeginAnimation(TranslateTransform.XProperty,slide);
    }
    void RevealLanguageDrum(FrameworkElement drum,bool animate)
    {
        var shift=new TranslateTransform(); drum.RenderTransform=shift;
        drum.BeginAnimation(OpacityProperty,null);drum.Opacity=1;
        if(!animate || !SystemParameters.ClientAreaAnimation)return;
        var fade=new DoubleAnimationUsingKeyFrames { FillBehavior=FillBehavior.Stop };
        fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.Zero)));
        fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(150))));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(510)),new QuadraticEase{EasingMode=EasingMode.EaseOut}));
        var move=new DoubleAnimationUsingKeyFrames { FillBehavior=FillBehavior.Stop };
        move.KeyFrames.Add(new DiscreteDoubleKeyFrame(26,KeyTime.FromTimeSpan(TimeSpan.Zero)));
        move.KeyFrames.Add(new DiscreteDoubleKeyFrame(26,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(100))));
        move.KeyFrames.Add(new EasingDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(530)),new CubicEase{EasingMode=EasingMode.EaseOut}));
        drum.BeginAnimation(OpacityProperty,fade); shift.BeginAnimation(TranslateTransform.XProperty,move);
    }
    void AdvanceIntro(bool animate)
    {
        if(_view!=View.Welcome || _guideStep!=0)return;
        _guideStep=1;
        if(!animate)_welcomeVisualStep=-1;
        RefreshLanguageFace(_views[View.Welcome],true,false);
    }
    void HelloInk_IntroCompleted(object? sender,EventArgs e) => AdvanceIntro(true);
    void HelloInk_WordChanged(object? sender,EventArgs e)
    {
        if (sender is not WelcomeHandwriting ink || !_views.TryGetValue(View.Welcome,out var page)) return;
        _helloIndex=ink.WordIndex;
        WelcomePart<TextBlock>(page,"HelloWord").Text=HelloWords[_helloIndex];
    }

    void LanguageWheel_SelectionChanged(object? sender,EventArgs e)
    {
        if(_syncingLanguage || sender is not ClockWheel wheel || _view!=View.Welcome || _guideStep!=1 || (uint)wheel.Value>=(uint)_matching.Length)return;
        _plan.Auto=false;_pendingWelcomeLanguage=_matching[wheel.Value].Tag;
        RefreshLanguageFace(_views[_view],true,true);
    }
    void NextWelcome_Click(object sender,RoutedEventArgs e)
    {
        e.Handled=true;
        if (_peeking || _view!=View.Welcome || Environment.TickCount64 < _nextWelcomeClick) return;
        _nextWelcomeClick=Environment.TickCount64+350;
        if(_guideStep==0) { AdvanceIntro(true); return; }
        ConfirmStage();
    }
    void WelcomeBack_Click(object sender,RoutedEventArgs e) { e.Handled=true; BackOrSkipWelcome(); }
    void BackOrSkipWelcome()
    {
        if(_guideStep==0 || _view!=View.Welcome)return;
        if(_peeking){Peek(false);return;}
        if(_guideStep==1){_introBack=true;_pendingWelcomeLanguage=_saved.Language;}
        --_guideStep; RefreshLanguageFace(_views[_view],true,false);
        SaveStage();
    }
}
