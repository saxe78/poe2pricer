using OpenCvSharp;

namespace Poe2Pricer.Core;

// A snapshot of the interior of the vendor grid. The controller's yellow
// selection is drawn along cell edges, so a cell's boundary (and the small
// caret and price) is NEVER part of this inventory-change test.
public sealed class SeerStockObservation
{
    private const int Samples = 12, InnerStart = 3, InnerEnd = 9;
    private const int InnerCount = (InnerEnd - InnerStart) * (InnerEnd - InnerStart);
    private static readonly int Count = SeerLocator.Columns * SeerLocator.Rows;
    private readonly bool[] empty;
    private readonly byte[][] cores;

    private SeerStockObservation(bool[] empty, byte[][] cores)
    {
        this.empty = empty;
        this.cores = cores;
    }

    public static SeerStockObservation Capture(Mat bgr, FavoursGrid grid)
    {
        using var area = new Mat(bgr, grid.Bounds.Rect());
        using var reduced = new Mat();
        Cv2.Resize(area, reduced, new Size(SeerLocator.Columns * Samples, SeerLocator.Rows * Samples),
            0, 0, InterpolationFlags.Area);
        var blank = new bool[Count];
        var cores = new byte[Count][];
        for (int row = 0; row < SeerLocator.Rows; row++)
        for (int col = 0; col < SeerLocator.Columns; col++)
        {
            int index = row * SeerLocator.Columns + col;
            var pixels = cores[index] = new byte[InnerCount];
            int i = 0, colour = 0, bright = 0, light = 0;
            for (int y = InnerStart; y < InnerEnd; y++)
            for (int x = InnerStart; x < InnerEnd; x++)
            {
                var p = reduced.At<Vec3b>(row * Samples + y, col * Samples + x);
                if (ItemGround.Any(p)) colour++;
                if (Math.Max(p.Item0, Math.Max(p.Item1, p.Item2)) > 65) bright++;
                byte gray = (byte)Math.Round(.114 * p.Item0 + .587 * p.Item1 + .299 * p.Item2);
                pixels[i++] = gray;
                light += gray;
            }
            // Require a DARK, nearly achromatic interior before saying an item
            // has disappeared. Merely brighter or highlighted is not empty.
            blank[index] = colour < InnerCount * .17 && bright < InnerCount * .11
                && light < InnerCount * 33;
        }
        return new(blank, cores);
    }

    public static IEnumerable<int> Cells(ItemMatch item)
    {
        for (int row = item.Row; row < item.Row + item.Rows; row++)
        for (int col = item.Column; col < item.Column + item.Columns; col++)
            yield return row * SeerLocator.Columns + col;
    }

    public bool Empty(int cell) => empty[cell];

    public bool Empty(ItemMatch item) => Cells(item).All(Empty);

    // Strong evidence that the art, not just lighting/focus, changed. Compare
    // grey structure and absolute change; tolerance deliberately excludes subtle
    // highlights as a reason to re-read. Unknown or covered places are handled
    // independently by the caller.
    public bool DifferentArt(SeerStockObservation before, ItemMatch item)
    {
        var cells = Cells(item).ToArray();
        double sumA = 0, sumB = 0, aa = 0, bb = 0, ab = 0, delta = 0;
        int n = 0;
        foreach (int cell in cells)
        for (int i = 0; i < InnerCount; i++)
        {
            double a = before.cores[cell][i], b = cores[cell][i];
            sumA += a; sumB += b; aa += a * a; bb += b * b; ab += a * b;
            delta += Math.Abs(a - b); n++;
        }
        if (n == 0 || delta / n < 21) return false;
        double spread = (aa - sumA * sumA / n) * (bb - sumB * sumB / n);
        return spread <= 1e-6 || (ab - sumA * sumB / n) / Math.Sqrt(spread) < .72;
    }

    private static Box Cell(FavoursGrid grid, int cell) =>
        FavoursLocator.CellBox(grid, cell % SeerLocator.Columns, cell / SeerLocator.Columns, 1, 1);

    public static bool Covered(ItemMatch item, IEnumerable<Occluder> popups) =>
        popups.Any(p => p.Bounds.Overlaps(item.Bounds, 4));

    // The entire stock is static while the Seer is open. Read only newly
    // occupied/uncovered cells or actual changes on known item art; never an
    // ordinary cursor movement. Even a re-read cannot wipe the cached prices.
    public bool NeedsRead(SeerStockObservation before, FavoursGrid grid, IReadOnlyList<ItemMatch> known,
        IReadOnlyList<Occluder> oldPopups, IReadOnlyList<Occluder> popups)
    {
        if (known.Any(i => !Covered(i,popups) && !Empty(i)
            && (Covered(i,oldPopups) || DifferentArt(before,i))))
            return true;
        var recognised = known.SelectMany(Cells).ToHashSet();
        for (int cell = 0; cell < Count; cell++)
        {
            if (recognised.Contains(cell) || empty[cell]) continue;
            var box = Cell(grid, cell);
            if (popups.Any(p => p.Bounds.Overlaps(box,4))) continue;
            if (before.empty[cell] || oldPopups.Any(p => p.Bounds.Overlaps(box,4)))
                return true;
        }
        return false;
    }

    // Retain confident names at unchanged positions even when a selected item
    // is temporarily misread. Drop only a truly empty, uncovered footprint.
    // A replacement of the same footprint must be confidently recognised and
    // corroborated by a real art change, not a cursor/tooltip.
    public ItemMatch[] Merge(SeerStockObservation before, IReadOnlyList<ItemMatch> known,
        IReadOnlyList<ItemMatch> fresh, IReadOnlyList<Occluder> popups)
    {
        var kept = known.Where(i => Covered(i,popups) || !Empty(i)).ToList();
        foreach (var candidate in fresh)
        {
            if (Covered(candidate,popups) || Empty(candidate)) continue;
            var overlapping = kept.Where(i => i.Bounds.Intersects(candidate.Bounds)).ToArray();
            if (overlapping.Length == 0)
            {
                kept.Add(candidate);
                continue;
            }
            if (overlapping.Length != 1) continue;
            var old = overlapping[0];
            if (old.Bounds != candidate.Bounds) continue;
            if (candidate.Uncertain) continue;
            if (old.Uncertain || old.CatalogId != candidate.CatalogId && candidate.Score >= .80
                && !Covered(old,popups) && DifferentArt(before,old))
            {
                kept.Remove(old);
                kept.Add(candidate);
            }
        }
        return kept.OrderBy(i => i.Row).ThenBy(i => i.Column).ToArray();
    }

    // Preserve names even under a tooltip. Only the small part of the item
    // where its price is drawn needs to be clear; other items never disappear.
    public static Box PriceSpot(ItemMatch item)
    {
        var b = item.Bounds;
        int width = Math.Min(104, b.Width), height = Math.Min(34,b.Height);
        return new Box(b.X + (b.Width-width)/2, b.Bottom-height, width, height);
    }

    // The generic tooltip detector can overestimate a controller tooltip's
    // bottom by several rows (its transparent body has no obvious border).
    // Corroborate overlap with the actual change to the bottom-row item art.
    // The reference is from the last confident reading of that item, not a
    // preceding frame which might itself contain the same tooltip.
    public bool PriceCovered(SeerStockObservation reference, ItemMatch item,
        IReadOnlyList<Occluder> popups)
    {
        if (!popups.Any(p => p.Bounds.Overlaps(PriceSpot(item), 4))) return false;
        int row = item.Row + item.Rows - 1;
        for (int col = item.Column; col < item.Column + item.Columns; col++)
        {
            int cell = row * SeerLocator.Columns + col;
            var a = reference.cores[cell];
            var b = cores[cell];
            int delta = 0, changed = 0;
            for (int n = 0; n < InnerCount; n++)
            {
                int difference = Math.Abs(a[n] - b[n]);
                delta += difference;
                if (difference >= 14) changed++;
            }
            if (delta >= InnerCount * 8 && changed >= InnerCount * .20)
                return true;
        }
        return false;
    }

    // Keep the unobstructed art reference for unchanged cached items. Newly
    // recognised and replaced items take their current (uncovered) art.
    public SeerStockObservation ReferenceFor(SeerStockObservation reference,
        IReadOnlyList<ItemMatch> old, IReadOnlyList<ItemMatch> current)
    {
        var blank = (bool[])reference.empty.Clone();
        var patterns = (byte[][])reference.cores.Clone();
        foreach (var item in current)
        {
            if (old.Any(i => i.Bounds == item.Bounds && i.CatalogId == item.CatalogId && !i.Uncertain))
                continue;
            foreach (var cell in Cells(item))
            {
                blank[cell] = empty[cell];
                patterns[cell] = cores[cell];
            }
        }
        return new(blank, patterns);
    }

    public ItemMatch[] Visible(SeerStockObservation reference, IReadOnlyList<ItemMatch> known,
        IReadOnlyList<Occluder> popups) =>
        known.Where(i => !Empty(i) && !PriceCovered(reference,i,popups)).ToArray();
}
