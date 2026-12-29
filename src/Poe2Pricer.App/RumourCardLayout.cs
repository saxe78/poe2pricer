namespace Poe2Pricer.App;

// Geometry in reference pixels. Text is measured separately by WPF.
internal static class RumourCardLayout
{
    public const double Margin = 4, Gap = 12, Preferred = 620, Maximum = 850, Minimum = 300;

    public static (double X, double Width, double Available) Horizontal(double panelLeft, double panelRight,
        double viewLeft, double viewRight)
    {
        double left = Math.Max(0, Math.Min(viewRight, panelLeft - Gap) - viewLeft);
        double right = Math.Max(0, viewRight - Math.Max(viewLeft, panelRight + Gap));
        bool useLeft = left >= Preferred || left >= right;
        double available = useLeft ? left : right;
        if (available < Minimum)
        {
            // On a narrow window, prefer visibility over an off-screen card.
            double width = Math.Min(Preferred, viewRight - viewLeft);
            return (useLeft ? viewLeft : viewRight - width, width, width);
        }
        available = Math.Min(Maximum, available);
        double preferred = Math.Min(Preferred, available);
        double x = useLeft ? Math.Min(viewRight, panelLeft - Gap) - preferred : Math.Max(viewLeft, panelRight + Gap);
        return (x, preferred, available);
    }

    public static double Top(double preferred, double height, double viewTop, double viewBottom) =>
        Math.Clamp(preferred, viewTop, Math.Max(viewTop, viewBottom - height));

    public static double Fit(double height, double available) =>
        height <= available || height <= 0 ? 1 : Math.Max(0, available / height);

    public static double RowHeight(double title, double details, double note, double badge) =>
        Math.Max(title, badge) + (details > 0 ? 3 + details : 0) + (note > 0 ? 3 + note : 0) + 12;
}
