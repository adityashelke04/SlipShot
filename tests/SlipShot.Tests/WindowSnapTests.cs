using System.Windows;
using NUnit.Framework;
using SlipShot.Core;

namespace SlipShot.Tests;
public sealed class WindowSnapTests
{
    [Test]
    public void ScreenRectsMapToFramePixelsAndClipToTheMonitor()
    {
        // Second monitor at (1920,-200), 2560x1440.
        var rects=WindowSnap.ToFrame(new[]{new Int32Rect(2000,-100,800,600),new Int32Rect(1800,-300,400,400),new Int32Rect(4400,1000,500,500),new Int32Rect(0,0,1920,1080),new Int32Rect(2100,0,0,50)},1920,-200,2560,1440);
        Assert.That(rects,Is.EqualTo(new[]{new Int32Rect(80,100,800,600),new Int32Rect(0,0,280,300),new Int32Rect(2480,1200,80,240)}));
    }

    [Test]
    public void FirstRectContainingThePointWins()
    {
        var rects=new[]{new Int32Rect(100,100,200,200),new Int32Rect(0,0,1000,1000)};
        Assert.That(WindowSnap.HitTest(rects,new Point(150,150)),Is.EqualTo(rects[0]));
        Assert.That(WindowSnap.HitTest(rects,new Point(300,300)),Is.EqualTo(rects[1]));
        Assert.That(WindowSnap.HitTest(rects,new Point(1000,5)),Is.Null);
        Assert.That(WindowSnap.HitTest(new Int32Rect[0],new Point(5,5)),Is.Null);
    }

    [TestCase(0,0,true)] [TestCase(4,-4,true)] [TestCase(4.5,0,false)] [TestCase(0,-5,false)]
    public void SmallMovementStillCountsAsAClick(double dx,double dy,bool click) => Assert.That(WindowSnap.IsClick(new Point(50,50),new Point(50+dx,50+dy)),Is.EqualTo(click));
}
