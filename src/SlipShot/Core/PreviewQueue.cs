using System;
using System.Collections.Generic;
using System.Linq;

namespace SlipShot.Core;

// Visible preview cards, oldest first. The newest is shown at the bottom and older cards shift up.
public sealed class PreviewQueue<T> where T : class
{
    public const int Capacity = 3;
    private readonly List<T> items = new();
    public IReadOnlyList<T> Items => items;
    public T? Newest => items.Count > 0 ? items[^1] : null;

    // Adds the newest item and returns the oldest ones pushed past capacity. A busy (dragging)
    // item is never retired, so the stack may briefly exceed capacity rather than break a drag.
    public List<T> Push(T item, Func<T, bool> busy)
    {
        ArgumentNullException.ThrowIfNull(item);
        items.Remove(item);
        items.Add(item);
        var retired = new List<T>();
        while (items.Count > Capacity && Take(items.Count - 1, busy) is T old) retired.Add(old);
        return retired;
    }

    // Retires the oldest idle item first, e.g. to make image memory available for a new capture.
    public T? RetireOldest(Func<T, bool> busy) => Take(items.Count, busy);

    public bool Remove(T item) => items.Remove(item);

    public List<T> Clear()
    {
        var all = items.ToList();
        items.Clear();
        return all;
    }

    private T? Take(int within, Func<T, bool> busy)
    {
        int index = items.FindIndex(0, within, item => !busy(item));
        if (index < 0) return null;
        T old = items[index];
        items.RemoveAt(index);
        return old;
    }
}
