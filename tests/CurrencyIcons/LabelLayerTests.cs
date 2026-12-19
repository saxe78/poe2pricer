using System.IO;
using System.Text.Json;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows;
using Poe2Pricer.App;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Core;
using Poe2Pricer.Ui.ViewModels;
using Poe2Pricer.Ui.Views;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;

// Exercises the real WPF label layer without launching the overlay or capturing the game.
internal static class LabelLayerTests
{
    [STAThread]
    public static int Main()
    {
        int failures = 0;
        void Check(string name, bool pass)
        {
            Console.WriteLine($"{(pass ? "PASS" : "FAIL")} {name}");
            if (!pass)
                failures++;
        }

        var price = new Label(new Box(0, 0, 70, 70), "2.5 div", null, "div", Tier.Divine, true);
        foreach (var unit in new[] { "ex", "chaos" })
        {
            var normal = Render(price with { Unit = unit, Text = $"2.5 {unit}" });
            Check($"§1 {unit} uses a larger unframed icon", normal.Icon is { Width: 28, Height: 28 } && normal.Red == 0);
        }

        foreach (int side in new[] { 54, 64, 70 })
        {
            var cell = Render(price with { Bounds = new Box(0, 0, side, side) });
            Check($"§2 Divine fills one quarter of a {side}px slot", cell.Icon.Size == new Size(side / 2, side / 2));
            Check($"§2 A red border surrounds Divine at {side}px", cell.Framed());
            Check($"§3 The icon clears the stack and price at {side}px",
                cell.Icon.Left >= side / 2 - 3 && cell.Icon.Right <= side && cell.Icon.Top >= 0
                && cell.Icon.Top <= 3 && cell.PriceTop > cell.Icon.Bottom && cell.PriceTop < side);
        }

        var large = Render(price with { Bounds = new Box(0, 0, 140, 140) });
        Check("§3 A 2x2 item keeps a single-cell icon", large.Icon is { Width: 35, Height: 35 });
        var scaled = Render(price, 2);
        Check("§3 The overlay scales the icon and border together", scaled.Icon.Width == 70 && scaled.Framed(2));

        var row = price with { Bounds = new Box(0, 0, 110, 34), Row = true, AlignRight = true, Arrow = "▲" };
        var div = Render(row);
        Check("§4 A Divine row has a framed icon beside its arrow", div.Icon is { Width: 28, Height: 28, Left: > 16 } && div.Framed());
        var ex = Render(row with { Text = "1 ex", Unit = "ex", AlignRight = false, Arrow = null });
        Check("§4 A normal row keeps its left alignment", ex.Icon is { Width: 24, Left: 6 } && ex.Red == 0);
        var longPrice = Render(row with { Text = "~121.02 div", AlignRight = false });
        Check("§4 A long price and arrow fit the row", longPrice.Pixels[(17 * 160 + 110) * 4 + 3] == 0);
        Check("§5 A missing image has no frame", Render(price, images: false).Red == 0);
        Check("§5 A question mark has no orb", Render(price with { Text = null, Mark = "?" }).Icon.IsEmpty);
        Check("§5 The best price stays green", Render(price).Green > 0);
        var rune = Render(price with { Bounds = new Box(0, 0, 50, 40), Text = null, Frame = "neutral" });
        Check("§5 A rune marker stays 20 pixels wide", rune.Width == 20);

        var standard = Render(price, options: new Settings());
        Check("§6 Default Divine icon is 20 px and unframed", standard.Icon == new Rect(46, 4, 20, 20) && standard.Red == 0);
        var invalid = JsonSerializer.Deserialize<Settings>("""{"divineIconSize":999,"currencyIconSize":-5}""", JsonFiles.Options)!;
        Check("§6 Invalid sizes use the original size", Render(price, options: invalid).Icon.Width == 20
            && Render(price with { Unit = "ex" }, options: invalid).Icon.Width == 20);
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(folder.FullName, "settings.json");
            var model = new MainViewModel(new Settings(), ["Standard"], RumourBook.LoadCached(folder.FullName), store: s => s.Save(file));
            var window = new MainWindow(model, "");
            WindowPicture.Of(window, 0);
            var currency = window.FindName("currencySize") as ComboBox;
            var divine = window.FindName("divineSize") as ComboBox;
            var border = window.FindName("divineBorder") as CheckBox;
            Check("§8 Both lists offer all sizes", currency?.Items.Cast<int>().SequenceEqual([100, 120, 140, 160, 175]) == true
                && divine?.Items.Cast<int>().SequenceEqual([100, 120, 140, 160, 175]) == true);
            Check("§6 Settings start with the original appearance", currency?.SelectedItem is 100 && divine?.SelectedItem is 100 && border?.IsChecked == false);
            currency?.SetCurrentValue(ComboBox.SelectedItemProperty, 160);
            divine?.SetCurrentValue(ComboBox.SelectedItemProperty, 120);
            border?.SetCurrentValue(CheckBox.IsCheckedProperty, true);
            Check("§7 The settings window saves", model.Settings.Save() && File.Exists(file));
            var saved = Settings.Load(file, out _);
            var again = new MainViewModel(saved, ["Standard"], RumourBook.LoadCached(folder.FullName), store: s => s.Save(file));
            var reopened = new MainWindow(again, "");
            WindowPicture.Of(reopened, 0);
            Check("§7 Reopening restores all three controls", reopened.FindName("currencySize") is ComboBox { SelectedItem: 160 }
                && reopened.FindName("divineSize") is ComboBox { SelectedItem: 120 }
                && reopened.FindName("divineBorder") is CheckBox { IsChecked: true });
            var smaller = Render(price, options: saved);
            Check("§7 Saved settings resize Divine independently", smaller.Icon.Width == 24 && smaller.Framed());
            var bigger = Render(price with { Unit = "chaos" }, options: saved);
            Check("§7 The other currency keeps its own size and no border", bigger.Icon.Width == 32 && bigger.Red == 0);
            border?.SetCurrentValue(CheckBox.IsCheckedProperty, false);
            model.Settings.Save();
            var plain = Render(price, options: Settings.Load(file, out _));
            Check("§7 Turning the border off preserves the size", plain.Icon.Width == 24 && plain.Red == 0);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
        foreach (var key in new[] { "CurrencyIconSize", "DivineIconSize", "DivineIconBorder" })
            Check($"§8 {key} has three translations", Texts.Has(key) && Texts.Languages.Select(l => Texts.In(l, key)).Distinct().Count() == 3);
        return failures;
    }

    private static Sample Render(Label label, int scale = 1, bool images = true, Settings? options = null)
    {
        var orb = images ? BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 255, 255, 0, 255 }, 4) : null;
        options ??= new Settings { CurrencyIconSize = 140, DivineIconSize = 175, DivineIconBorder = true };
        var layer = new LabelLayer { Options = options, Divine = orb, Exalted = orb, Chaos = orb, Labels = [label], PixelScale = scale };
        var size = new Size(160, 160);
        layer.Measure(size);
        layer.Arrange(new Rect(size));
        var bitmap = new RenderTargetBitmap(160, 160, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(layer);
        var pixels = new byte[160 * 160 * 4];
        bitmap.CopyPixels(pixels, 160 * 4, 0);
        var icon = Rect.Empty;
        int red = 0, green = 0, width = 0, top = 160;
        for (int y = 0; y < 160; y++)
        for (int x = 0; x < 160; x++)
        {
            int offset = (y * 160 + x) * 4;
            byte b = pixels[offset], g = pixels[offset + 1], r = pixels[offset + 2];
            if (pixels[offset + 3] > 0 && y == 40)
                width++;
            if (g > 175 && r < 140 && b < 160)
            {
                green++;
                top = Math.Min(top, y);
            }
            bool border = r > 190 && g < 95 && b < 95;
            if (border)
                red++;
            if (border || (g > 160 && b > 160 && r < 90))
                icon.Union(new Rect(x, y, 1, 1));
        }
        return new(icon, red, green, width, top, pixels);
    }

    // Pixel measurements of one rendered label. Sample each side away from the rounded corners.
    private sealed record Sample(Rect Icon, int Red, int Green, int Width, int PriceTop, byte[] Pixels)
    {
        public bool Framed(int scale = 1)
        {
            if (Icon.IsEmpty)
                return false;
            int x = (int)Icon.Left, y = (int)Icon.Top, side = (int)Icon.Width;
            bool IsRed(int dx, int dy)
            {
                int i = ((y + dy) * 160 + x + dx) * 4;
                return Pixels[i + 2] > 190 && Pixels[i + 1] < 95 && Pixels[i] < 95;
            }
            return Enumerable.Range(0, 2 * scale).All(i => IsRed(i, side / 2) && IsRed(side - i - 1, side / 2)
                && IsRed(side / 2, i) && IsRed(side / 2, side - i - 1));
        }
    }
}
