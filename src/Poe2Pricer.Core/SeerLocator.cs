using OpenCvSharp;

namespace Poe2Pricer.Core;

// The controller gift shop uses twelve columns and ELEVEN rows, unlike Favours.
// Detect the frame and search button, then positively identify the single,
// centered gift tab. Ordinary vendors share the frame, but have extra tabs and
// controller page buttons. No localized text is involved. All values below are measured from the supplied
// cropped fixture (cell pitch 68.55 pixels). The game image is already normalised
// to its reference height by GameView; a small scale search tolerates resampling.
public sealed class SeerLocator : IDisposable
{
    public const int Columns = 12, Rows = 11;
    private const double Cell = 68.55;
    private const int GridX = 72, GridY = 112;
    private static readonly Point LeftAt = new(54, 19), RightAt = new(850, 19), SearchAt = new(254, 884);
    private static readonly double[] Scales = [1.025, 1, 1.05, .975, 1.075, .95, 1.10, .90, 1.15];
    private readonly Mat left, right, search;
    private const double Minimum = .76;

    public SeerLocator(string uiDirectory)
    {
        left = Anchor.Load(uiDirectory, "seer-corner-left.png");
        right = Anchor.Load(uiDirectory, "seer-corner-right.png");
        search = Anchor.Load(uiDirectory, "seer-search.png");
    }

    private static Point Offset(Point from, Point to, double scale) =>
        new((int)Math.Round((to.X - from.X) * scale), (int)Math.Round((to.Y - from.Y) * scale));

    private static Mat Sized(Mat piece, double scale)
    {
        var result = new Mat();
        Cv2.Resize(piece, result, new Size(Math.Max(1, (int)Math.Round(piece.Width * scale)),
            Math.Max(1, (int)Math.Round(piece.Height * scale))), 0, 0,
            scale < 1 ? InterpolationFlags.Area : InterpolationFlags.Cubic);
        return result;
    }

    private static (Point At, double Score) Near(Mat gray, Mat piece, Point expected, double scale, int radius)
    {
        using var template = Sized(piece, scale);
        var band = new Rect(expected.X - radius, expected.Y - radius,
            template.Width + 2 * radius, template.Height + 2 * radius)
            .Intersect(new Rect(0, 0, gray.Width, gray.Height));
        if (band.Width < template.Width || band.Height < template.Height)
            return (expected, 0);
        using var part = new Mat(gray, band);
        using var scores = new Mat();
        Cv2.MatchTemplate(part, template, scores, TemplateMatchModes.CCoeffNormed);
        Cv2.MinMaxLoc(scores, out _, out double score, out _, out Point at);
        return (new Point(band.X + at.X, band.Y + at.Y), score);
    }

    public FavoursGrid? Locate(Mat bgr)
    {
        if (bgr.Width < 750 || bgr.Height < 800)
            return null;
        using var gray = new Mat();
        Cv2.CvtColor(bgr, gray, ColorConversionCodes.BGR2GRAY);
        using var coarse = new Mat();
        Cv2.Resize(gray, coarse, new Size(), .5, .5, InterpolationFlags.Area);
        FavoursGrid? best = null;
        foreach (double scale in Scales)
        {
            // Search only the left corner first: cheap half-resolution pass.
            // Verify the other two anchors at the measured relative offsets.
            using var template = Sized(left, scale * .5);
            int maxX = coarse.Width - (int)Math.Ceiling((RightAt.X - LeftAt.X + right.Width) * scale * .5);
            int maxY = coarse.Height - (int)Math.Ceiling((SearchAt.Y - LeftAt.Y + search.Height) * scale * .5);
            if (maxX < 0 || maxY < 0) continue;
            using var band = new Mat(coarse, new Rect(0, 0, Math.Min(coarse.Width, maxX + template.Width),
                Math.Min(coarse.Height, maxY + template.Height)));
            if (band.Width < template.Width || band.Height < template.Height) continue;
            using var scores = new Mat();
            Cv2.MatchTemplate(band, template, scores, TemplateMatchModes.CCoeffNormed);
            // A similar corner elsewhere (e.g. the inventory) may score higher.
            for (int n = 0; n < 3; n++)
            {
                Cv2.MinMaxLoc(scores, out _, out double score, out _, out Point at);
                if (score < .72) break;
                Cv2.Rectangle(scores, new Rect(Math.Max(0, at.X - 10), Math.Max(0, at.Y - 10),
                    Math.Min(scores.Width, at.X + 11) - Math.Max(0, at.X - 10),
                    Math.Min(scores.Height, at.Y + 11) - Math.Max(0, at.Y - 10)), Scalar.All(-1), -1);
                var l = Near(gray, left, new Point(at.X * 2, at.Y * 2), scale, 5);
                if (l.Score < Minimum) continue;
                var r = Near(gray, right, l.At + Offset(LeftAt, RightAt, scale), scale, 20);
                var s = Near(gray, search, l.At + Offset(LeftAt, SearchAt, scale), scale, 20);
                if (r.Score < Minimum || s.Score < Minimum) continue;
                double sx = (r.At.X - l.At.X) / (double)(RightAt.X - LeftAt.X);
                double sy = (s.At.Y - l.At.Y) / (double)(SearchAt.Y - LeftAt.Y);
                if (sx < .88 || sx > 1.17 || sy < .88 || sy > 1.17 || Math.Abs(sx - sy) > .018
                    || Math.Abs(r.At.Y - l.At.Y) > 4 || Math.Abs(s.At.X - l.At.X - (SearchAt.X - LeftAt.X) * sx) > 6)
                    continue;
                double actualScale = (sx + sy) / 2;
                double cell = Cell * actualScale;
                var start = l.At + Offset(LeftAt, new Point(GridX, GridY), actualScale);
                var bounds = new Box(start.X, start.Y, (int)Math.Round(Columns * cell), (int)Math.Round(Rows * cell));
                if (bounds.X < 0 || bounds.Y < 0 || bounds.Right > bgr.Width || bounds.Bottom > bgr.Height)
                    continue;
                // The three frame anchors alone also match a normal merchant.
                // A single centered active tab is required before accepting it.
                double confidence = (l.Score + r.Score + s.Score) / 3;
                if (confidence > (best?.AnchorScore ?? 0))
                {
                    var candidate = new FavoursGrid(UiMode.Controller, bounds, cell, confidence);
                    if (HasGiftTab(bgr, candidate))
                        best = candidate;
                }
            }
            if (best?.AnchorScore >= .94) break;
        }
        return best;
    }

    // The Seer's only tab (-1-) is centered on the 12-column grid. Sample a
    // horizontal strip through the body of that tab, not the localized title
    // or the grid. Ordinary shops have illuminated tabs/buttons on either
    // side, including "Buyback". Normalize to the reference pitch so a few
    // pixels of anchor error and UI resampling do not change the decision.
    public static bool HasGiftTab(Mat bgr, FavoursGrid grid)
    {
        const int width = 420, height = 24, center = width / 2;
        double scale = grid.CellSize / Cell;
        double cx = grid.Bounds.X + grid.Bounds.Width / 2.0;
        if (!double.IsFinite(scale) || scale <= 0) return false;
        int left = (int)Math.Round(cx - width / 2.0 * scale);
        int right = (int)Math.Round(cx + width / 2.0 * scale);
        int top = (int)Math.Round(grid.Bounds.Y - 32 * scale);
        int bottom = (int)Math.Round(grid.Bounds.Y - 8 * scale);
        if (left < 0 || top < 0 || right > bgr.Width || bottom > bgr.Height ||
            right <= left || bottom <= top)
            return false; // cropped or hidden header: no positive identification
        using var cut = new Mat(bgr, new Rect(left, top, right-left, bottom-top));
        using var gray = new Mat();
        Cv2.CvtColor(cut, gray, ColorConversionCodes.BGR2GRAY);
        using var normalized = new Mat();
        Cv2.Resize(gray, normalized, new Size(width, height), 0, 0, InterpolationFlags.Area);
        normalized.GetArray(out byte[] pixels);

        // Median luminance of the middle 36 pixels, excluding the dark edges.
        // The active tab has a filled brass body; a blank or covered strip
        // cannot serve as a positive match.
        var middle = new byte[36 * height];
        for (int y = 0; y < height; y++)
            Array.Copy(pixels, y * width + center - 18, middle, y * 36, 36);
        Array.Sort(middle);
        double active = middle[middle.Length / 2];
        if (active < 35) return false;

        // A tab/button produces a sustained band of lighter columns. Look
        // beyond the single tab's ~60 px width, leaving margin for resampling.
        // At this height the background's ornamentation remains dark. Use
        // relative brightness so different monitor gamma is tolerated.
        double threshold = Math.Max(25, active * .58);
        bool BrightColumn(int x)
        {
            int lit = 0;
            for (int y = 0; y < height; y++)
                if (pixels[y * width + x] >= threshold) lit++;
            return lit >= height * .55;
        }

        // Demand a filled centered tab, not merely a bright speck.
        int centralColumns = 0;
        for (int x = center - 21; x < center + 21; x++)
            if (BrightColumn(x)) centralColumns++;
        if (centralColumns < 34) return false;

        bool HasOtherTab(int from, int to)
        {
            int run = 0, total = 0;
            for (int x = from; x < to; x++)
            {
                if (BrightColumn(x))
                {
                    total++;
                    if (++run >= 12 || total >= 22) return true;
                }
                else run = 0;
            }
            return false;
        }
        return !HasOtherTab(10, center - 43) && !HasOtherTab(center + 43, width - 10);
    }

    // Subsequent glances also recheck the gift tab before keeping cached prices.
    private Point Expected(FavoursGrid grid, Point p) =>
        new Point(grid.Bounds.X, grid.Bounds.Y) + Offset(new Point(GridX, GridY), p, grid.CellSize / Cell);

    public Box LookArea(FavoursGrid grid)
    {
        double scale = grid.CellSize / Cell;
        return new Box(grid.Bounds.X - (int)Math.Ceiling(30 * scale) - 8,
            grid.Bounds.Y - (int)Math.Ceiling(100 * scale) - 8,
            grid.Bounds.Width + (int)Math.Ceiling(60 * scale) + 16,
            grid.Bounds.Height + (int)Math.Ceiling(180 * scale) + 16);
    }

    public bool StillThere(Mat bgr, FavoursGrid grid, SeerQuickMask? reference = null, IReadOnlyList<ItemMatch>? known = null)
    {
        bool giftTab = HasGiftTab(bgr, grid);
        if (!giftTab)
        {
            // A tooltip can cover the very tab that distinguishes a Seer from a
            // merchant. Only an already confirmed shop may survive that case,
            // and only while visible stock still matches its cached unique art.
            if (reference is null || known is null || grid.Bounds.X < 0 || grid.Bounds.Y < 0 ||
                grid.Bounds.Right > bgr.Width || grid.Bounds.Bottom > bgr.Height ||
                !SeerQuickMask.Capture(bgr, grid).ConfirmsCoveredTab(reference, known))
                return false;
        }
        double scale = grid.CellSize / Cell;
        // Two of three anchors suffice when a tooltip covers one corner.
        var templates = new[] { (left, LeftAt), (right, RightAt), (search, SearchAt) };
        int found = 0;
        foreach (var (piece, at) in templates)
        {
            var expected = Expected(grid, at);
            var band = new Rect(expected.X - 6, expected.Y - 6,
                (int)Math.Ceiling(piece.Width * scale) + 12, (int)Math.Ceiling(piece.Height * scale) + 12)
                .Intersect(new Rect(0, 0, bgr.Width, bgr.Height));
            if (band.Width < 5 || band.Height < 5) continue;
            using var crop = new Mat(bgr, band);
            using var gray = new Mat();
            Cv2.CvtColor(crop, gray, ColorConversionCodes.BGR2GRAY);
            if (Near(gray, piece, expected - band.TopLeft, scale, 5).Score >= .68)
                found++;
        }
        return found >= 2;
    }

    public void Dispose()
    {
        left.Dispose(); right.Dispose(); search.Dispose();
    }
}
