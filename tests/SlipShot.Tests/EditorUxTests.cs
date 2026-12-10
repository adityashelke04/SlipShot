using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SlipShot.Core;
using SlipShot.UI;
using NUnit.Framework;

namespace SlipShot.Tests;

[TestFixture, Apartment(ApartmentState.STA), NonParallelizable]
public sealed class EditorUxTests
{
    private static T Field<T>(EditorWindow editor, string name) => (T)typeof(EditorWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(editor)!;

    private static EditorWindow Editor(EditDocument document)
    {
        _ = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Theme.Configure("Light", true);
        return new EditorWindow(document, _ => Task.FromResult(false), _ => Task.CompletedTask, _ => { });
    }

    [Test]
    public void Live_text_typing_previews_without_history_and_commits_once()
    {
        var document = new EditDocument(CoreTests.Image());
        var label = new Annotation(Guid.NewGuid(), ToolKind.Text, new Rect(5, 5, 20, 10), Colors.Red, 4, Text: "Old");
        document.Commit(new DocumentState(document.State.Crop, new[] { label }));
        DocumentState before = document.State;
        var editor = Editor(document);
        try
        {
            ((DocumentViewModel)editor.DataContext).SelectedAnnotationId = label.Id;
            typeof(EditorWindow).GetField("_textEditId", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(editor, label.Id);
            var text = Field<TextBox>(editor, "_text");
            text.Text = "N"; text.Text = "Ne"; text.Text = "New";

            Assert.That(document.State, Is.SameAs(before), "Keystrokes must not enter history.");
            Assert.That(Field<DocumentState>(editor, "_preview").Annotations[0].Text, Is.EqualTo("New"));

            typeof(EditorWindow).GetMethod("ApplyText", BindingFlags.Instance | BindingFlags.NonPublic, new[] { typeof(Guid?) })!.Invoke(editor, new object?[] { label.Id });
            Assert.That(document.State.Annotations[0].Text, Is.EqualTo("New"));
            document.Undo();
            Assert.That(document.State, Is.SameAs(before), "One editing session is one undo step.");
        }
        finally { document.MarkSaved(); editor.Close(); }
    }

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

    private static Annotation Step(int number) => new(Guid.NewGuid(), ToolKind.Step, new Rect(number * 40, 10, 36, 36), Colors.Red, 4, Number: number);

    [Test]
    public void Deleting_a_step_renumbers_only_later_steps()
    {
        var box = new Annotation(Guid.NewGuid(), ToolKind.Rectangle, new Rect(1, 1, 5, 5), Colors.Red, 4, Number: 9);
        var steps = new[] { Step(1), box, Step(2), Step(3) };
        var result = EditorMath.Remove(steps, steps[2].Id);
        Assert.That(result, Has.Length.EqualTo(3));
        Assert.That(new[] { result[0].Number, result[1].Number, result[2].Number }, Is.EqualTo(new[] { 1, 9, 2 }));
        Assert.That(EditorMath.Remove(steps, box.Id).Select(a => a.Number), Is.EqualTo(new[] { 1, 2, 3 }));
    }

    [Test]
    public void Duplicate_offsets_points_and_gives_steps_the_next_number()
    {
        var line = new Annotation(Guid.NewGuid(), ToolKind.Line, new Rect(0, 0, 10, 10), Colors.Red, 4, Points: new[] { new Point(0, 0), new Point(10, 10) });
        var copy = EditorMath.Duplicate(line, new[] { line });
        Assert.That(copy.Id, Is.Not.EqualTo(line.Id));
        Assert.That(copy.Bounds, Is.EqualTo(new Rect(12, 12, 10, 10)));
        Assert.That(copy.Points![1], Is.EqualTo(new Point(22, 22)));
        var steps = new[] { Step(1), Step(4) };
        Assert.That(EditorMath.Duplicate(steps[0], steps).Number, Is.EqualTo(5));
    }

    [Test]
    public void Sending_a_redaction_to_back_keeps_it_opaque_on_top()
    {
        var redaction = new Annotation(Guid.NewGuid(), ToolKind.Redaction, new Rect(10, 10, 20, 20), Colors.Black, 4);
        var box = new Annotation(Guid.NewGuid(), ToolKind.Rectangle, new Rect(10, 10, 20, 20), Colors.Red, 4, Filled: true);
        var ordered = EditorMath.Reorder(new[] { box, redaction }, redaction.Id, toFront: false);
        Assert.That(ordered[0], Is.SameAs(redaction));
        Assert.That(EditorMath.Reorder(ordered, redaction.Id, toFront: true)[1], Is.SameAs(redaction));
        var document = new EditDocument(CoreTests.Image());
        document.Commit(new DocumentState(document.State.Crop, ordered));
        var pixel = new byte[4];
        DocumentRenderer.Render(document).CopyPixels(new Int32Rect(20, 20, 1, 1), pixel, 4, 0);
        Assert.That(pixel[2], Is.LessThan(20), "The redaction must still cover the box.");
    }
}
