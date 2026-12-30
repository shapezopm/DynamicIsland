using System.Windows;
using System.IO;
using System.Text.Json;
using System.Windows.Automation;
using System.Windows.Media;

namespace DynamicIsland;

// Original, compact centerline pen lettering. These are our own Bézier strokes rather than a font outline,
// raster mask, imported glyphs, or a recreation of Apple's proprietary greeting artwork.
public sealed class WelcomeHandwriting : FrameworkElement
{
    internal static readonly string[] Words = ["Привет", "Hello", "Bonjour", "Hola", "Ciao", "Hallo", "こんにちは"];
    sealed record Letter(double Advance, string[] Paths);
    sealed record Stroke(Point[] Points, double[] Along, double Length, StreamGeometry Full);
    sealed record Word(Stroke[] Strokes, Rect Bounds, double Distance);

    // Every M begins a separate pen stroke. Coordinates have a shared 46-unit baseline.
    static Letter L(double a, params string[] p) => new(a,p);
    static readonly Letter H=L(29,
        "M 3,16 C 9,7 18,5 16,13 C 13,24 10,34 8,45",
        "M 29,7 C 24,19 21,35 22,43 C 23,48 29,42 33,38",
        "M 2,29 C 11,26 22,26 30,29");
    static readonly Letter e=L(17,"M 0,39 C 5,39 13,35 13,30 C 13,25 5,27 2,34 C -3,43 5,49 11,46 C 15,45 18,41 20,38");
    static readonly Letter l=L(13,"M 0,39 C 9,30 18,12 13,8 C 8,4 3,20 2,35 C 1,43 4,48 9,45 C 13,43 15,40 17,37");
    static readonly Letter o=L(19,"M 0,39 C -1,32 4,26 10,26 C 18,26 19,36 14,43 C 9,50 0,47 0,39","M 16,32 C 19,33 22,29 24,28");
    static readonly Letter a=L(20,"M 15,29 C 9,24 3,29 1,36 C -2,44 3,49 8,45 C 14,41 15,34 17,27 C 15,36 12,45 17,46 C 20,46 23,41 25,38");
    static readonly Letter n=L(19,"M 0,39 C 4,36 6,32 8,26 C 5,36 2,42 3,46 C 8,35 15,25 19,28 C 24,33 13,42 17,46 C 20,47 24,40 26,38");
    static readonly Letter j=L(12,"M 0,39 C 5,34 8,29 9,27 C 6,38 1,62 -8,62 C -15,61 -7,51 6,46 C 12,43 15,40 18,36","M 10,19 L 10.2,19.1");
    static readonly Letter u=L(19,"M 0,38 C 4,34 7,28 8,27 C 5,36 2,46 7,46 C 12,46 15,39 19,27 C 17,35 12,46 17,46 C 21,46 24,41 26,37");
    static readonly Letter r=L(16,"M 0,39 C 4,34 7,28 9,27 C 5,34 11,35 14,30 C 10,35 8,43 12,46 C 16,47 20,41 23,38");
    static readonly Letter i=L(10,"M 0,39 C 4,34 6,29 8,27 C 6,34 2,45 7,46 C 10,47 14,41 16,38","M 9,19 L 9.2,19.1");
    static readonly Letter B=L(32,"M 3,16 C 9,5 18,5 19,8 C 20,15 11,34 8,46",
        "M 7,13 C 19,4 37,9 29,20 C 26,25 18,27 12,27 C 25,24 34,29 28,39 C 23,47 13,48 8,46");
    static readonly Letter C=L(31,"M 30,15 C 34,6 19,3 11,13 C 0,24 -2,41 10,46 C 18,50 28,42 32,36");
    static readonly Letter Pru=L(32,
        "M 1,19 C 8,10 10,7 15,9 C 17,11 11,26 8,45",
        "M 9,12 C 18,9 25,8 32,10",
        "M 29,10 C 27,23 22,34 23,43 C 24,48 29,44 34,39");
    static readonly Letter rru=L(21,"M 0,39 C 3,35 6,30 7,25 C 3,40 1,52 -1,58 C 4,43 11,27 17,27 C 24,28 19,41 14,45 C 11,48 7,46 6,42","M 14,45 C 18,45 21,41 23,36");
    static readonly Letter iru=L(20,"M 0,38 C 4,34 7,28 8,27 C 5,34 2,46 7,47 C 12,48 17,37 20,27 C 18,36 13,46 18,46 C 20,46 22,44 24,41");
    static readonly Letter vru=L(21,"M 0,45 C 7,38 21,13 15,9 C 9,5 3,26 3,37 C 3,47 12,50 18,40 C 24,30 14,25 4,36","M 16,43 Q 19,42 21,39");
    static readonly Letter tru=L(26,"M 0,39 C 4,34 7,29 8,27 C 6,35 4,42 4,46 C 8,37 13,28 17,28 C 21,30 15,40 14,46 C 19,35 24,28 28,30 C 32,33 23,44 27,46 C 31,48 36,40 38,37");

    // Original hiragana centerlines for the greeting only; Japanese is not a selectable UI locale.
    static readonly Letter Ko=L(25,"M 7,12 C 14,10 23,10 26,13 C 23,15 20,16 17,17","M 8,30 C 2,36 7,44 25,42");
    static readonly Letter N=L(26,"M 13,8 C 10,20 4,33 3,42 C 9,32 17,24 18,32 C 18,39 23,44 32,30");
    static readonly Letter Ni=L(26,"M 9,7 C 6,18 3,31 6,44 C 8,40 10,37 12,33","M 15,14 C 20,11 26,10 31,13","M 17,31 C 13,36 18,43 32,41");
    static readonly Letter Chi=L(27,"M 4,16 C 13,16 25,14 32,11","M 16,5 C 13,14 11,22 8,29 C 14,23 27,23 29,31 C 32,42 18,47 10,43");
    static readonly Letter Ha=L(29,"M 8,8 C 5,22 3,38 7,43 C 10,39 12,35 14,31","M 16,17 C 23,15 29,14 35,12","M 26,7 C 23,25 25,41 17,43 C 6,45 12,35 21,35 C 29,35 34,40 36,43");
    static readonly Word[] Art =
    [
        Build(Pru,rru,iru,vru,e,tru), Build(H,e,l,l,o), Build(B,o,n,j,o,u,r),
        Build(H,o,l,a), Build(C,i,a,o), Build(H,a,l,l,o), Build(Ko,N,Ni,Chi,Ha)
    ];

    static Word Build(params Letter[] letters)
    {
        var items=new List<Stroke>();
        double x=0, total=0;
        var bounds=Rect.Empty;
        foreach (var letter in letters)
        {
            foreach (string path in letter.Paths)
            {
                var flattened=Geometry.Parse(path).GetFlattenedPathGeometry(.12,ToleranceType.Absolute);
                foreach(var figure in flattened.Figures)
                {
                    Point Offset(Point p) => new(p.X+x+(46-p.Y)*.13,p.Y);
                    var pts=new List<Point>{Offset(figure.StartPoint)};
                    foreach(var segment in figure.Segments)
                    {
                        if(segment is PolyLineSegment line) pts.AddRange(line.Points.Select(Offset));
                        else if(segment is LineSegment single) pts.Add(Offset(single.Point));
                    }
                    if(pts.Count<2)continue;
                    var lengths=new double[pts.Count];
                    for(int i=0;i<pts.Count;i++)
                    {
                        bounds.Union(pts[i]);
                        if(i>0)lengths[i]=lengths[i-1]+(pts[i]-pts[i-1]).Length;
                    }
                    double length=lengths[^1];
                    if(length<.1)continue;
                    var full=new StreamGeometry();
                    using(var drawing=full.Open())
                    {
                        drawing.BeginFigure(pts[0],false,false);
                        drawing.PolyLineTo(pts.GetRange(1,pts.Count-1),true,true);
                    }
                    full.Freeze();
                    items.Add(new Stroke(pts.ToArray(),lengths,length,full));
                    total+=length+2.6; // a brief natural pen lift, not a simultaneous reveal of disconnected strokes
                }
            }
            x+=letter.Advance+1;
        }
        return new Word(items.ToArray(),bounds,total);
    }

    static readonly Pen Ink=MakePen();
    static Pen MakePen()
    {
        var p=new Pen(new SolidColorBrush(Color.FromArgb(255,244,246,249)),2.55)
        { StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round, LineJoin=PenLineJoin.Round };
        p.Freeze(); return p;
    }

    readonly FrameLoop _loop;
    bool _requested, _singleWord, _introSequence;
    int _chooserTarget=-1;
    double _chooserFadeStart, _chooserDrawingElapsed;
    int _introCursor, _introRevision;
    static readonly int[] IntroWords=[1,0,6];
    double _elapsed, _fade=1, _drawSeconds;
    int _index;
    GeometryGroup? _seasonHello;
    Pen? _seasonPen;
    double _seasonVerticalOffset;
    bool _seasonPause;
    internal void ShowSeasonHello(double offset=0)
    {
        Stop();Select(1);Progress=1;
        try{
            using var stream=typeof(WelcomeHandwriting).Assembly.GetManifestResourceStream("Season2027.Hello.json") ?? throw new FileNotFoundException("Season greeting geometry");
            using var doc=JsonDocument.Parse(stream);
            var group=new GeometryGroup();
            foreach(var item in doc.RootElement.GetProperty("geometry").EnumerateArray())
                group.Children.Add(Geometry.Parse(item.GetString()!));
            group.Freeze();
            var color=(Color)ColorConverter.ConvertFromString(doc.RootElement.GetProperty("stroke").GetString()!)!;
            var pen=new Pen(new SolidColorBrush(color),doc.RootElement.GetProperty("strokeWidth").GetDouble())
                {StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
            pen.Freeze();
            _seasonHello=group;_seasonPen=pen;_seasonVerticalOffset=offset;
        }catch(Exception ex){App.Log(ex);}
        InvalidateVisual();
    }
    internal void StartSeasonIntro()
    {
        ShowSeasonHello(6.5);_seasonPause=true;_requested=true;
        if(!SystemParameters.ClientAreaAnimation){_seasonPause=false;CompleteIntro();}
        else RunVisible();
    }
    public WelcomeHandwriting()
    {
        _loop=new FrameLoop(Advance);
        IsVisibleChanged+=(_,_)=> { if (IsVisible && _requested) RunVisible(); else _loop.Stop(); };
        Unloaded+=(_,_)=>Stop();
        Select(0);
        Progress=1;
    }
    public event EventHandler? WordChanged;
    public event EventHandler? IntroCompleted;
    internal int WordIndex => _index;
    internal double Progress {get;private set;}
    internal bool Running => _loop.Running;

    void Select(int index)
    {
        _seasonHello=null;_seasonPen=null;
        _index=(index+Words.Length)%Words.Length;
        _elapsed=0; _fade=1; Progress=0;
        _drawSeconds=Math.Clamp(Art[_index].Distance/160,1.30,1.95);
        AutomationProperties.SetName(this,Words[_index]);
        WordChanged?.Invoke(this,EventArgs.Empty);
        InvalidateVisual();
    }

    internal void Start(int index)
    {
        _singleWord=false; _introSequence=false;
        if(_requested)return;
        _requested=true;
        Select(index);
        RunVisible();
    }
    internal void StartIntro()
    {
        Stop(); _introSequence=true; _singleWord=false; _introCursor=0; _requested=true;
        Select(IntroWords[0]); RunVisible();
    }
    internal void ShowGreeting(int index,bool animate)
    {
        Stop(); _singleWord=true; _introSequence=false; _requested=true; Select(index);
        if (!animate || !SystemParameters.ClientAreaAnimation) { _requested=false; Progress=1; InvalidateVisual(); }
        else RunVisible();
    }
    // Retain the existing seasonal vector when the chooser selects English.
    // On a genuine language change, finish the handoff using the same element;
    // quick wheel motion replaces the pending target instead of queuing transitions.
    internal void ChangeGreeting(int index,bool animate)
    {
        if(!animate || !SystemParameters.ClientAreaAnimation)
        {
            if(index!=_index || _requested || Progress<1)ShowGreeting(index,false);
            return;
        }
        if(_chooserTarget==index || (_chooserTarget<0 && index==_index))return;
        if(_chooserTarget>=0)
        {
            if(index==_index)
            {
                // Still on the old word: cancel the transient wheel choice without
                // throwing away its completed seasonal vector or restarting its stroke.
                _chooserTarget=-1;_elapsed=_chooserDrawingElapsed;_fade=1;
                if(Progress>=1){_requested=false;_loop.Stop();}
                InvalidateVisual();return;
            }
            _chooserTarget=index;return;
        }
        ++_introRevision;_seasonPause=false;_introSequence=false;_singleWord=true;_requested=true;
        _chooserFadeStart=_fade;_chooserDrawingElapsed=_elapsed;
        _chooserTarget=index;_elapsed=0;
        RunVisible();
    }
    void RunVisible()
    {
        if(!SystemParameters.ClientAreaAnimation)
        {
            _loop.Stop(); _fade=1; Progress=1; InvalidateVisual(); return;
        }
        if(IsVisible && _requested)_loop.Start();
    }
    internal void NextWord()
    {
        Select(_index+1);
        RunVisible();
    }
    internal void Stop()
    {
        ++_introRevision;
        _seasonPause=false; _chooserTarget=-1;
        _requested=false; _introSequence=false; _singleWord=false; _loop.Stop(); _elapsed=0; _fade=1; Progress=1;
        InvalidateVisual();
    }

    // Deterministic capture/test seam only; normal UI uses the real composition frame loop.
    internal void ShowWordForProbe(int index,double progress)
    {
        Stop(); Select(index); Progress=Math.Clamp(progress,0,1); InvalidateVisual();
    }

    void CompleteIntro()
    {
        _requested=false; _introSequence=false; _fade=1; InvalidateVisual();
        int revision=_introRevision;
        _=Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
        {
            if(revision==_introRevision) IntroCompleted?.Invoke(this,EventArgs.Empty);
        });
    }

    bool Advance(double dt)
    {
        if(!_requested || !IsVisible)return false;
        if(_chooserTarget>=0)
        {
            _elapsed+=dt;
            _fade=_chooserFadeStart*(1-Math.Clamp(_elapsed/.16,0,1));
            if(_elapsed>=.16 || !SystemParameters.ClientAreaAnimation)
            {
                int next=_chooserTarget;_chooserTarget=-1;
                Select(next);
                if(!SystemParameters.ClientAreaAnimation){Progress=1;_requested=false;InvalidateVisual();return false;}
            }
            InvalidateVisual();return true;
        }
        if(_seasonPause)
        {
            _elapsed+=dt;
            if(_elapsed<1.15)return true;
            _seasonPause=false;CompleteIntro();return false;
        }
        if(!SystemParameters.ClientAreaAnimation)
        {
            Progress=1; _fade=1; InvalidateVisual();
            if(_introSequence)CompleteIntro();
            return false;
        }
        double lastProgress=Progress,lastFade=_fade;
        _elapsed+=dt;
        const double pause=1.05, vanish=.32;
        // Variable pen velocity without a spatial wipe. Every word proceeds along its own stroke arc lengths.
        double time=Math.Clamp(_elapsed/_drawSeconds,0,1);
        Progress=time*time*(3-2*time);
        if(_singleWord)
        {
            _fade=1;
            if(lastProgress!=Progress)InvalidateVisual();
            if(time>=1) { _requested=false; return false; }
            return true;
        }
        // Keep the third word on screen so the same ink object visibly slides left at the phase transition.
        if(_introSequence && _introCursor==IntroWords.Length-1 && _elapsed>=_drawSeconds+pause)
        {
            CompleteIntro();
            return false;
        }
        _fade=1-Math.Clamp((_elapsed-_drawSeconds-pause)/vanish,0,1);
        if(_fade<=0)
        {
            if(_introSequence) Select(IntroWords[++_introCursor]); else Select(_index+1);
        }
        else if(lastProgress!=Progress || lastFade!=_fade)InvalidateVisual();
        return true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if(ActualWidth<=0 || ActualHeight<=0 || Progress<=0 || _fade<=0)return;
        if(_seasonHello!=null && _seasonPen!=null)
        {
            dc.PushOpacity(_fade);
            const double seasonScale=346d/800;
            dc.PushTransform(new TranslateTransform((ActualWidth-800*seasonScale)/2,(ActualHeight-450*seasonScale)/2+_seasonVerticalOffset));
            dc.PushTransform(new ScaleTransform(seasonScale,seasonScale));
            dc.DrawGeometry(null,_seasonPen,_seasonHello);
            dc.Pop();dc.Pop();dc.Pop();return;
        }
        var word=Art[_index];
        var b=word.Bounds;
        double scale=Math.Min((ActualWidth-12)/(b.Width+5),(ActualHeight-7)/(b.Height+5));
        if(scale<=0)return;
        // Shared stable baseline; all words are centered in the same fixed-size native slot.
        dc.PushOpacity(_fade);
        dc.PushTransform(new TranslateTransform((ActualWidth-scale*b.Width)/2-scale*b.X,(ActualHeight-scale*b.Height)/2-scale*b.Y));
        dc.PushTransform(new ScaleTransform(scale,scale));
        double remaining=word.Distance*Progress;
        foreach(var stroke in word.Strokes)
        {
            if(remaining<=0)break;
            if(remaining>=stroke.Length)
            {
                dc.DrawGeometry(null,Ink,stroke.Full);
                remaining-=stroke.Length+2.6; continue;
            }
            double length=remaining;
            var g=new StreamGeometry();
            using(var ctx=g.Open())
            {
                ctx.BeginFigure(stroke.Points[0],false,false);
                for(int i=1;i<stroke.Points.Length;i++)
                {
                    if(stroke.Along[i]<=length)ctx.LineTo(stroke.Points[i],true,true);
                    else
                    {
                        double span=stroke.Along[i]-stroke.Along[i-1];
                        if(span>0)
                        {
                            double fraction=(length-stroke.Along[i-1])/span;
                            ctx.LineTo(stroke.Points[i-1]+(stroke.Points[i]-stroke.Points[i-1])*Math.Clamp(fraction,0,1),true,true);
                        }
                        break;
                    }
                }
            }
            g.Freeze(); dc.DrawGeometry(null,Ink,g);
            remaining-=stroke.Length+2.6;
        }
        dc.Pop();dc.Pop();dc.Pop();
    }
}
