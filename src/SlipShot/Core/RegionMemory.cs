using System.Windows;

namespace SlipShot.Core;
public static class RegionMemory
{
    // A remembered selection is reused only on a monitor of identical pixel size, and only if it still fits.
    public static bool TryReuse(int oldWidth,int oldHeight,int newWidth,int newHeight,Int32Rect? remembered,out Int32Rect rect)
    {
        rect=remembered??Int32Rect.Empty;
        return remembered is not null&&oldWidth==newWidth&&oldHeight==newHeight&&rect.Width>0&&rect.Height>0&&rect.X>=0&&rect.Y>=0&&
            (long)rect.X+rect.Width<=newWidth&&(long)rect.Y+rect.Height<=newHeight;
    }
}
