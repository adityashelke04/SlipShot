using System;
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
}
