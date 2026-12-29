using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Core;

// Control-thread state. Keeping all prices separate from the display mask is
// what lets a glance hide and restore them even when a follow is in flight.
public sealed class QuickPriceVisibility
{
    private Box[] hidden = [];
    private bool hasQuick;

    public bool SetQuick(Box[] next)
    {
        hasQuick = true;
        if (hidden.AsSpan().SequenceEqual(next)) return false;
        hidden = next;
        return true;
    }

    public void SetFollow(Box[]? next)
    {
        if (next is null) Reset(); // a different kind of window
        else if (!hasQuick) hidden = next; // only before the first quick capture
    }

    public Label[] Apply(Label[] labels) => hidden.Length == 0
        ? labels : labels.Where(l => !hidden.Contains(l.Bounds)).ToArray();

    public void Reset()
    {
        hidden = [];
        hasQuick = false;
    }
}
