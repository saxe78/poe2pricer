using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Poe2Pricer.App;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Ui.ViewModels;
using Poe2Pricer.Ui.Views;
using CheckBox = System.Windows.Controls.CheckBox;
using TextBox = System.Windows.Controls.TextBox;

// Exercises the real labels and settings off screen with a synthetic market and a temporary profile.
internal static class RitualOutlineTests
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

        var book = new PriceBook("Test");
        book.UseCurrencyRate(JsonNode.Parse("""{"core":{"primary":"divine","rates":{"exalted":100,"chaos":10}}}""")!);
        book.AddUniques(JsonNode.Parse("""
            {"core":{"primary":"divine","rates":{"exalted":89}},"lines":[
              {"name":"Below","baseType":"Boots","primaryValue":0.19999},
              {"name":"Exact","baseType":"Belt","primaryValue":0.2},
              {"name":"Above","baseType":"Ring","primaryValue":0.20001},
              {"name":"Valuable","baseType":"Gloves","primaryValue":1.17}
            ]}
            """)!, "UniqueArmours");
        var tile = new Box(7, 9, 70, 70);
        var gloves = new Box(7, 9, 140, 140);
        var small = new ItemMatch(0, 0, 1, 1, tile, "Above", "Above", .96, false, []);
        var big = new ItemMatch(1, 0, 2, 2, gloves, "Valuable", "Valuable", .94, false, []);
        Label[] Rewards(ItemMatch[] items, Settings settings) =>
            Labels.For(items, book, settings);
        Label Reward(string name, string unit = "ex", decimal floor = 0) =>
            Rewards([small with { Name = name }], new Settings { PriceUnit = unit, FloorUnit = "div", FloorValue = floor }).Single();
        bool Highlight(Label label) => Render(label).Edge(tile);
        var rewards = Rewards([small, big], new Settings());
        Check("§2 A low price rounded to 20 ex stays plain", !Highlight(Reward("Below")));
        Check("§2 Exactly 20 ex stays plain", !Highlight(Reward("Exact")));
        Check("§2 A price just above 20 ex qualifies even below the top price", rewards[0] is { MostValuable: false, Text: "20 ex" } && Highlight(rewards[0]));
        Check("§2 Chaos display uses the league's Exalted rate", Reward("Above", "chaos").Unit == "chaos" && Highlight(Reward("Above", "chaos")));
        Check("§2 Hiding the price preserves the outline", Reward("Above", floor: 1).Mark == "<" && Highlight(Reward("Above", floor: 1)));
        var outlined = Render(rewards[1]);
        Check("§3 A single outline surrounds the whole 2x2 item", outlined.Edge(gloves) && !outlined.GreenAt(77, 42) && !outlined.GreenAt(31, 79));
        Check("§3 The Divine icon stays inside the outline", outlined.Edge(gloves) && outlined.BlueAt(gloves.Right - 14, gloves.Y + 14));
        Check("§3 The outline scales with the overlay", Render(rewards[0], 2).Edge(tile, 2));
        Check("§4 Missing market prices have no hint", !Highlight(Reward("Unknown")));
        var grey = Rewards([small with { Uncertain = true, Group = ["Above", "Exact"] }], new Settings()).Single();
        Check("§4 Unresolved omens have no hint", !Highlight(grey));
        var stash = Labels.ForStash([new StashSlot(0, "Valuable", tile, true, .81)], book, 0).Single();
        Check("§4 Stash items have no hint", !Highlight(stash));
        foreach (var key in new[] { "HighlightDefer", "TipDefer", "InvalidDefer" })
            Check($"§1 {key} has three translations", Texts.Has(key) && Texts.Languages.Select(l => Texts.In(l, key)).Distinct().Count() == 3);

        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(folder.FullName, "settings.json");
            var model = new MainViewModel(new Settings(), ["Standard"], RumourBook.LoadCached(folder.FullName), store: s => s.Save(file));
            var window = new MainWindow(model, "");
            WindowPicture.Of(window, 0);
            var toggle = window.FindName("highlightDefer") as CheckBox;
            var threshold = window.FindName("deferAbove") as TextBox;
            Check("§1 Existing settings default to enabled at 20 ex", toggle?.IsChecked == true && threshold?.Text == "20");
            threshold?.SetCurrentValue(TextBox.TextProperty, "20,5");
            model.Settings.Save();
            var changed = Rewards([small, big], Settings.Load(file, out _));
            Check("§1 A decimal comma changes the threshold", !Highlight(changed[0]) && Render(changed[1]).Edge(gloves));
            threshold?.SetCurrentValue(TextBox.TextProperty, "17.25");
            toggle?.SetCurrentValue(CheckBox.IsCheckedProperty, false);
            model.Settings.Save();
            var off = Settings.Load(file, out _);
            Check("§2 Disabling the hint removes it even from Divine", !Render(Rewards([big], off).Single()).Edge(gloves));
            var restored = new MainViewModel(off, ["Standard"], RumourBook.LoadCached(folder.FullName), store: s => s.Save(file));
            var controls = new MainWindow(restored, "");
            WindowPicture.Of(controls, 0);
            Check("§1 Reopening restores the switch and fractional threshold", controls.FindName("highlightDefer") is CheckBox { IsChecked: false }
                && controls.FindName("deferAbove") is TextBox { Text: "17.25" });
            toggle?.SetCurrentValue(CheckBox.IsCheckedProperty, true);
            Check("§1 Re-enabling uses the saved amount", model.Settings.Save() && Highlight(Rewards([small with { Name = "Exact" }], Settings.Load(file, out _)).Single()));
            var prior = File.ReadAllText(file);
            foreach (var amount in new[] { "-1", "abc", "" })
            {
                threshold?.SetCurrentValue(TextBox.TextProperty, amount);
                Check($"§1 Invalid threshold '{amount}' cannot overwrite settings", !model.Settings.Save() && File.ReadAllText(file) == prior);
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
        return failures;
    }

    private static Sample Render(Label label, int scale = 1)
    {
        var orb = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 255, 0, 0, 255 }, 4);
        var layer = new LabelLayer { Divine = orb, Exalted = orb, Chaos = orb, Labels = [label], PixelScale = scale };
        var size = new Size(160, 160);
        layer.Measure(size);
        layer.Arrange(new Rect(size));
        var bitmap = new RenderTargetBitmap(160, 160, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(layer);
        var pixels = new byte[160 * 160 * 4];
        bitmap.CopyPixels(pixels, 160 * 4, 0);
        return new(pixels);
    }

    // Sample all four sides inside and outside the item, away from the price text.
    private sealed record Sample(byte[] Pixels)
    {
        public bool BlueAt(int x, int y) => Pixels[(y * 160 + x) * 4] == 255;

        public bool GreenAt(int x, int y)
        {
            int i = (y * 160 + x) * 4;
            return Pixels[i + 1] > 210 && Pixels[i + 2] < 130 && Pixels[i] < 155;
        }

        public bool Edge(Box box, int scale = 1)
        {
            int left = box.X * scale, top = box.Y * scale, right = box.Right * scale, bottom = box.Bottom * scale;
            int x = (left + right) / 2, y = (top + bottom) / 2;
            return !GreenAt(left - 1, y) && !GreenAt(right, y) && !GreenAt(x, top - 1) && !GreenAt(x, bottom)
                && Enumerable.Range(0, 3 * scale).All(i => GreenAt(left + i, y) && GreenAt(right - i - 1, y)
                    && GreenAt(x, top + i) && GreenAt(x, bottom - i - 1));
        }
    }
}
