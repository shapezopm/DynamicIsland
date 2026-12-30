using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace DynamicIsland;

public sealed class SeasonEnvelope : FrameworkElement
{
    static readonly DependencyProperty PhaseProperty=DependencyProperty.Register("Phase",typeof(double),typeof(SeasonEnvelope),
        new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
    // Frozen palette shared by the transient notification and the playable card.
    // The animation only changes the clipping geometry, never WPF gradients.
    static T Frozen<T>(T value) where T:Freezable { value.Freeze(); return value; }
    static readonly Brush Gold=Frozen(new SolidColorBrush(Color.FromRgb(255,221,147)));
    static readonly Brush Cream=Frozen(new SolidColorBrush(Color.FromRgb(255,247,217)));
    static readonly Brush Pine=Frozen(new SolidColorBrush(Color.FromRgb(8,62,41)));
    static readonly Brush Red=Frozen(new SolidColorBrush(Color.FromRgb(152,29,17)));
    static readonly Brush Paper=Frozen(new LinearGradientBrush(Color.FromRgb(255,249,221),Color.FromRgb(229,199,144),65));
    static readonly Brush FoldShadow=Frozen(new LinearGradientBrush(Color.FromArgb(155,0,0,0),Colors.Transparent,90));
    static readonly Brush CreaseInk=Frozen(new SolidColorBrush(Color.FromArgb(120,4,16,6)));
    static readonly Brush SealShadow=Frozen(new SolidColorBrush(Color.FromArgb(110,0,0,0)));
    static readonly Brush Seal=Frozen(new LinearGradientBrush(Colors.OrangeRed,Colors.DarkRed,65));
    static readonly Brush Hint=Frozen(new SolidColorBrush(Color.FromArgb(190,3,33,23)));
    static readonly Pen PaperRim=Frozen(new Pen(Gold,2));
    static readonly Pen PaperLine=Frozen(new Pen(Red,.8));
    static readonly Pen Stitch=Frozen(new Pen(Gold,.9){DashStyle=new DashStyle(new double[]{3,4},0)});
    static readonly Pen Crease=Frozen(new Pen(CreaseInk,2.6));
    static readonly Pen SealRim=Frozen(new Pen(Gold,1.3));
    static readonly Pen SealLine=Frozen(new Pen(Gold,.75));
    static readonly Pen Dot=Frozen(new Pen(Gold,.85));
    static readonly Brush[,] FoldSheen=MakeFoldSheen();
    static Brush[,] MakeFoldSheen()
    {
        const int steps=24;
        var brushes=new Brush[4,steps+1];
        for(int flap=0;flap<4;flap++)
            for(int step=0;step<=steps;step++)
                brushes[flap,step]=Frozen(new LinearGradientBrush(
                    Color.FromArgb((byte)(16+80d*step/steps),255,225,164),
                    Color.FromArgb((byte)(flap==0?10:62),0,0,0), (flap+1)*85));
        return brushes;
    }

    // The card announcement and its opened page may briefly share the same
    // pixels. Keep only a weak common cache, and let visible controls own it.
    static WeakReference<BitmapImage>? Artwork;
    BitmapImage? _print;
    BitmapImage Print
    {
        get
        {
            if(_print!=null)return _print;
            if(Artwork?.TryGetTarget(out var cached)==true)return _print=cached;
            var image=new BitmapImage();
            using var stream=Application.GetResourceStream(new Uri("pack://application:,,,/DynamicIsland;component/Assets/Welcome/Envelope.png"))!.Stream;
            image.BeginInit();
            image.StreamSource=stream;
            image.DecodePixelWidth=864;
            image.CacheOption=BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            Artwork=new WeakReference<BitmapImage>(image);
            return _print=image;
        }
    }
    int _motionRevision;
    public SeasonEnvelope()
    {
        IsVisibleChanged+=(_,_)=>{if(!IsVisible)ReleasePaper();};
        Unloaded+=(_,_)=>ReleasePaper();
    }
    void ReleasePaper()
    {
        _print=null;
        ++_motionRevision;
        BeginAnimation(PhaseProperty,null);
        // A hidden notification should not keep its retained drawing alive.
        InvalidateVisual();
    }
    internal void CancelMotion()
    {
        ++_motionRevision;
        double phase=(double)GetValue(PhaseProperty),opacity=Opacity;
        BeginAnimation(PhaseProperty,null);
        BeginAnimation(OpacityProperty,null);
        SetValue(PhaseProperty,phase);
        Opacity=opacity;
        IsHitTestVisible=false;
    }
    readonly Dictionary<(string Text, double Size, Brush Ink, bool Title, bool Hint), FormattedText> _labels=new();
    double _dpi, _width;
    string? _locale;
    System.Globalization.CultureInfo _labelCulture = System.Globalization.CultureInfo.InvariantCulture;
    FlowDirection _labelFlow;
    string _happy="",_fromLove="",_fromCreator="",_tapFive="",_playVideo="",_tapAgain="";
    internal void RefreshLocale() { _labels.Clear(); InvalidateVisual(); }
    internal int Taps { get; private set; }
    internal void Reset()
    {
        ++_motionRevision;Taps=0;BeginAnimation(PhaseProperty,null);BeginAnimation(OpacityProperty,null);
        SetValue(PhaseProperty,0d);Opacity=1;IsHitTestVisible=true;
    }
    internal void Advance(Action play)
    {
        if(Taps>=5)return;
        double from=(double)GetValue(PhaseProperty);
        int target=++Taps, revision=++_motionRevision;
        var motion=new DoubleAnimation(from,target,TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation?
            Math.Min(990, (target==5?590:415)*Math.Sqrt(target-from)):1)){
            EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
        if(target==5)motion.Completed+=(_,_)=>{if(revision==_motionRevision && Taps==5 && IsVisible)play();};
        BeginAnimation(PhaseProperty,motion);
    }
    protected override void OnRender(DrawingContext dc)
    {
        double w=ActualWidth,h=ActualHeight;
        if(!IsVisible||w<1||h<1)return;
        double p=(double)GetValue(PhaseProperty);
        double Step(int i)=>Math.Clamp(p-i,0,1);
        var bounds=new Rect(0,0,w,h);
        dc.PushClip(new RectangleGeometry(bounds));
        dc.DrawRectangle(Brushes.Black,null,bounds);
        dc.PushOpacity(1-.92*Step(4));
        dc.PushTransform(new TranslateTransform(0,-12*Step(4)));
        dc.DrawImage(Print,bounds);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var locale = Settings.UiLanguage;
        if (_locale != locale)
        {
            _labelCulture = IslandLocale.Culture(locale);
            _labelFlow = WelcomeLanguages.Map.TryGetValue(locale, out var entry) && entry.Rtl
                ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            _happy = IslandLocale.Text("settings.seasonHappy", "С Новым годом!", locale);
            _fromLove = IslandLocale.Text("settings.seasonFromLove", "С любовью, от автора", locale);
            _fromCreator = IslandLocale.Text("settings.seasonFromCreator", "От автора", locale);
            _tapFive = IslandLocale.Text("settings.seasonTapFive", "Нажмите 5 раз", locale);
            _playVideo = IslandLocale.Text("settings.seasonPlayVideo", "Смотреть ролик", locale);
            _tapAgain = IslandLocale.Text("settings.seasonTapAgain", "Нажмите ещё", locale);
        }
        if (dpi != _dpi || _width != w || _locale != locale)
        { _labels.Clear(); _dpi = dpi; _width = w; _locale = locale; }
        void Text(string s, double y, double size, Brush ink, bool title = false, bool hint = false)
        {
            var key = (s,size,ink,title,hint);
            if (!_labels.TryGetValue(key, out var text))
            {
                var face = title ? new Typeface("Georgia") :
                    new Typeface(IslandFonts.Text, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
                FormattedText Render(double em) => new(s,_labelCulture,_labelFlow,face,em,ink,dpi);
                text = Render(size);
                double available = Math.Max(1, hint ? Math.Min(w - 12, 128) : w - 42);
                if (text.Width > available)
                    text = Render(Math.Max(8, size * available / text.Width));
                if (text.Width > available)
                {
                    text.MaxTextWidth = available;
                    text.MaxLineCount = 1;
                    text.Trimming = TextTrimming.CharacterEllipsis;
                }
                _labels[key] = text;
            }
            // RTL FormattedText has its drawing origin on the right, not the left.
            double x = (w + (_labelFlow == FlowDirection.RightToLeft ? text.Width : -text.Width)) / 2;
            dc.DrawText(text, new Point(x, y - text.Height / 2));
        }
        dc.DrawRoundedRectangle(Paper,PaperRim,new Rect(12,12,w-24,h-24),22,22);
        dc.DrawRoundedRectangle(null,PaperLine,new Rect(18,18,w-36,h-36),17,17);
        Text("✦   ✧   ✦",h*.20,13,Red);
        Text(_happy,h*.32,26,Pine,true);
        Text("2027",h*.44,18,Red,true);
        dc.PushOpacity(Step(3));
        Text(_fromLove,h*.56,13,Pine,true);
        dc.Pop();
        dc.Pop();dc.Pop();
        Point tl=new(),tr=new(w,0),bl=new(0,h),br=new(w,h),mid=new(w/2,h*.60);
        // A flat wipe toward a fixed hinge: no z/depth projection and no
        // initial swing away from the hinge. Keep everything inside the card.
        void Fold(Point a,Point b,Point hinge,int index)
        {
            double t=Step(index);
            if(t>=1)return;
            double angle=t*Math.PI*.5;
            double share=Math.Cos(angle);
            if(share<=.001)return;
            var arm=mid-hinge;
            Point tip=hinge+arm*share;
            var geo=new StreamGeometry();
            using(var g=geo.Open()){g.BeginFigure(a,true,true);g.LineTo(b,true,false);g.LineTo(tip,true,false);}
            geo.Freeze();
            double foldShade=Math.Sin(angle);
            dc.PushTransform(new TranslateTransform(0,3+arm.Length*.065*foldShade));
            dc.DrawGeometry(FoldShadow,null,geo);dc.Pop();
            var m=new Matrix();
            if(a.Y==b.Y)m.ScaleAt(1,share,hinge.X,hinge.Y);
            else m.ScaleAt(share,1,hinge.X,hinge.Y);
            dc.PushClip(geo);dc.PushTransform(new MatrixTransform(m));dc.DrawImage(Print,bounds);dc.Pop();
            dc.DrawRectangle(FoldSheen[index-1,(int)Math.Round(foldShade*24)],null,bounds);
            dc.Pop();
            void DrawEnd(Point end)
            {
                dc.DrawLine(Crease,tip,end);
                var start=tip+(end-tip)*Math.Min(1,t*1.65);
                dc.DrawLine(Stitch,start,end);
                if(t>0&&t<.60)dc.DrawEllipse(Cream,null,start,2,2);
            }
            DrawEnd(a);DrawEnd(b);
        }
        Fold(tl,bl,new(0,mid.Y),2);
        Fold(tr,br,new(w,mid.Y),3);
        Fold(bl,br,new(mid.X,h),4);
        Fold(tl,tr,new(mid.X,0),1);
        if(p<1.38){
            dc.PushOpacity(1-Math.Clamp((p-1)*3,0,1));
            Text(_fromCreator,h*.19,10,Gold);
            Text(_happy,h*.30,19,Cream,true);
            dc.Pop();
        }
        if(p<1){
            dc.PushOpacity(1-p);
            dc.PushTransform(new RotateTransform(-38*p,mid.X,mid.Y));
            dc.PushTransform(new ScaleTransform(1+.36*p,1+.36*p,mid.X,mid.Y));
            dc.DrawEllipse(SealShadow,null,new(mid.X,mid.Y+4),24,24);
            dc.DrawEllipse(Seal,SealRim,mid,23,23);
            dc.DrawEllipse(null,SealLine,mid,19,19);
            Text("✶",mid.Y,24,Cream);dc.Pop();dc.Pop();dc.Pop();
        }
        if(p<4.8){
            dc.PushOpacity(1-Step(4));
            dc.DrawRoundedRectangle(Hint,null,new Rect(mid.X-70,h*.78-11,140,38),17,17);
            Text(Taps==0?_tapFive:Taps==4?_playVideo:_tapAgain,h*.78,12,Cream,hint:true);
            for(int i=0;i<5;i++)dc.DrawEllipse(i<Taps?Gold:null,Dot,new(mid.X+12*(i-2),h*.78+15),2.3,2.3);
            dc.Pop();
        }
        dc.Pop();
    }
}