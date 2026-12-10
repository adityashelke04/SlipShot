using System;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using NUnit.Framework;
using SlipShot.Core;
using SlipShot.UI;

namespace SlipShot.Tests;

[TestFixture, Apartment(ApartmentState.STA), NonParallelizable]
public class PinWindowTests
{
    [Test] public void SmallImageOpensAtNaturalSize() =>
        Assert.That(ResourcePolicy.PinSize(400,300,1,1920,1040),Is.EqualTo(new Size(400,300)));
    [Test] public void HugeImageIsCappedToEightyPercentKeepingRatio()
    {
        var size=ResourcePolicy.PinSize(8000,2000,1,1920,1040);
        Assert.That(size.Width,Is.EqualTo(1536).Within(1e-9));
        Assert.That(size.Width/size.Height,Is.EqualTo(4).Within(1e-9));
    }
    [Test] public void HighDpiMapsOneSourcePixelToOnePhysicalPixel() =>
        Assert.That(ResourcePolicy.PinSize(600,300,1.5,1920,1040),Is.EqualTo(new Size(400,200)));
    [Test] public void TinyImageIsRaisedToMinimumKeepingRatio()
    {
        var size=ResourcePolicy.PinSize(30,60,1,1920,1040);
        Assert.That(size.Width,Is.EqualTo(120).Within(1e-9));
        Assert.That(size.Height,Is.EqualTo(240).Within(1e-9));
    }
    [Test] public void InvalidInputsAreRejected()
    {
        Assert.Throws<ArgumentException>(()=>ResourcePolicy.PinSize(0,10,1,100,100));
        Assert.Throws<ArgumentException>(()=>ResourcePolicy.PinSize(10,10,double.NaN,100,100));
        Assert.Throws<ArgumentException>(()=>ResourcePolicy.PinSize(10,10,1,0,100));
    }
    [TestCase(1.0,1,0.1,4.0,1.1)]
    [TestCase(0.537,1,0.1,4.0,0.6)]
    [TestCase(4.0,1,0.1,4.0,4.0)]
    [TestCase(0.1,-1,0.1,4.0,0.1)]
    [TestCase(0.2,-1,0.2,1.0,0.2)]
    [TestCase(1.0,1,0.2,1.0,1.0)]
    [TestCase(0.75,-1,0.2,1.0,0.7)]
    public void StepsStayOnTenPercentGridWithinBounds(double value,int steps,double min,double max,double expected) =>
        Assert.That(ResourcePolicy.PinStep(value,steps,min,max),Is.EqualTo(expected).Within(1e-9));
    [Test] public void UnshownPinZoomsChangesOpacityAndResets()
    {
        _ = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Theme.Configure("Light", true);
        var window=new PinWindow(CoreTests.Image());
        try
        {
            Assert.That(AutomationProperties.GetName(window),Is.EqualTo("Pinned screenshot reference"));
            Assert.That(window.ShowActivated||window.ShowInTaskbar,Is.False);
            Assert.That(window.Topmost&&window.AllowsTransparency,Is.True);
            Assert.That(window.ImageBytes,Is.EqualTo(100L*80*4));
            window.SetZoom(1);double natural=window.Width-2;
            window.SetZoom(9);Assert.That(window.Zoom,Is.EqualTo(4));
            Assert.That(window.Width-2,Is.EqualTo(natural*4).Within(1e-9));
            window.SetOpacity(0);Assert.That(window.Opacity,Is.EqualTo(.2).Within(1e-9));
            window.Reset();Assert.That(window.Zoom,Is.EqualTo(1));Assert.That(window.Opacity,Is.EqualTo(1));
            Assert.That(window.ContextMenu!.Items.Count,Is.EqualTo(4));
        }
        finally { window.Close(); }
    }
}
