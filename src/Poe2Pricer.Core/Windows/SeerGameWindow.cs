using OpenCvSharp;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Core;

// Read-only recognition of the Nameless Seer's 12×11 gift grid.
public sealed class SeerGameWindow(Pipeline pipeline) : IGameWindow
{
    private Pipeline Pipeline => pipeline;
    public WindowProfile Profile { get; } = new("Seer", AutoSwitch.Seer);

    public bool IsThere(GameCapture.Frame frame) => pipeline.Seer.Locate(frame.Image) is not null;

    public Task<IOpenWindow?> LookAsync(GameCapture.Frame frame, LookContext context)
    {
        if (pipeline.Seer.Locate(frame.Image) is not { } grid)
            return Task.FromResult<IOpenWindow?>(null);
        var popups = pipeline.Occluders.Detect(frame.Image, grid, frame.Popup, frame.TextSize);
        var (items, unassigned) = Read(frame, grid, popups, context);
        // A normal shop without unique rewards should not displace the existing tooltip window.
        if (items.Length == 0) return Task.FromResult<IOpenWindow?>(null);
        var observed = SeerStockObservation.Capture(frame.Image, grid);
        var quick = SeerQuickMask.Capture(frame.Image, grid);
        return Task.FromResult<IOpenWindow?>(new Open(this, grid, observed, observed, quick, [], items, popups, unassigned));
    }

    private (ItemMatch[] Items, int Unassigned) Read(GameCapture.Frame frame, FavoursGrid grid,
        Occluder[] popups, LookContext context)
    {
        var scan = pipeline.Recognizer.Recognize(frame.Image, grid, SeerLocator.Columns, SeerLocator.Rows, uniquesOnly: true);
        var visible = scan.WithoutOccluded(popups);
        var items = visible.Items.Where(i => pipeline.Corners.AtSeerUnique(frame.Image, i.Bounds)).ToArray();
        context.Log($"Seer grid {grid.AnchorScore:F2}, {items.Length} unique items ({items.Count(i => !i.Uncertain)} certain), {scan.UnassignedCells} unassigned cells");
        return (items, scan.UnassignedCells);
    }

    private sealed record Open(SeerGameWindow Kind, FavoursGrid Grid, SeerStockObservation Last,
        SeerStockObservation Reference, SeerQuickMask QuickReference, Box[] Hidden, ItemMatch[] Known, Occluder[] Popups, int Unassigned) : IOpenWindow
    {
        public IGameWindow Window => Kind;
        public Box? GlanceArea => Kind.Pipeline.Seer.LookArea(Grid);

        // A controller highlight is not an inventory change. Never invalidate
        // the whole overlay when the focus moves to another cell.
        public Glance Glance(Mat image, PriceBook? ready, LookContext context)
        {
            if (!Kind.Pipeline.Seer.StillThere(image, Grid, QuickReference, Known))
                return new Glance.Gone("Seer shop closed");
            // Report the actual mask on EVERY fast capture; this also restores
            // the cached labels as soon as a tooltip has moved away.
            var current = SeerQuickMask.Capture(image, Grid);
            return new Glance.PriceMask(current.Hidden(QuickReference, Known));
        }

        public Task<IOpenWindow?> FollowAsync(GameCapture.Frame frame, LookContext context)
        {
            if (!Kind.Pipeline.Seer.StillThere(frame.Image, Grid, QuickReference, Known))
                return Task.FromResult<IOpenWindow?>(null);
            var current = SeerStockObservation.Capture(frame.Image, Grid);
            var popups = Kind.Pipeline.Occluders.Detect(frame.Image, Grid, frame.Popup, frame.TextSize);
            ItemMatch[] fresh = [];
            int unassigned = Unassigned;
            if (current.NeedsRead(Last, Grid, Known, Popups, popups))
                (fresh, unassigned) = Kind.Read(frame, Grid, popups, context);
            var kept = current.Merge(Last, Known, fresh, popups);
            var quick = SeerQuickMask.Capture(frame.Image, Grid);
            var reference = quick.ReferenceFor(QuickReference, Known, kept);
            return Task.FromResult<IOpenWindow?>(this with
            { Last = current, Reference = current.ReferenceFor(Reference, Known, kept), QuickReference = reference,
              Hidden = quick.Hidden(reference, kept), Known = kept, Popups = popups, Unassigned = unassigned });
        }

        public async Task<Picture> LabelAsync(GameCapture.Frame frame, Task<PriceBook> prices, LookContext context)
        {
            var book = await prices;
            var settings = context.Settings;
            // Compute the most valuable reward over the whole stock even when a
            // tooltip temporarily covers a price plate.
            var labels = Labels.ForSeer(Known, book,
                Labels.FloorInDivine(settings.FloorValue, settings.FloorUnit, book), settings.PriceUnit);
            int priced = labels.Count(l => l.Text is not null && !Hidden.Contains(l.Bounds));
            return new Picture(this, labels, null,
                Texts.Get("SeerStatus", Texts.Count("Items", Known.Length), Texts.Count("Prices", priced), book.League),
                $"Seer: {Known.Length} recognised unique items, {priced} prices",
                new { Window = "seer", Grid, Items = Known, Labels = labels, Hidden, UnassignedCells = Unassigned }, PriceMask: Hidden);
        }
    }
}
