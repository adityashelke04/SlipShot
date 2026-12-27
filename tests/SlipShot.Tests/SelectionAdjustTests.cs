using System;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using NUnit.Framework;
using SlipShot.Core;
using SlipShot.Services;
using SlipShot.UI;

namespace SlipShot.Tests;

// The overlay is never shown: keys go through a window-less input source.
[TestFixture, Apartment(ApartmentState.STA), NonParallelizable]
public sealed class SelectionAdjustTests
{
    private const int Move = SelectionWindow.MoveGrip;
    private static readonly Size Frame = new(100, 80);

    [Test]
    public void ReleaseCapturesAtOnceUnlessAdjustingIsOn()
    {
        SelectionWindow instant = Overlay(adjust: false);
        instant.Offer(new Int32Rect(10, 20, 30, 40));
        Assert.That(instant.Selection, Is.EqualTo(new Int32Rect(10, 20, 30, 40)));
    }

    [Test]
    public void AdjustedSelectionIsCapturedOnlyWhenEnterIsPressed()
    {
        SelectionWindow overlay = Overlay(adjust: true);
        overlay.Offer(new Int32Rect(10, 20, 30, 40));
        Assert.That(overlay.Selection, Is.Null);
        Press(overlay, Key.Right);
        Press(overlay, Key.Up);
        Press(overlay, Key.F); // Whole-monitor shortcut must not discard a selection being adjusted.
        Assert.That(overlay.Selection, Is.Null);
        Press(overlay, Key.Enter);
        Assert.That(overlay.Selection, Is.EqualTo(new Int32Rect(11, 19, 30, 40)));
    }

    [Test]
    public void EscapeWhileAdjustingCapturesNothing()
    {
        SelectionWindow overlay = Overlay(adjust: true);
        overlay.Offer(new Int32Rect(10, 20, 30, 40));
        Press(overlay, Key.Escape);
        Assert.That(overlay.Selection, Is.Null);
    }

    [TestCase(CaptureIntent.Copy)]
    [TestCase(CaptureIntent.Edit)]
    public void ReleasingWithCtrlOrShiftStillFinishesStraightAway(CaptureIntent intent)
    {
        SelectionWindow overlay = Overlay(adjust: true);
        overlay.Offer(new Int32Rect(10, 20, 30, 40), intent);
        Assert.That(overlay.Selection, Is.EqualTo(new Int32Rect(10, 20, 30, 40)));
        Assert.That(overlay.Intent, Is.EqualTo(intent));
    }

    [TestCase(Move, 5.4, -3, 15, 17, 30, 40)]
    [TestCase(Move, -500, 500, 0, 40, 30, 40)]   // Stops at the monitor edge, same size.
    [TestCase(0, -5, 5, 5, 25, 35, 35)]
    [TestCase(4, 500, 500, 10, 20, 90, 60)]
    [TestCase(3, -500, 9, 10, 20, 1, 40)]        // Never collapses or flips; an edge ignores the other axis.
    public void DraggingStaysInsideTheMonitorOnWholePixels(int grip, double dx, double dy, double x, double y, double width, double height) =>
        Assert.That(SelectionWindow.Adjust(new Rect(10, 20, 30, 40), grip, new Vector(dx, dy), Frame), Is.EqualTo(new Rect(x, y, width, height)));

    [TestCase(12, 18, 0)]
    [TestCase(41, 61, 4)]
    [TestCase(40, 40, 3)]
    [TestCase(25, 40, Move)]
    [TestCase(60, 40, -1)]
    public void PointerPicksHandleThenInsideThenNothing(double x, double y, int expected) =>
        Assert.That(SelectionWindow.GripAt(new Rect(10, 20, 30, 40), new Point(x, y), 5), Is.EqualTo(expected));

    [Test]
    public void TinySelectionsCanStillBeMoved() =>
        Assert.That(SelectionWindow.GripAt(new Rect(10, 10, 8, 8), new Point(14, 14), 10), Is.EqualTo(Move));

    private static SelectionWindow Overlay(bool adjust) => new(CoreTests.Image(100, 80),
        new CaptureMonitor(IntPtr.Zero, new Native.RectI { Right = 100, Bottom = 80 }, new Native.RectI { Right = 100, Bottom = 80 }, 1), adjust: adjust);

    private static void Press(SelectionWindow overlay, Key key)
    {
        using var source = new HwndSource(0, 0, 0, 0, 0, "", IntPtr.Zero);
        overlay.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
    }
}
