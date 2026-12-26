using OpenCvSharp;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Core;

// The lower-right Ritual badge belongs to the whole reward. Its shape stays the same when
// the game changes it from gold to grey. GameView has already normalised the scale to 1440p.
internal static class DeferBadge
{
    // Schematic of the loop, outer arcs and fork. Match brightness contrast, independent of tint.
    private static readonly byte[] Shape = System.Text.Encoding.ASCII.GetBytes(
        ".........XXXX........." +
        "........XX..XX........" +
        "........XX..XXXX......" +
        "........XX..XX.XX....." +
        "...XXX...XXXX...XXX..." +
        "..XX.XX...XX...XX.XX.." +
        "..X..XX........XX..X.." +
        ".XX.XXXX..XX..XXXX.XX." +
        ".X..XX.XXXXXXX..XX..X." +
        "XX..XX.XX...XX..XX..XX" +
        "XX..XX.XX...XX..XX..XX" +
        "XX..XXXX.X..X.XXXX..XX" +
        "XX..XXX..XXXX..XXX..XX" +
        "XX..XX....XX....XX..XX" +
        "XX..XX.XX.XX.XX.XX..XX" +
        ".X..XX.XX.XX.XX.XX..X." +
        ".XX.XX..XXXXX...XX.XX." +
        "..X.XX...XXXX...XX.X.." +
        "..XXXX....XX....XXXX.." +
        "...XXX....XX....XXX..." +
        "....XX....XX....XX...." +
        ".....XX...XX...XX....." +
        "......XX..XX..XX......"
    );

    public static void Read(Mat frame, Label[] labels)
    {
        using var badge = Mat.FromPixelData(23, 22, MatType.CV_8UC1, Shape);
        using var gray = new Mat();
        using var scores = new Mat();
        for (int i = 0; i < labels.Length; i++)
        {
            var label = labels[i];
            var box = label.Bounds;
            if (label.Defer == DeferState.None || box.Width < 32 || box.Height < 32 ||
                box.X < 0 || box.Y < 0 || box.Right > frame.Width || box.Bottom > frame.Height)
                continue;

            using var corner = new Mat(frame, new Rect(box.Right - 32, box.Bottom - 32, 32, 32));
            Cv2.CvtColor(corner, gray, ColorConversionCodes.BGR2GRAY);
            Cv2.MatchTemplate(gray, badge, scores, TemplateMatchModes.CCoeffNormed);
            Cv2.MinMaxLoc(scores, out _, out double match);
            // Allow a few pixels of grid drift. Ordinary item corners score below .25, badges above .60.
            var state = match < .45 ? DeferState.New
                : Warning(frame, box) ? DeferState.Expiring : DeferState.Deferred;
            labels[i] = label with { Defer = state };
        }
    }

    // A warning is a narrow red band on multiple sides. Compare to the interior to reject
    // red ground, and leave the corners out so sockets and the badge cannot dominate.
    private static bool Warning(Mat frame, Box box)
    {
        bool Edge(int x, int y, int dx, int dy, int length)
        {
            int hits = 0;
            for (int i = 1; i <= 12; i++)
            {
                int px = x + dy * (i * length / 13), py = y + dx * (i * length / 13);
                var inside = frame.At<Vec3b>(py + dy * 8, px + dx * 8);
                for (int d = 0; d < 6; d++)
                {
                    var p = frame.At<Vec3b>(py + dy * d, px + dx * d);
                    if (p.Item2 > 55 && p.Item2 > 2 * p.Item1 && p.Item2 > 1.6 * p.Item0 &&
                        p.Item2 - p.Item1 > inside.Item2 - inside.Item1 + 24)
                    {
                        hits++;
                        break;
                    }
                }
            }
            return hits >= 7;
        }

        int sides = 0;
        if (Edge(box.X, box.Y, 0, 1, box.Width)) sides++;
        if (Edge(box.Right - 1, box.Bottom - 1, 0, -1, box.Width)) sides++;
        if (Edge(box.X, box.Y, 1, 0, box.Height)) sides++;
        if (Edge(box.Right - 1, box.Bottom - 1, -1, 0, box.Height)) sides++;
        return sides >= 3;
    }
}
