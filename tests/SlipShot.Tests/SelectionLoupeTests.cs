using System.Windows;
using System.Windows.Media;
using SlipShot.Core;
using NUnit.Framework;

namespace SlipShot.Tests;

[TestFixture]
public sealed class SelectionLoupeTests
{
    [Test]
    public void LoupeSourceIsCenteredInsideTheFrame()
    {
        Assert.That(GeometryUtil.LoupeSource(50, 40, 11, 100, 80), Is.EqualTo(new Int32Rect(45, 35, 11, 11)));
    }

    [Test]
    public void LoupeSourceIsClippedAtFrameEdges()
    {
        Assert.That(GeometryUtil.LoupeSource(0, 0, 11, 100, 80), Is.EqualTo(new Int32Rect(0, 0, 6, 6)));
        Assert.That(GeometryUtil.LoupeSource(99, 79, 11, 100, 80), Is.EqualTo(new Int32Rect(94, 74, 6, 6)));
        Assert.That(GeometryUtil.LoupeSource(2, 2, 11, 4, 3), Is.EqualTo(new Int32Rect(0, 0, 4, 3)));
    }

    [Test]
    public void LoupeFlipsAwayFromRightAndBottomEdges()
    {
        Size box = new(120, 150), viewport = new(1000, 800);
        Assert.That(GeometryUtil.LoupePlacement(new Point(100, 100), box, viewport, 20), Is.EqualTo(new Point(120, 120)));
        Assert.That(GeometryUtil.LoupePlacement(new Point(950, 100), box, viewport, 20), Is.EqualTo(new Point(810, 120)));
        Assert.That(GeometryUtil.LoupePlacement(new Point(100, 750), box, viewport, 20), Is.EqualTo(new Point(120, 580)));
        Assert.That(GeometryUtil.LoupePlacement(new Point(990, 790), box, viewport, 20), Is.EqualTo(new Point(850, 620)));
    }

    [Test]
    public void LoupeStaysOnScreenWhenNeitherSideFits()
    {
        Assert.That(GeometryUtil.LoupePlacement(new Point(50, 50), new Size(120, 150), new Size(100, 100), 20), Is.EqualTo(new Point(0, 0)));
    }

    [Test]
    public void HexColorIsUppercaseRgbWithoutAlpha()
    {
        Assert.That(GeometryUtil.HexColor(Color.FromArgb(10, 0x0A, 0xBC, 0xF0)), Is.EqualTo("#0ABCF0"));
    }

    [Test]
    public void WholeMonitorSelectionCoversTheFrame()
    {
        var frame = new Rect(0, 0, 3840, 2160);
        Assert.That(GeometryUtil.ToPixelRect(GeometryUtil.Normalize(frame.TopLeft, frame.BottomRight, frame)), Is.EqualTo(new Int32Rect(0, 0, 3840, 2160)));
    }

    [Test]
    public void FractionalSelectionRoundsOutward()
    {
        Assert.That(GeometryUtil.ToPixelRect(new Rect(new Point(1.5, 2.2), new Point(10.1, 20.9))), Is.EqualTo(new Int32Rect(1, 2, 10, 19)));
    }
}
