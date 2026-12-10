using System;
using System.Collections.Generic;
using System.Windows;

namespace SlipShot.Core;
public static class WindowSnap
{
    // Physical pixels the pointer may wander between press and release and still count as a click.
    public const double ClickSlop=4;
    // Screen-pixel window rects to frame pixels (origin = monitor top-left), clipped to the frame; z-order is kept, empty results dropped.
    public static List<Int32Rect> ToFrame(IEnumerable<Int32Rect> screen,int originX,int originY,int width,int height)
    {
        var list=new List<Int32Rect>();
        foreach(var r in screen)
        {
            long left=Math.Max(0L,(long)r.X-originX),top=Math.Max(0L,(long)r.Y-originY);
            long right=Math.Min(width,(long)r.X+r.Width-originX),bottom=Math.Min(height,(long)r.Y+r.Height-originY);
            if(right>left&&bottom>top) list.Add(new Int32Rect((int)left,(int)top,(int)(right-left),(int)(bottom-top)));
        }
        return list;
    }
    // Rects are topmost first, so the first one containing the point is the visible window.
    public static Int32Rect? HitTest(IReadOnlyList<Int32Rect> rects,Point p)
    {
        foreach(var r in rects) if(p.X>=r.X&&p.X<r.X+r.Width&&p.Y>=r.Y&&p.Y<r.Y+r.Height) return r;
        return null;
    }
    public static bool IsClick(Point down,Point up) => Math.Abs(up.X-down.X)<=ClickSlop&&Math.Abs(up.Y-down.Y)<=ClickSlop;
}
