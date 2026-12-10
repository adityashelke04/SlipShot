using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace SlipShot.Core;

/// <summary>Pure editor gesture math. Constrained points never leave the box spanned by start and end, so they stay inside the crop.</summary>
public static class EditorMath
{
    /// <summary>Shrinks the drag to a square on its shorter side.</summary>
    public static Point ConstrainSquare(Point start, Point end)
    {
        double side = Math.Min(Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y));
        return new Point(start.X + Math.CopySign(side, end.X - start.X), start.Y + Math.CopySign(side, end.Y - start.Y));
    }

    /// <summary>Snaps the segment to the nearest multiple of 45 degrees.</summary>
    public static Point SnapAngle45(Point start, Point end)
    {
        double dx = end.X - start.X, dy = end.Y - start.Y;
        int octant = (int)Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4));
        return (Math.Abs(octant) % 4) switch
        {
            0 => new Point(end.X, start.Y),
            2 => new Point(start.X, end.Y),
            _ => ConstrainSquare(start, end)
        };
    }

    /// <summary>Keeps only the dominant axis of a move.</summary>
    public static Vector LockAxis(Vector delta) => Math.Abs(delta.X) >= Math.Abs(delta.Y) ? new Vector(delta.X, 0) : new Vector(0, delta.Y);

    /// <summary>Removes an annotation; later numbered steps close the gap.</summary>
    public static Annotation[] Remove(IReadOnlyList<Annotation> annotations, Guid id)
    {
        var removed = annotations.FirstOrDefault(a => a.Id == id);
        return annotations.Where(a => a.Id != id)
            .Select(a => removed?.Kind == ToolKind.Step && a.Kind == ToolKind.Step && a.Number > removed.Number ? a with { Number = a.Number - 1 } : a).ToArray();
    }

    /// <summary>Moves an annotation to the end (front) or start (back). Redactions still render above everything.</summary>
    public static Annotation[] Reorder(IReadOnlyList<Annotation> annotations, Guid id, bool toFront)
    {
        var moved = annotations.Where(a => a.Id == id);
        var rest = annotations.Where(a => a.Id != id);
        return (toFront ? rest.Concat(moved) : moved.Concat(rest)).ToArray();
    }

    /// <summary>Copies an annotation 12 px down-right; a copied step takes the next number.</summary>
    public static Annotation Duplicate(Annotation annotation, IReadOnlyList<Annotation> annotations) => GeometryUtil.Move(annotation, new Vector(12, 12)) with
    {
        Id = Guid.NewGuid(),
        Number = annotation.Kind == ToolKind.Step ? annotations.Append(annotation).Where(a => a.Kind == ToolKind.Step).Max(a => a.Number) + 1 : annotation.Number
    };
}
