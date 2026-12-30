using System.Windows;

namespace DynamicIsland;

// Cardinal orientation and edge placement in physical window DIP coordinates.
// Windows display orientation is already represented by DisplayInfo.Bounds;
// no raw display rotation is applied to the island a second time.
internal static class DockOrientation
{
    internal static int Angle(int side,bool inverted)
    {
        int angle=side switch {1=>180,2=>-90,3=>90,_=>0};
        return inverted ? (angle==180?0:angle==90?-90:angle+180) : angle;
    }

    internal static Vector Rotate(Vector vector,int angle)=>((angle%360+360)%360) switch
    {
        90=>new(-vector.Y,vector.X),180=>new(-vector.X,-vector.Y),270=>new(vector.Y,-vector.X),_=>vector,
    };

    internal static Vector ToLocal(Vector physical,int side,bool inverted)=>Rotate(physical,-Angle(side,inverted));
    internal static Vector Gesture(Vector physical,int side,bool inverted)
    {
        var local=ToLocal(physical,side,inverted);
        // Pulling inward always opens, even if the user reversed the text.
        return new(local.X,inverted?-local.Y:local.Y);
    }

    internal static Point EdgeOrigin(int side,Size window)=>side switch
    {
        1=>new(window.Width/2,window.Height),
        2=>new(0,window.Height/2),
        3=>new(window.Width,window.Height/2),
        _=>new(window.Width/2,0),
    };

    internal static Vector Place(int side,bool inverted,Size window,Rect occupied,double scale,double size,double moveY)
    {
        var edge=EdgeOrigin(side,window);
        var root=new Point(window.Width/2,0);
        if(!inverted && occupied.Top>=0) return edge-root;
        Vector normal=Rotate(new Vector(0,1),Angle(side,false));
        // Align the physically outwardmost edge of the occupied shape (not an
        // unrotated width/height estimate) to the same edge + the native gap.
        // Lean stays tangential and the hidden offset stays physically outward.
        double outer=inverted?-occupied.Bottom:occupied.Top;
        double projected=outer*scale*size + (inverted?-moveY:moveY)*size;
        double desired=moveY*size;
        return edge-root+normal*(desired-projected);
    }
}
