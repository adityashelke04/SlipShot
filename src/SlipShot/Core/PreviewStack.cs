using System;
using System.Windows;

namespace SlipShot.Core;
public static class PreviewStack
{
    public static double Gap(double scale) => Math.Ceiling(8 * scale);

    // offset is the physical height of the newer cards below this one, gaps included. Cards that
    // would leave the work area stop at its top edge and overlap instead.
    public static Rect Bounds(Rect workArea, double scale, Size dipSize, double offset)
    {
        Rect slot = ResourcePolicy.PreviewBounds(workArea, scale, dipSize);
        slot.Y = Math.Max(Math.Ceiling(workArea.Top), slot.Y - Math.Max(0, offset));
        return slot;
    }
}
