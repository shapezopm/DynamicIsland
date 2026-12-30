using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland;

static partial class Settings
{
    internal static bool MidnightShown
    {
        get => ReadSwitch("Midnight2027Shown",false);
        set => Write("Midnight2027Shown",value);
    }
}

public partial class MainWindow
{
    HolidayDecor? _festive;
    DateTime _holidayLast;
    bool _holidayFired,_holidayVisibilityWired;
    // A fullscreen app may hide the home island while a satellite is still
    // visible on another display. Global suspension and local visibility differ.
    bool HolidayAllowed=>IsVisible && WindowState!=WindowState.Minimized && !_sentAway && !_exiting &&
        _view is not (View.SeasonCard or View.Season or View.Welcome) && !Settings.GameMode;
    bool HolidayHomeVisible=>!HideComposition && Root.IsVisible && Root.Opacity>.01 && !_clipRect.IsEmpty;
    bool HolidayVisible=>HolidayAllowed && HolidayHomeVisible;
    bool QuietForSparks => HolidayVisible && !_ringing && !_discord.InCall && !_obs.Capturing &&
        _doNotDisturb!=true && _transientView==null && !_showingUpdateFinish && !_countdown.IsActive &&
        _view is View.Media or View.Idle or View.MediaBig or View.IdleBig or View.Menu or View.Look or View.Settings;

    void TickHoliday(DateTime now)
    {
        var before=_holidayLast;
        _holidayLast=now;
        if(!Settings.Holiday.Enabled && _festive is not { IsActive:true } && _view!=View.Holiday)return;
        SyncHoliday();
        var midnight=new DateTime(2027,1,1);
        // A missed tick after suspend, clock adjustment or startup isn't a celebration.
        if(_holidayFired || before==default || before>=midnight || now<midnight ||
           now-before>TimeSpan.FromSeconds(2.2) || !Settings.Holiday.Enabled || !Settings.Holiday.Fireworks ||
           !QuietForSparks || !SystemParameters.ClientAreaAnimation || Settings.MidnightShown)return;
        Settings.MidnightShown=true;
        _holidayFired=true;
        _festive?.Burst();
    }
    void RefreshHoliday(){_festive?.LayoutChanged();SyncHoliday();}
    void HolidayScrolled(){
        HolidayPreview.ViewportChanged();
        _festive?.LayoutChanged();
    }
    void SyncHoliday()
    {
        bool master=Settings.Holiday.Enabled, previewPage=_view==View.Holiday;
        bool allowed=(master || previewPage) && HolidayAllowed;
        bool local=allowed && HolidayHomeVisible;
        // A visible choice previews its effect before it is enabled. Keep the
        // same hide/minimize policy even if no live decor has ever existed.
        if(!_holidayVisibilityWired && (master || previewPage)){
            _holidayVisibilityWired=true;
            Root.IsVisibleChanged+=(_,_)=>SyncHoliday();
            StateChanged+=(_,_)=>SyncHoliday();
        }
        HolidayPreview.UpdatePolicy(previewPage && local && !Settings.Economy && SystemParameters.ClientAreaAnimation);
        if(!master || !allowed || (!local && _screens.Count==0)){_festive?.Suspend();return;}
        _festive??=new HolidayDecor(this);
        _festive.Sync(local);
    }

    sealed class HolidayDecor
    {
        readonly MainWindow host;
        readonly FrameLoop loop;
        readonly List<WinterSurface> active=[];
        WinterSurface? main,clock,bubble,voice;
        double time,beat,burst=-1,elapsed,pressure;
        bool started;
        public bool IsActive=>started;
        public Role Areas {get;private set;}
        public HolidayDecor(MainWindow owner)
        {
            host=owner;
            loop=new FrameLoop(Advance,0,.1);
            owner.Unloaded+=(_,_)=>Suspend();

            owner.Island.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler((_,_)=>LayoutChanged()),true);
        }
        public void Suspend()
        {
            if(!started)return;
            last=null;started=false;burst=-1;Areas=0;
            loop.Stop();elapsed=pressure=0;
            foreach(var surface in active)surface.Suspend();
            active.Clear();
            host.Body.SetHolidayRims(false,null);
        }
        static bool Motion=>SystemParameters.ClientAreaAnimation;
        bool Musical=>Settings.Holiday.Glow==2 && (host._media.IsPlaying || beat>.01);
        bool Pulse=>Settings.Holiday.Lights && (Settings.Holiday.Glow==1 || Musical);
        bool Snow=>Settings.Holiday.Snow && Settings.Holiday.Intensity>0;
        bool Moving=>active.Count>0 && Motion && (Snow || Pulse || burst>=0);
        public void LayoutChanged()=>main?.Dirty();
        public void Burst(){burst=0;Sync(host.HolidayHomeVisible);}

        // All visible islands share the same cadence and audio sample.
        public void Sync(bool local)
        {
            var s=Settings.Holiday;
            if(burst>=0 && (!s.Fireworks || !host.QuietForSparks || !Motion))burst=-1;
            if(s.Glow!=2)beat=0;
            var selected=host.HolidayAreas;
            bool render=s.Tinsel || s.Lights || Snow || burst>=0;
            if(!render || selected==0){Suspend();return;}
            started=true;Areas=0;active.Clear();
            if(local){
                var body=host.Body;
                var central=host.MainWinterArea(selected);
                var side=host.BubbleWinterArea(selected);
                var left=new WinterArea(body.HolidayClock,selected);left.Add(host.ClockRailRoles);
                var call=new WinterArea(body.HolidayVoice,selected);call.Add(Role.Discord);
                Use(ref main,central,host._clipRadius,1,0);
                Use(ref clock,left,left.Box.Height*.5,host.InlineClockRail.Opacity,1);
                Use(ref bubble,side,side.Box.Height*.5,host.BubbleBody.Opacity,2);
                Use(ref voice,call,call.Box.Height*.5,host.DiscordDetachedVoiceContent.Opacity,3);
                SetRims(central,left,side,call);
            }else{
                main?.Suspend();clock?.Suspend();bubble?.Suspend();voice?.Suspend();
                last=null;host.Body.SetHolidayRims(false,null);
            }
            foreach(var remote in host._screens){
                var role=remote.ClockOnly?Role.Clock:remote.Kind;
                if(!remote.Window.IsVisible || (selected&role)==0 || remote.Window.Content is not Border b ||
                    b.ActualWidth<1 || b.ActualHeight<1){remote.Decor?.Suspend();continue;}
                var region=new WinterArea(new Rect(b.RenderSize),selected);
                region.Add(role);
                Use(ref remote.Decor,region,Math.Min(17,b.ActualHeight/2),1,4+(int)role,b);
            }
            if(Moving)loop.Start();else loop.Stop();
        }
        void Use(ref WinterSurface? surface,WinterArea area,double r,double opacity,int seed,Border? remote=null)
        {
            if(area.Shown==0 || opacity<.01 || area.Box.IsEmpty){surface?.Suspend();return;}
            Areas|=area.Shown;
            surface??=new WinterSurface(host,seed,remote);
            surface.Sync(area,r,opacity,time,beat,burst);
            active.Add(surface);
        }

        // Goo renders a single outline for joined bubbles. Only cut out the
        // selected sections, retaining the user's original rim everywhere else.
        WinterArea[]? last;
        void SetRims(WinterArea center,WinterArea left,WinterArea right,WinterArea call)
        {
            if(!Settings.Holiday.Tinsel || Areas==0){
                last=null;host.Body.SetHolidayRims(false,null);return;
            }
            if(center.Full && (left.Box.IsEmpty||left.Full) && (right.Box.IsEmpty||right.Full) &&
                (call.Box.IsEmpty||call.Full)){
                last=null;host.Body.SetHolidayRims(true,null);return;
            }
            if(last!=null && Same(last[0],center)&&Same(last[1],left)&&Same(last[2],right)&&Same(last[3],call))return;
            last??=new WinterArea[4];
            last[0]=center;last[1]=left;last[2]=right;last[3]=call;
            var holes=new GeometryGroup{FillRule=FillRule.Nonzero};
            foreach(var part in last){
                if(!part.First.IsEmpty)holes.Children.Add(new RectangleGeometry(part.First));
                if(!part.Second.IsEmpty)holes.Children.Add(new RectangleGeometry(part.Second));
            }
            if(holes.Children.Count==0){host.Body.SetHolidayRims(false,null);return;}
            var mask=new CombinedGeometry(GeometryCombineMode.Exclude,
                new RectangleGeometry(new Rect(-32,-32,HostWidth+64,720)),holes);
            mask.Freeze();
            host.Body.SetHolidayRims(false,mask);
            static bool Same(WinterArea a,WinterArea b)=>a.First==b.First && a.Second==b.Second;
        }
        double Interval=>Settings.Economy?.085:host._clipRect.Height>80?.046+.042*pressure:.030;
        bool Advance(double dt)
        {
            if(!host.HolidayAllowed || !Settings.Holiday.Enabled){Suspend();return false;}
            elapsed+=dt;
            pressure+=(Math.Clamp((dt-.020)/.018,0,1)-pressure)*Math.Min(1,dt*3);
            // Snow position follows the actual compositor frame clock in
            // normal mode. Lights and sparks retain their previous pacing,
            // and Economy retains its power-saving interval.
            bool effectsFrame=elapsed>=Interval;
            double snowDt=Snow&&!Settings.Economy?dt:0;
            if(!effectsFrame && snowDt<=0)return true;
            double effectsDt=0;
            if(effectsFrame){
                effectsDt=elapsed;elapsed=0;
                time+=effectsDt;
                if(Snow&&Settings.Economy)snowDt=effectsDt;
            }
            bool pulse=effectsFrame&&Pulse;
            if(pulse){
                var eq=host.Eq;
                var target=Settings.Holiday.Glow==2 && host._media.IsPlaying?Math.Clamp((eq.Level(0)+eq.Level(1)+eq.Level(2))/3,0,1):0;
                beat+=(target-beat)*(1-Math.Exp(-effectsDt*8));
            }
            foreach(var surface in active)surface.Advance(snowDt,time,beat,pulse,burst,effectsFrame);
            if(effectsFrame && burst>=0){
                burst+=effectsDt;
                if(burst>2.65 || !host.QuietForSparks){burst=-1;Sync(host.HolidayHomeVisible);}
            }
            return Moving;
        }
    }
}

internal sealed class WinterBorder
{
    static readonly Color[][] Palettes=[
        [Color.FromRgb(9,65,41),Color.FromRgb(22,108,62),Color.FromRgb(73,154,91),Color.FromRgb(154,203,144)],
        [Color.FromRgb(10,66,47),Color.FromRgb(32,112,79),Color.FromRgb(126,182,156),Color.FromRgb(231,249,245)],
        [Color.FromRgb(70,107,149),Color.FromRgb(133,188,216),Color.FromRgb(189,207,252),Colors.White]
    ];
    // Pre-bake the soft falloff once, not as dozens of animated radial brushes per frame.
    static readonly BitmapSource[] Lamps=Enumerable.Range(0,16).Select(i=>{
        byte[] pixels=new byte[32*32*4];
        for(int y=0;y<32;y++)
        for(int x=0;x<32;x++){
            double strength=i/15d;
            double radius=Math.Sqrt(Math.Pow(x-15.5,2)+Math.Pow(y-15.5,2))/16;
            double core=Math.Clamp((.135+.14*strength-radius)*19,0,1);
            double alpha=(core+(1-core)*Math.Max(0,1-radius)*.75*strength)*Math.Min(1,strength*4);
            int k=(y*32+x)*4;
            pixels[k]=(byte)((50+131*core)*alpha);
            pixels[k+1]=(byte)((164+75*core)*alpha);
            pixels[k+2]=pixels[k+3]=(byte)(255*alpha);
        }
        var lamp=BitmapSource.Create(32,32,96,96,PixelFormats.Pbgra32,null,pixels,128);
        lamp.Freeze();return lamp;
    }).ToArray();
    // Each run is centred on its own edge. Growing the vertical runs cannot
    // change the stitch or lamp at the bottom centre, even on a spring reversal.
    const double Pitch=26, StripWidth=192, StripDepth=7;
    readonly record struct Lamp(Point Centre,double Phase,double Weight);
    readonly record struct Bend(Point Point,Vector Tangent,double Start,double End);
    readonly List<Lamp> bulbs=new(96);
    readonly List<Bend> bend=new(20);
    // Keep the four textured corner patches in local coordinates. Changing the
    // length of an edge only moves its corners; it must not rewrite their mesh.
    readonly StreamGeometry[,] patches=new StreamGeometry[4,4];
    readonly MatrixTransform[] corners=[new(),new(),new(),new()];
    readonly MatrixTransform[] sides=[new(),new(),new(),new()];
    double patchRadius=-1,patchReach=-1,patchThickness=-1;
    public WinterBorder(){
        for(int j=0;j<4;j++)for(int k=0;k<4;k++)patches[j,k]=new();
    }
    static readonly Pen[][] Threads=Palettes.Select(colors=>colors.Select((c,i)=>{
        var p=new Pen(new SolidColorBrush(c),i==0?1.25:.84);
        p.Freeze();return p;
    }).ToArray()).ToArray();
    Rect box;
    double thickness,reach,radius=-1,arc;
    static readonly (double dx,double length,int tone)[] Needles=Seeds();
    static (double,double,int)[] Seeds(){
        var rng=new Random(1226);
        return Enumerable.Range(0,512).Select(i=>(rng.NextDouble()*2-1,.38+rng.NextDouble()*.62,
            i%11==0?3:i%5==0?2:i%3==0?1:0)).ToArray();
    }

    // One small seamless 2x strip per palette. Only the corners need individual
    // strokes during a resize. The clip still comes from the actual island.
    static readonly ImageBrush?[] strips=new ImageBrush?[3];
    static ImageBrush Strip(int style)
    {
        if(strips[style] is {} ready)return ready;
        var drawing=new DrawingVisual();
        using(var dc=drawing.RenderOpen()){
            for(int i=-8;i<208;i++){
                var needle=Needles[(i+200)%200];
                double x=i*StripWidth/200;
                dc.DrawLine(Threads[style][needle.tone],new Point(x,0),
                    new Point(x+needle.dx*StripDepth,needle.length*StripDepth));
            }
        }
        var image=new RenderTargetBitmap((int)StripWidth*2,(int)StripDepth*2,192,192,PixelFormats.Pbgra32);
        image.Render(drawing);image.Freeze();
        var brush=new ImageBrush(image) { TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,
            Viewport=new Rect(0,0,StripWidth,StripDepth),Stretch=Stretch.Fill };
        brush.Freeze();
        return strips[style]=brush;
    }

    void Corner(double r,double extent)
    {
        if(radius==r && reach==extent)return;
        radius=r;reach=extent;arc=0;bend.Clear();
        if(extent<.01)return;
        var quadrant=Squircle.Of(new Rect(0,0,2*extent,2*extent),r)
            .GetFlattenedPathGeometry(.2,ToleranceType.Absolute).Figures[0];
        Point from=quadrant.StartPoint;
        foreach(var segment in quadrant.Segments){
            if(segment is PolyLineSegment poly){
                foreach(var to in poly.Points){Add(to);if(from.Y>=extent-.001)break;}
            }
            else if(segment is LineSegment line)Add(line.Point);
            if(from.Y>=extent-.001)break;
        }
        void Add(Point to){
            var v=to-from;
            double len=v.Length;
            if(len<.0001)return;
            bend.Add(new Bend(from-new Vector(2*extent,0),v/len,arc,arc+len));
            arc+=len;from=to;
        }
    }

    Point Curve(double distance,double inset)
    {
        foreach(var b in bend){
            if(distance>b.End)continue;
            return b.Point+b.Tangent*(distance-b.Start)+new Vector(-b.Tangent.Y,b.Tangent.X)*inset;
        }
        return new Point(-inset,reach);
    }
    public void Build(Rect bounds,double r,bool tinsel)
    {
        box=bounds;
        thickness=Math.Clamp(2.7+box.Height*.019,3.3,6.6);
        double room=Math.Min(bounds.Width,bounds.Height)/2;
        r=Math.Clamp(r,0,room);
        Corner(r,Squircle.CornerReach(room,r));
        bulbs.Clear();
        if(tinsel){
            if(patchRadius!=r || patchReach!=reach || patchThickness!=thickness){
                BuildCorners();
                patchRadius=r;patchReach=reach;patchThickness=thickness;
            }
            double cx=box.X+box.Width*.5,cy=box.Y+box.Height*.5,scale=thickness/StripDepth;
            sides[0].Matrix=new Matrix(1,0,0,scale,cx,box.Top);
            sides[1].Matrix=new Matrix(-1,0,0,-scale,cx,box.Bottom);
            sides[2].Matrix=new Matrix(0,1,-scale,0,box.Right,cy);
            sides[3].Matrix=new Matrix(0,-1,scale,0,box.Left,cy);
            for(int j=0;j<4;j++){
                double sx=(j&1)==0?1:-1,sy=j<2?1:-1;
                corners[j].Matrix=new Matrix(sx,0,0,sy,sx>0?box.Right:box.Left,sy>0?box.Top:box.Bottom);
            }
        }
        // Keep all four centre anchors. Neighbours are revealed near the bends,
        // never inserted at the join between clockwise and anticlockwise walks.
        double x=box.X+box.Width*.5,y=box.Y+box.Height*.5;
        double inset=thickness*.63;
        double horizontal=box.Width*.5-reach,vertical=box.Height*.5-reach;
        double spanX=horizontal+arc*.5,spanY=vertical+arc*.5;
        AddRun(true,spanX,horizontal);AddRun(false,spanY,vertical);
        void AddRun(bool across,double span,double straight){
            for(int k=0;k*Pitch<span+.01;k++){
                double dist=k*Pitch;
                double weight=k==0?1:Smooth((span-dist)/13);
                if(weight<.015)continue;
                Point corner=dist<=straight?default:across?Curve(dist-straight,inset):Curve(arc-(dist-straight),inset);
                for(int sign=k==0?1:-1;sign<=1;sign+=2){
                    double px=across?dist:box.Width*.5-inset;
                    double py=across?box.Height*.5-inset:dist;
                    if(dist>straight){
                        px=box.Width*.5+corner.X;py=box.Height*.5-corner.Y;
                    }
                    if(across){
                        bulbs.Add(new(new Point(x+sign*px,y-py),sign*k,weight));
                        bulbs.Add(new(new Point(x+sign*px,y+py),-sign*k+5,weight));
                    }else{
                        bulbs.Add(new(new Point(x+px,y+sign*py),sign*k+2.5,weight));
                        bulbs.Add(new(new Point(x-px,y+sign*py),-sign*k+7.5,weight));
                    }
                }
            }
        }
        // A corner highlight fills the gap left by two incomplete runs.
        double Gap(double span){
            var rest=span%Pitch;
            return rest+Pitch*(1-Smooth(rest/13));
        }
        double fill=Smooth((Gap(spanX)+Gap(spanY)-24)/14);
        if(fill>.02 && arc>0){
            var p=Curve(arc*.5,inset);
            bulbs.Add(new(new Point(box.Right+p.X,box.Top+p.Y),1.25,fill));
            bulbs.Add(new(new Point(box.Right+p.X,box.Bottom-p.Y),3.75,fill));
            bulbs.Add(new(new Point(box.Left-p.X,box.Bottom-p.Y),6.25,fill));
            bulbs.Add(new(new Point(box.Left-p.X,box.Top+p.Y),8.75,fill));
        }
        static double Smooth(double v){v=Math.Clamp(v,0,1);return v*v*(3-2*v);}
    }

    void BuildCorners()
    {
        int n=(int)Math.Ceiling(arc/.96);
        // All quadrants share the same sampled curve but keep their own needle
        // pattern; neither colour, density nor the centre stitch is resampled.
        Span<Point> points=n<=224?stackalloc Point[n]:new Point[n];
        Span<Vector> normals=n<=224?stackalloc Vector[n]:new Vector[n];
        for(int i=0;i<n;i++){
            double distance=(i+.5)*arc/n;
            var p=points[i]=Curve(distance,0);
            normals[i]=Curve(distance,1)-p;
        }
        for(int j=0;j<4;j++){
            using var a=patches[j,0].Open();using var b=patches[j,1].Open();
            using var c=patches[j,2].Open();using var d=patches[j,3].Open();
            for(int i=0;i<n;i++){
                var p=points[i];var inward=normals[i];
                var seed=Needles[(j*123+i)%Needles.Length];
                var dir=new Vector(inward.X*seed.length+inward.Y*seed.dx,
                    inward.Y*seed.length-inward.X*seed.dx);
                var ctx=seed.tone switch{0=>a,1=>b,2=>c,_=>d};
                ctx.BeginFigure(p,false,false);
                ctx.LineTo(p+dir*thickness,true,false);
            }
        }
    }
    public void Fibres(DrawingContext dc,int style)
    {
        var strip=Strip(style);
        double h=box.Width*.5-reach,v=box.Height*.5-reach;
        for(int j=0;j<4;j++){
            double half=j<2?h:v;
            if(half>.001){
                dc.PushTransform(sides[j]);
                dc.DrawRectangle(strip,null,new Rect(-half,0,half*2,StripDepth));
                dc.Pop();
            }
        }
        for(int j=0;j<4;j++){
            dc.PushTransform(corners[j]);
            for(int i=0;i<4;i++)dc.DrawGeometry(null,Threads[style][i],patches[j,i]);
            dc.Pop();
        }
    }
    public void Lights(DrawingContext dc,int mode,double time,double beat)
    {
        for(int i=0;i<bulbs.Count;i++){
            int level=LampLevel(mode,i,time,beat);
            if(level>=0)dc.DrawImage(Lamps[level],LampRect(i));
        }
    }
    internal int LampCount=>bulbs.Count;
    internal Rect LampRect(int i){
        var half=thickness*1.32;var p=bulbs[i].Centre;
        return new Rect(p.X-half,p.Y-half,2*half,2*half);
    }
    internal int LampLevel(int mode,int i,double time,double beat)
    {
        var bulb=bulbs[i];
        double value=mode switch{1=>.62+.35*Math.Sin(time*2.7-bulb.Phase*.59),2=>.5+.49*beat,_=>.79};
        return (int)Math.Round(15*value*bulb.Weight);
    }
    internal static BitmapSource LampImage(int level)=>Lamps[level];
}

// Keep each bulb as a retained, rim-sized visual. Repainting an entire border
// for one quantized intensity change dirties the menu and everything beneath it.
internal sealed class WinterLamps : FrameworkElement
{
    sealed class Bulb : DrawingVisual
    {
        // Keep the WPF drawing on its composition channel. Opening the visual
        // again for every brightness step would allocate fresh render commands.
        readonly ImageDrawing sprite=new();
        int level=-1;
        Rect bounds=Rect.Empty;
        public Bulb(){using var dc=RenderOpen();dc.DrawDrawing(sprite);}
        public void Set(int next,Rect box)
        {
            if(next!=level){
                level=next;
                sprite.ImageSource=next<0?null:WinterBorder.LampImage(next);
            }
            if(next>=0 && box!=bounds){bounds=box;sprite.Rect=box;}
        }
    }
    readonly VisualCollection children;
    public WinterLamps()=>children=new(this);
    protected override int VisualChildrenCount=>children.Count;
    protected override Visual GetVisualChild(int index)=>children[index];
    public void Frame(WinterBorder border,int mode,double time,double beat)
    {
        int n=border.LampCount;
        while(children.Count<n)children.Add(new Bulb());
        for(int i=0;i<children.Count;i++){
            var bulb=(Bulb)children[i];
            if(i<n)bulb.Set(border.LampLevel(mode,i,time,beat),border.LampRect(i));
            else bulb.Set(-1,Rect.Empty);
        }
    }
}

// Use real, currently laid-out caption/icon bounds (in Island coordinates), never
// a screen capture, per-pixel mask, or one opaque overlay above the controls.
internal sealed class SnowClearance
{
    // Restrict each flake to controls in its horizontal band. Include the
    // maximum flake radius and the four-pixel feather on either side.
    const double BandHeight=36, Padding=9;
    readonly List<List<Rect>> bands=[];
    int bandCount;
    int Band(double y)=>Math.Clamp((int)((y-box.Top)/BandHeight),0,bandCount-1);
    FrameworkElement? root;
    Rect box;
    long next;
    public void Dirty()=>next=0;
    public void Clear(){root=null;bandCount=0;next=0;}
    public void Sync(FrameworkElement? page,FrameworkElement island,Rect outline)
    {
        if(page==null){if(root!=null)Clear();return;}
        long now=Stopwatch.GetTimestamp();
        if(root==page && now<next)return;
        root=page;box=outline;next=now+Stopwatch.Frequency/3;
        bandCount=Math.Max(1,(int)Math.Ceiling(outline.Height/BandHeight));
        while(bands.Count<bandCount)bands.Add(new());
        for(int i=0;i<bandCount;i++)bands[i].Clear();
        Walk(page);
        void Walk(DependencyObject node){
            if(node is UIElement element && (!element.IsVisible || element.Opacity<.05))return;
            if(node is FrameworkElement f && f is TextBlock or Icon or Image or Toggle or Scrubber or Digits or HolidayPreview){
                if(f.ActualWidth<1 || f.ActualHeight<1)return;
                Rect local=new(f.RenderSize);
                if(f is TextBlock t && t.TextWrapping==TextWrapping.NoWrap){
                    double width=Math.Clamp(t.DesiredSize.Width-t.Margin.Left-t.Margin.Right,1,local.Width);
                    local.X=t.TextAlignment switch{TextAlignment.Right=>local.Width-width,TextAlignment.Center=>(local.Width-width)/2,_=>0};
                    local.Width=width;
                }
                var r=f.TransformToAncestor(island).TransformBounds(local);
                if(r.IntersectsWith(outline)){
                    r.Inflate(2,2);
                    int last=Band(r.Bottom+Padding);
                    for(int i=Band(r.Top-Padding);i<=last;i++)bands[i].Add(r);
                }
                return;
            }
            for(int i=0,n=VisualTreeHelper.GetChildrenCount(node);i<n;i++)Walk(VisualTreeHelper.GetChild(node,i));
        }
    }
    public double Alpha(Point p,double reach)
    {
        if(bandCount==0)return 1;
        double nearest=4;
        foreach(var r in bands[Band(p.Y)]){
            double dy=Math.Max(r.Top-p.Y,p.Y-r.Bottom)-reach;
            if(dy>=nearest)continue;
            double distance=Math.Max(dy,Math.Max(r.Left-p.X,p.X-r.Right)-reach);
            if(distance<=0)return 0;
            nearest=Math.Min(nearest,distance);
        }
        return nearest*.25;
    }
}

internal sealed class SnowDust
{
    struct Particle
    {
        public double X,Y,Depth,Phase;
        public Vector Offset,Velocity;
        public Point Centre;
    }
    readonly Particle[] items;
    int visibleCount;
    static readonly Pen[] flakes=Enumerable.Range(0,32).Select(i=>{
        var pen=new Pen(new SolidColorBrush(Color.FromArgb((byte)(i*8),225,249,255)),.72);
        pen.Freeze();return pen;
    }).ToArray();
    static readonly Pen gold=new(new SolidColorBrush(Color.FromRgb(255,215,124)),1.3);
    static readonly Pen pearl=new(Brushes.LightYellow,1);
    // Four staggered lanes per depth stratum. A prefix of the pool covers the
    // entire pill; enabling more snow never reseeds the particles already shown.
    public SnowDust(int capacity=112,int seed=0)
    {
        items=new Particle[capacity];
        Random random=new(2727+seed);
        ReadOnlySpan<int> order=[0,2,1,3];
        ReadOnlySpan<double> spacing=[.17,.73,.45];
        for(int i=0;i<items.Length;i++){
            int group=i/4, layer=group%3, lane=(order[i%4]+group)%4;
            double offset=(spacing[layer]+group/3*.381966011+.09*(random.NextDouble()-.5))%1;
            double y=(.11+seed*.2360679+lane*.618033989+group/3*.41421356+layer/3d+.06*(random.NextDouble()-.5))%1;
            items[i]=new(){X=(lane+offset)/4,Y=y,Depth=random.NextDouble(),
                Phase=random.NextDouble()*Math.Tau};
        }
    }
    public void Wind(Point at,Vector delta)
    {
        if(delta.Length>16)delta*=16/delta.Length;
        foreach(ref var item in items.AsSpan(0,visibleCount)){
            double near=1-(item.Centre-at).Length/68;
            if(near<=0)continue;
            item.Velocity+=delta*(near*3);
            if(item.Velocity.Length>90)item.Velocity*=90/item.Velocity.Length;
        }
    }
    double Count(Rect box,int density,bool sample)
    {
        double compact=Math.Clamp((100-box.Height)/66,0,1);
        double available=8+box.Width*box.Height/1440+compact*(10+box.Width/16);
        return Math.Min(items.Length,(sample?19:available)*density*.01);
    }
    public void Step(double dt,Rect box,int speed,int weather,bool wind,int density,bool sample=false)
    {
        int count=(int)Math.Ceiling(Count(box,density,sample));
        double compact=Math.Clamp((106-box.Height)/72,0,1);
        double dy=dt*(6+.7*speed)*(1-.55*compact)/Math.Max(box.Height,1);
        double dx=dt*(weather switch{0=>1,1=>4,2=>9,3=>48,_=>6})*(1-.65*compact)/Math.Max(box.Width,1);
        double decay=Math.Exp(-5*dt);
        for(int i=0;i<count;i++){
            ref var item=ref items[i];
            // A quiet shared current in the mini pill; the larger surface has
            // more room for independent falling speeds and lateral drift.
            double depth=item.Depth, drift=.4+depth;
            item.Y=(item.Y+dy*(.44+depth+(.49-depth)*compact*.78))%1;
            item.X=(item.X+dx*(drift+(.88-drift)*compact))%1;
            item.Phase+=dt*(.6+depth)*(1-.32*compact);
            if(wind){
                item.Offset=(item.Offset+item.Velocity*dt)*decay;
                item.Velocity*=decay;
            }else item.Velocity=item.Offset=default;
        }
    }
    public void Paint(DrawingContext dc,Rect box,int type,int density,bool sample=false,SnowClearance? clearance=null)
    {
        double compact=Math.Clamp((106-box.Height)/72,0,1);
        double scale=sample?1.18:Math.Clamp(box.Height/190,.62,1);
        double count=Count(box,density,sample);
        int nextCount=(int)Math.Ceiling(count);
        for(int i=nextCount;i<visibleCount;i++)items[i].Velocity=items[i].Offset=default;
        visibleCount=nextCount;
        for(int i=0;i<count;i++){
            ref var item=ref items[i];
            double x=box.Width*item.X+Math.Sin(item.Phase)*(7-4.9*compact);
            if(x<0)x+=box.Width;else if(x>=box.Width)x-=box.Width;
            var p=item.Centre=new Point(box.X+x,box.Y+item.Y*box.Height)+item.Offset;
            var size=scale*(.64+item.Depth);
            double alpha=Math.Min(1,Math.Min(item.Y,1-item.Y)*9)*Math.Min(1,count-i);
            alpha*=Math.Clamp(Math.Min(x,box.Width-x)/4,0,1);
            if(clearance!=null)alpha*=clearance.Alpha(p,size*2.35);
            int level=(int)(31*alpha*(sample?.92:.28+.35*item.Depth+.055*compact));
            if(level<=0)continue;
            var ray=flakes[level];
            if(type==1 || type==2 && i%3==0){
                double angle=item.Phase*.18;
                var axis=new Vector(Math.Cos(angle),Math.Sin(angle))*size*2.35;
                for(int j=0;j<3;j++){
                    dc.DrawLine(ray,p-axis,p+axis);
                    axis=new Vector(.5*axis.X-.8660254*axis.Y,.8660254*axis.X+.5*axis.Y);
                }
            }else dc.DrawEllipse(ray.Brush,null,p,size,size);
        }
    }
    static readonly Vector[] rays=Enumerable.Range(0,4*17).Select(i=>{
        int j=i%17;
        double angle=Math.Tau*j/17+i/17;
        return new Vector(Math.Cos(angle),Math.Sin(angle))*(.6+.1*(j%5));
    }).ToArray();

    public static void Sparks(DrawingContext dc,Rect box,double seconds)
    {
        for(int n=0;n<4;n++){
            double t=(seconds-.39*n)/1.44;
            if(t is <0 or >1)continue;
            Point center=new(box.Left+box.Width*(.15+.22*n),box.Top+box.Height*(n%2==0?.46:.58));
            double range=Math.Min(62,box.Height*.52);
            dc.PushOpacity(Math.Min(1,t*8)*(1-t*t));
            double expansion=1-(1-t)*(1-t)*(1-t);
            center.Y+=range*t*t*.43;
            for(int j=0;j<17;j++){
                Vector delta=rays[n*17+j]*range;
                var tip=center+delta*expansion;
                dc.DrawLine(j%3==0?pearl:gold,tip,tip-delta*(.21-.17*t));
            }
            dc.Pop();
        }
    }
}

public sealed class HolidayPreview : FrameworkElement
{
    public int Variant {get;set;}
    static readonly HashSet<HolidayPreview> shown=[];
    static readonly HashSet<HolidayPreview> active=[];
    static bool policy;
    FrameworkElement? viewport;
    internal static void ViewportChanged()
    {
        foreach(var tile in shown)tile.Reconcile();
    }
    internal static void UpdatePolicy(bool enabled)
    {
        if(enabled==policy)return;
        policy=enabled;
        foreach(var tile in shown)tile.Reconcile();
        if(active.Count==0)previews.Stop();
    }
    void Reconcile()
    {
        bool play=policy && IsLoaded && IsVisible && Variant>=4 && ActualWidth>2 && ActualHeight>2;
        if(play && viewport!=null)
            play=TransformToAncestor(viewport).TransformBounds(new Rect(RenderSize)).IntersectsWith(new Rect(viewport.RenderSize));
        if(play){active.Add(this);previews.Start();}
        else {active.Remove(this);if(active.Count==0)previews.Stop();}
    }

    static readonly FrameLoop previews=new(Animate,1d/21,.1);
    WinterBorder? edge;
    SnowDust? dust;
    WinterBorder Edge=>edge??=new();
    SnowDust Dust=>dust??=new(17);
    double time;
    Rect box;
    Geometry? clip;
    public HolidayPreview()
    {
        Loaded+=(_,_)=>{
            for(DependencyObject? v=VisualTreeHelper.GetParent(this);v!=null;v=VisualTreeHelper.GetParent(v))
                if(v is Grid {Name:"HolidayView"} value){viewport=value;break;}
            if(IsVisible)shown.Add(this);Reconcile();
        };
        IsVisibleChanged+=(_,_)=>{if(IsVisible && IsLoaded)shown.Add(this);else shown.Remove(this);Reconcile();};
        SizeChanged+=(_,_)=>Reconcile();
        Unloaded+=(_,_)=>{
            
            viewport=null;shown.Remove(this);active.Remove(this);if(active.Count==0)previews.Stop();
        };
    }
    static bool Animate(double dt)
    {
        if(Settings.GameMode || Settings.Economy || !SystemParameters.ClientAreaAnimation){UpdatePolicy(false);return false;}
        foreach(var tile in active){
            tile.time+=dt;
            if(tile.Variant>=6 && tile.ActualHeight>=4)tile.Dust.Step(dt,tile.box,19,1,false,85,true);
            tile.InvalidateVisual();
        }
        return active.Count!=0;
    }
    protected override void OnRender(DrawingContext dc)
    {
        if(ActualWidth<4 || ActualHeight<4)return;
        var bounds=new Rect(RenderSize);
        if(clip==null || box!=bounds){
            box=bounds;
            clip=Squircle.Of(bounds,Math.Min(11,ActualHeight/2));
            if(Variant<6)Edge.Build(bounds,Math.Min(11,ActualHeight/2),Variant<3);
        }
        dc.PushClip(clip);
        dc.DrawGeometry(Brushes.Black,null,clip);
        if(Variant<6){
            if(Variant<3)Edge.Fibres(dc,Variant);
            else Edge.Lights(dc,Variant-3,time,.4+.58*Math.Pow(.5+.5*Math.Cos(10*time),3));
        }else Dust.Paint(dc,bounds,Variant-6,85,true);
        dc.Pop();
    }
}

