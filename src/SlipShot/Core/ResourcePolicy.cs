using System;
using System.Windows;

namespace SlipShot.Core;
public static class ResourcePolicy
{
    public const long ImageBudget = 512L * 1024 * 1024;
    // A conservative pixel-buffer budget, not a measured process working-set guarantee.
    public static bool CanAllocate(long retainedBytes,long pixels,int transientBuffers=3) =>
        retainedBytes>=0 && pixels>0 && pixels<=32_000_000 && transientBuffers>0 &&
        retainedBytes <= ImageBudget - pixels*4*transientBuffers;

    public static Rect PreviewBounds(Rect workArea,double scale,Size dipSize)
    {
        if(workArea.IsEmpty||workArea.Width<1||workArea.Height<1||!double.IsFinite(scale)||scale<=0)
            throw new ArgumentException("A valid monitor work area and scale are required.");
        double inset=Math.Min(16*scale,Math.Min(workArea.Width,workArea.Height)/8);
        double width=Math.Max(1,Math.Min(Math.Ceiling(dipSize.Width*scale),workArea.Width-inset*2));
        double height=Math.Max(1,Math.Min(Math.Ceiling(dipSize.Height*scale),workArea.Height-inset*2));
        return new Rect(Math.Ceiling(workArea.Left+inset),Math.Floor(workArea.Bottom-inset-height),Math.Floor(width),Math.Floor(height));
    }

    // Natural size (1 source px = 1 physical px), raised toward 120 DIP, but never past 80% of the work area.
    public static Size PinSize(int pixelW,int pixelH,double scale,double workAreaW,double workAreaH)
    {
        if(pixelW<1||pixelH<1||!double.IsFinite(scale)||scale<=0||!(workAreaW>=1)||!(workAreaH>=1))
            throw new ArgumentException("A valid image size, scale and work area are required.");
        double w=pixelW/scale,h=pixelH/scale;
        double f=Math.Min(Math.Max(1,120/Math.Min(w,h)),Math.Min(workAreaW*.8/w,workAreaH*.8/h));
        return new Size(w*f,h*f);
    }
    // Pin zoom and opacity move in 10% steps; rounding keeps repeated steps on the grid.
    public static double PinStep(double value,int steps,double min,double max) =>
        Math.Clamp((Math.Round(value*10,MidpointRounding.AwayFromZero)+steps)/10,min,max);
}
