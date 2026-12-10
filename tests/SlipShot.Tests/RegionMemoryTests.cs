using System.Windows;
using SlipShot.Core;
using NUnit.Framework;

namespace SlipShot.Tests;

[TestFixture]
public sealed class RegionMemoryTests
{
    [Test]
    public void SameSizedMonitorReusesTheRememberedRegion()
    {
        Assert.That(RegionMemory.TryReuse(1920,1080,1920,1080,new Int32Rect(1800,1000,120,80),out var rect),Is.True);
        Assert.That(rect,Is.EqualTo(new Int32Rect(1800,1000,120,80)));
    }

    [Test]
    public void ResizedMonitorRejectsTheRememberedRegion()
    {
        Assert.That(RegionMemory.TryReuse(1920,1080,2560,1440,new Int32Rect(10,10,100,100),out _),Is.False);
        Assert.That(RegionMemory.TryReuse(2560,1440,1920,1080,new Int32Rect(10,10,100,100),out _),Is.False);
    }

    [Test]
    public void OutOfBoundsRegionIsRejected()
    {
        Assert.That(RegionMemory.TryReuse(800,600,800,600,new Int32Rect(750,10,100,100),out _),Is.False);
        Assert.That(RegionMemory.TryReuse(800,600,800,600,new Int32Rect(-1,10,100,100),out _),Is.False);
        Assert.That(RegionMemory.TryReuse(800,600,800,600,new Int32Rect(10,550,100,51),out _),Is.False);
    }

    [Test]
    public void EmptyOrMissingRegionIsRejected()
    {
        Assert.That(RegionMemory.TryReuse(800,600,800,600,null,out _),Is.False);
        Assert.That(RegionMemory.TryReuse(800,600,800,600,new Int32Rect(10,10,0,40),out _),Is.False);
        Assert.That(RegionMemory.TryReuse(800,600,800,600,Int32Rect.Empty,out _),Is.False);
    }
}
