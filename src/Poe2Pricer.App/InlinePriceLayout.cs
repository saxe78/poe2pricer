namespace Poe2Pricer.App;

// Physical layout is independent of WPF. Draw the orb and price on one plate
// anchored to the item's bottom centre. Uniformly fit narrow one-cell items.
internal readonly record struct InlinePriceLayout(double X, double Y, double Width,
    double Height, double Scale, double TextX, double TextY, double OrbX, double OrbY, double OrbSize)
{
    public static InlinePriceLayout Fit(double x, double y, double itemWidth, double itemHeight,
        double textWidth, double textHeight, bool hasOrb)
    {
        const double padding = 5, verticalPad = 3, gap = 4, inset = 2;
        double orb = hasOrb ? 18 : 0;
        double lead = hasOrb ? orb + gap : 0;
        double width = 2 * padding + lead + textWidth;
        double height = Math.Max(textHeight, orb) + 2 * verticalPad;
        double scale = Math.Min(1, Math.Min(Math.Max(0, itemWidth - 2 * inset) / width,
            Math.Max(0, itemHeight - 2 * inset) / height));
        return new(x + (itemWidth - width * scale) / 2, y + itemHeight - inset - height * scale,
            width, height, scale, padding + lead, (height - textHeight) / 2,
            padding, (height - orb) / 2, orb);
    }
}
