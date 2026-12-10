using System.Windows;
using SlipShot.Core;
using NUnit.Framework;

namespace SlipShot.Tests;

[TestFixture]
public sealed class EditorUxTests
{
    [TestCase(30, 22, 22, 22)]
    [TestCase(-30, 22, -2, 22)]
    [TestCase(5, -40, 5, 5)]
    public void Shift_square_uses_the_shorter_side_and_keeps_drag_direction(double x, double y, double ex, double ey)
    {
        Assert.That(EditorMath.ConstrainSquare(new Point(10, 10), new Point(x, y)), Is.EqualTo(new Point(ex, ey)));
    }

    [TestCase(50, 3, 50, 0)]
    [TestCase(-50, 3, -50, 0)]
    [TestCase(4, -60, 0, -60)]
    [TestCase(40, 35, 35, 35)]
    [TestCase(-40, 35, -35, 35)]
    [TestCase(-30, -45, -30, -30)]
    public void Shift_line_snaps_to_45_degree_steps_inside_the_drag_box(double dx, double dy, double ex, double ey)
    {
        Assert.That(EditorMath.SnapAngle45(new Point(0, 0), new Point(dx, dy)), Is.EqualTo(new Point(ex, ey)));
    }

    [Test]
    public void Shift_move_locks_to_the_dominant_axis()
    {
        Assert.That(EditorMath.LockAxis(new Vector(12, -5)), Is.EqualTo(new Vector(12, 0)));
        Assert.That(EditorMath.LockAxis(new Vector(3, -9)), Is.EqualTo(new Vector(0, -9)));
    }
}
