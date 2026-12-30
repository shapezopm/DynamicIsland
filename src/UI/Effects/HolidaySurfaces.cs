using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DynamicIsland;

public partial class MainWindow
{
    // Use the display routing roles, including the timer in the Clock group.
    Role HolidayAreas
    {
        get
        {
            var s=Settings.Holiday;
            return (s.Main?Role.Main:0) | (s.WeatherIsland?Role.Weather:0) |
                (s.Discord?Role.Discord:0) | (s.Clock?Role.Clock|Role.Timer:0) | (s.Obs?Role.Record:0);
        }
    }
    Role VisibleHolidayAreas=>_festive?.Areas??0;
    Role HolidayFace=>_view switch{
        View.Season or View.SeasonCard or View.Welcome=>0,
        View.Weather=>Role.Weather,
        View.Voice or View.VoiceBig or View.Message or View.Discord or View.DiscordVoice
            or View.DiscordMessages or View.DiscordPlugin=>Role.Discord,
        View.Timer or View.TimerBig or View.TimerSet=>Role.Timer,
        View.ClockAlarm or View.ClockAlarmAlert or View.ClockSettings or View.ClockStopwatch
            or View.AlarmCompact or View.StopwatchCompact or View.IdleBig=>Role.Clock,
        View.Idle when ClockPill || FullscreenClock=>Role.Clock,
        View.Record or View.RecordBig or View.RecordSet=>Role.Record,
        _=>Role.Main
    };

    // A solid pill can contain different roles. Mask only its outside rim and
    // snow field, never add vertical borders between the adjoining controls.
    struct WinterArea(Rect box,Role selected)
    {
        public readonly Rect Box=box;
        public Rect First=Rect.Empty,Second=Rect.Empty;
        public Role Shown;
        double left=box.Left;
        public readonly bool Full=>First==Box && !Box.IsEmpty;
        public void Add(Role role,double end=double.PositiveInfinity)
        {
            if(Box.IsEmpty)return;
            end=Math.Clamp(end,left,Box.Right);
            if(end>left && (selected&role)!=0){
                Shown|=role;
                if(First.IsEmpty || Math.Abs(First.Right-left)<.001){
                    var start=First.IsEmpty?left:First.Left;
                    First=new Rect(start,Box.Top,end-start,Box.Height);
                }else{
                    var start=Second.IsEmpty?left:Second.Left;
                    Second=new Rect(start,Box.Top,end-start,Box.Height);
                }
            }
            left=end;
        }
        public readonly Geometry Clip(Geometry contour)
        {
            if(Full)return contour;
            var parts=new GeometryGroup();
            parts.Children.Add(new RectangleGeometry(First));
            if(!Second.IsEmpty)parts.Children.Add(new RectangleGeometry(Second));
            var mask=new CombinedGeometry(GeometryCombineMode.Intersect,contour,parts);
            mask.Freeze();return mask;
        }
    }

    WinterArea MainWinterArea(Role selected)
    {
        var area=new WinterArea(_clipRect,selected);
        if(_clipRect.IsEmpty)return area;
        double inline=Settings.ClockActivitiesInline && InlineClockRail.IsVisible
            ?Math.Clamp(_inlineClockWidth.Value,0,_clipRect.Width):0;
        double end=_clipRect.Right-inline;
        if(_view==View.Idle && IdleWeather.IsVisible && IdleWeather.ActualWidth>0){
            // Weather can be the only mini component. Use its actual measured
            // width and the gap in the stack instead of splitting it in half.
            double split=(IdleClock.IsVisible || IdleWeekday.IsVisible)
                ? (_clipRect.Left+end+IdleComponents.ActualWidth)/2-IdleWeather.ActualWidth-IdleWeather.Margin.Left/2
                : _clipRect.Left;
            area.Add(HolidayFace,Math.Min(end,split));
            area.Add(Role.Weather,end);
        }else area.Add(HolidayFace,end);
        if(inline>0)area.Add(ClockRailRoles);
        return area;
    }

    Role ClockRailRoles=> (_bubbleTimer.Value>BubbleVisibleSplit?Role.Timer:0)
        | (_bubbleAlarm.Value>BubbleVisibleSplit || _bubbleStopwatch.Value>BubbleVisibleSplit?Role.Clock:0);

    WinterArea BubbleWinterArea(Role selected)
    {
        var box=Body.HolidayBubble;
        var area=new WinterArea(box,selected);
        if(box.IsEmpty || Bubble.Width<=0)return area;
        bool obs=_bubbleRecord.Value>BubbleVisibleSplit;
        var clocks=BubbleTimer.Parent==BubbleBody?ClockRailRoles:0;
        bool shelf=_bubbleShelf.Value>BubbleVisibleSplit;
        double x=box.Width/Bubble.Width;
        double shelfStart=shelf?box.Left+(BubbleShelfSegment.Margin.Left+BubbleOverlap/2)*x:box.Right;
        if(obs){
            double stop=clocks!=0?box.Left+(RecordBubbleWidth*Math.Min(1,_bubbleRecord.Value)-BubbleOverlap/2)*x:shelfStart;
            area.Add(Role.Record,stop);
        }
        if(clocks!=0)area.Add(clocks,shelfStart);
        if(shelf){
            if(BubbleWeather.IsVisible && ShowShelfCount){
                double split=box.Left+(BubbleShelfSegment.Margin.Left+BubbleWeather.DesiredSize.Width+
                    ShelfBubblePadding-BubbleWeather.Margin.Right/2)*x;
                area.Add(Role.Weather,split);
                area.Add(Role.Main);
            }else area.Add(BubbleWeather.IsVisible?Role.Weather:Role.Main);
        }
        return area;
    }

    // One retained surface per real outline. No extra windows, hit tests,
    // timers or audio capture. The owner advances every visible surface.
    sealed class WinterSurface
    {
        sealed class PaintLayer(Action<DrawingContext> paint) : FrameworkElement
        {
            protected override void OnRender(DrawingContext dc)=>paint(dc);
        }
        readonly PaintLayer particles,trim;
        readonly BitmapCache restingTrimCache=new(1);
        readonly WinterLamps bulbs;
        readonly WinterBorder edge=new();
        readonly SnowDust dust;
        readonly Grid parent;
        readonly MainWindow host;
        readonly bool primary;
        readonly Border? satellite;
        readonly Brush? savedRim;
        readonly SnowClearance? clearance;
        WinterArea area;
        double radius,burst=-1;
        int variant=-1,glow=-1;
        bool active,watchMouse;
        Point? previous;
        (int,int,int,int) oldSnow;
        public bool Active=>active;

        public WinterSurface(MainWindow owner,int seed,Border? remote=null)
        {
            host=owner;primary=seed==0; satellite=remote;
            parent=remote==null?owner.Island:(Grid)remote.Child;
            savedRim=remote?.BorderBrush;
            dust=new(primary?112:40,seed);
            if(primary)clearance=new();
            particles=new(PaintSnow){IsHitTestVisible=false};
            trim=new(dc=>edge.Fibres(dc,variant)){IsHitTestVisible=false,CacheMode=restingTrimCache};
            bulbs=new(){IsHitTestVisible=false};
            if(remote!=null){
                // The content grid is inside the 13 DIP padding and 1 DIP border.
                double pad=remote.Padding.Left+remote.BorderThickness.Left;
                var margin=new Thickness(-pad,-remote.BorderThickness.Top,-pad,-remote.BorderThickness.Bottom);
                particles.Margin=trim.Margin=bulbs.Margin=margin;
                parent.Children.Insert(0,particles);
            }else parent.Children.Insert(parent.Children.IndexOf(owner.Host),particles);
            parent.Children.Add(trim);
            parent.Children.Add(bulbs);
        }

        public void Dirty()=>clearance?.Dirty();
        void Watch(bool enabled)
        {
            if(watchMouse==enabled)return;
            watchMouse=enabled;
            if(enabled)parent.PreviewMouseMove+=Mouse;
            else {parent.PreviewMouseMove-=Mouse;previous=null;}
        }
        void Mouse(object sender,MouseEventArgs e)
        {
            var at=e.GetPosition(particles);
            if(!area.First.Contains(at) && !area.Second.Contains(at)){previous=null;return;}
            if(previous is Point last)dust.Wind(at,at-last);
            previous=at;
        }
        public void Suspend()
        {
            if(!active)return;
            active=false;burst=-1;
            Watch(false);clearance?.Clear();
            particles.Visibility=trim.Visibility=bulbs.Visibility=Visibility.Collapsed;
            if(satellite!=null)satellite.BorderBrush=savedRim;
        }
        static bool Snow=>Settings.Holiday.Snow && Settings.Holiday.Intensity>0;
        public void Sync(WinterArea next,double r,double opacity,double time,double beat,double sparks)
        {
            var s=Settings.Holiday;
            bool shape=!active || area.Box!=next.Box || radius!=r;
            // Do not rasterize a whole new tinsel bitmap for every spring position.
            // Use the same fibres and contour; keep the idle cache on static or remote islands.
            if(satellite==null && s.Tinsel){
                bool resizing=host._morphing && (host._width.Value!=host._width.Target ||
                    host._height.Value!=host._height.Target || host._radius.Value!=host._radius.Target);
                if(resizing && shape && trim.CacheMode!=null)trim.CacheMode=null;
                else if(!resizing && trim.CacheMode==null)trim.CacheMode=restingTrimCache;
            }
            bool clip=shape || area.First!=next.First || area.Second!=next.Second;
            bool hadTrim=active && trim.Visibility==Visibility.Visible;
            bool hadLights=active && bulbs.Visibility==Visibility.Visible;
            bool rebuild=shape || (s.Tinsel && !hadTrim) || (s.Lights && !hadTrim && !hadLights);
            bool recolor=s.Tinsel && variant!=s.Trim;
            area=next;radius=r;variant=s.Trim;active=true;
            if(satellite!=null)satellite.BorderBrush=s.Tinsel?null:savedRim;
            if(particles.Opacity!=opacity)particles.Opacity=trim.Opacity=bulbs.Opacity=opacity;
            trim.Visibility=s.Tinsel?Visibility.Visible:Visibility.Collapsed;
            bulbs.Visibility=s.Lights?Visibility.Visible:Visibility.Collapsed;
            particles.Visibility=Snow || sparks>=0?Visibility.Visible:Visibility.Collapsed;
            if(clip){
                var contour=primary?host.Pill.Clip:Squircle.Of(area.Box,r);
                particles.Clip=trim.Clip=bulbs.Clip=area.Clip(contour);
            }
            if(rebuild && (s.Tinsel||s.Lights))edge.Build(area.Box,r,s.Tinsel);
            if(s.Tinsel && (rebuild || recolor))trim.InvalidateVisual();
            if(s.Lights && (!hadLights || rebuild || glow!=s.Glow))bulbs.Frame(edge,s.Glow,time,beat);
            glow=s.Glow;
            var state=(s.Flake,s.Intensity,s.Speed,s.Weather);
            if((Snow || sparks>=0 || burst>=0) && (clip || oldSnow!=state || burst!=sparks))particles.InvalidateVisual();
            oldSnow=state;burst=sparks;
            Watch(Snow && SystemParameters.ClientAreaAnimation && s.Wind);
        }

        public void Advance(double snowDt,double time,double beat,bool pulse,double sparks,bool effectsFrame)
        {
            var s=Settings.Holiday;
            burst=sparks;
            if(pulse)bulbs.Frame(edge,s.Glow,time,beat);
            if(snowDt>0)dust.Step(snowDt,area.Box,s.Speed,s.Weather,s.Wind,s.Intensity);
            if(snowDt>0 || effectsFrame && sparks>=0)particles.InvalidateVisual();
        }

        void PaintSnow(DrawingContext dc)
        {
            if(!active)return;
            if(Snow){
                if(clearance!=null){
                    FrameworkElement? page=null;
                    if(host._view is View.Menu or View.Holiday or View.Look or View.Settings)
                        host._views.TryGetValue(host._view,out page);
                    clearance.Sync(page,host.Island,area.Box);
                }
                dust.Paint(dc,area.Box,Settings.Holiday.Flake,Settings.Holiday.Intensity,clearance:clearance);
            }
            if(burst>=0)SnowDust.Sparks(dc,area.Box,burst);
        }
    }
}
