using OpenCvSharp;

namespace Poe2Pricer.Core;

// Screen-only, cheap visibility check. The game draws a translucent dark
// background behind a tooltip. Compare the stock's stable colours near the
// price plate to the last uncovered reading; ignore the yellow cell outline.
// No tooltip OCR, catalogue matching, market request or popup-size assumption
// is needed on the fast capture path.
public sealed class SeerQuickMask
{
    private const int Samples = 20;
    private const int Width = SeerLocator.Columns * Samples;
    private const int Height = SeerLocator.Rows * Samples;
    private readonly Vec3b[] pixels;
    private SeerQuickMask(Vec3b[] pixels) => this.pixels = pixels;

    public static SeerQuickMask Capture(Mat bgr, FavoursGrid grid)
    {
        using var area = new Mat(bgr, grid.Bounds.Rect());
        using var reduced = new Mat();
        Cv2.Resize(area, reduced, new Size(Width, Height), 0, 0, InterpolationFlags.Area);
        reduced.GetArray(out Vec3b[] data);
        return new(data);
    }

    private static int Max(Vec3b p) => Math.Max(p.Item0, Math.Max(p.Item1, p.Item2));
    private static bool Blue(Vec3b p) => p.Item0 >= 28 && p.Item0 >= p.Item1 + 8 && p.Item0 >= p.Item2 + 8;

    private static bool Darkened(Vec3b a, Vec3b b)
    {
        int from = Max(a), to = Max(b);
        return from >= 28 && from - to >= 13 && to <= from * .66;
    }

    public bool IsCovered(SeerQuickMask reference, ItemMatch item)
    {
        int bottom = (item.Row + item.Rows) * Samples;
        int middle = item.Column * Samples + item.Columns * Samples / 2;
        int left = Math.Max(item.Column * Samples + 2, middle - 13);
        int right = Math.Min((item.Column + item.Columns) * Samples - 2, middle + 13);
        // Main band above the price includes item art, but excludes the old
        // label itself and selection borders. A darkening over a substantial
        // part is evidence of a tooltip, not a brighter controller highlight.
        int eligible = 0, dark = 0;
        for (int y = bottom - 14; y < bottom - 6; y++)
        for (int x = left; x < right; x++)
        {
            int i = y * Width + x;
            var a = reference.pixels[i];
            if (Max(a) < 28) continue;
            eligible++;
            if (Darkened(a,pixels[i])) dark++;
        }
        if (dark >= 8 && dark >= eligible * .24) return true;

        // Also test the lower, price-level band for blue inventory ground
        // which has darkened. Avoid the neutral white digits in screen
        // recordings and the controller's outline/caret at the outer edges.
        int blue = 0, blueDark = 0;
        for (int y = bottom - 8; y < bottom - 2; y++)
        for (int x = left; x < right; x++)
        {
            int i = y * Width + x;
            var a = reference.pixels[i];
            if (!Blue(a)) continue;
            blue++;
            if (Darkened(a,pixels[i])) blueDark++;
        }
        return blueDark >= 7 && blueDark >= blue * .34;
    }

    public Box[] Hidden(SeerQuickMask reference, IReadOnlyList<ItemMatch> known) =>
        known.Where(i => IsCovered(reference,i)).Select(i => i.Bounds).ToArray();

    // The tab may be darkened or covered by an item tooltip. Keep a known
    // shop only when at least one item is genuinely covered AND two distinct
    // previously recognised uniques still have matching visible artwork.
    // Comparing the bright interior excludes blank cells, selection borders
    // and the price plate; normal merchants cannot inherit a cached overlay
    // just because their frame is identical.
    public bool ConfirmsCoveredTab(SeerQuickMask reference, IReadOnlyList<ItemMatch> known)
    {
        if (!known.Any(i => IsCovered(reference, i))) return false;
        var matching = known.Where(i => !i.Uncertain && !IsCovered(reference, i) && MatchesArt(reference, i))
            .Select(i => i.CatalogId).Distinct().Take(2).Count();
        return matching >= 2;
    }

    private bool MatchesArt(SeerQuickMask reference, ItemMatch item)
    {
        int left = item.Column * Samples + 3, right = (item.Column + item.Columns) * Samples - 3;
        int top = item.Row * Samples + 3, bottom = (item.Row + item.Rows) * Samples - 6;
        int useful = 0, matching = 0;
        for (int y = top; y < bottom; y++)
        for (int x = left; x < right; x++)
        {
            int index = y * Width + x;
            var a = reference.pixels[index];
            if (Max(a) < 45) continue;
            useful++;
            var b = pixels[index];
            if (Math.Abs(a.Item0 - b.Item0) <= 24 &&
                Math.Abs(a.Item1 - b.Item1) <= 24 &&
                Math.Abs(a.Item2 - b.Item2) <= 24) matching++;
        }
        return useful >= 20 && matching >= useful * .80;
    }

    // Never learn the appearance of a tooltip over an already known item.
    // Copy only the footprints of newly/confidently recognised rewards.
    public SeerQuickMask ReferenceFor(SeerQuickMask reference,
        IReadOnlyList<ItemMatch> old, IReadOnlyList<ItemMatch> current)
    {
        Vec3b[]? changed = null;
        foreach (var item in current)
        {
            if (old.Any(i => i.Bounds == item.Bounds && i.CatalogId == item.CatalogId && !i.Uncertain))
                continue;
            changed ??= (Vec3b[])reference.pixels.Clone();
            for (int row = item.Row * Samples; row < (item.Row + item.Rows) * Samples; row++)
            {
                int start = row * Width + item.Column * Samples;
                Array.Copy(pixels, start, changed, start, item.Columns * Samples);
            }
        }
        return changed is null ? reference : new(changed);
    }
}
