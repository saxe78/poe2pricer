using System.IO;
using OpenCvSharp;
using Point = OpenCvSharp.Point;
using Rect = System.Windows.Rect;
using Size = System.Windows.Size;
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

        using var frame = new Mat(170, 170, MatType.CV_8UC3, Scalar.Black);
        var custom = new Settings { HighlightDefer = true, DeferAboveExalted = 19.995m };
        Label[] Read(Settings options, params ItemMatch[] items) => Labels.For(items, book, options, frame);
        Sample Show(Settings options) => Render(Read(options, small).Single());
        var solid = Render(Read(custom, big).Single());
        Check("#25 §1 A new 2x2 item has four solid red sides and no inside seams",
            Enumerable.Range(12, 129).All(i => solid.RedAt(i, 10) && solid.RedAt(i, 147) && solid.RedAt(8, i) && solid.RedAt(145, i))
            && !solid.RedAt(77, 42) && !solid.RedAt(31, 79) && !solid.RedAt(6, 60) && !solid.RedAt(147, 60));
        var copy = small with { Column = 1, Bounds = new Box(77, 9, 70, 70) };
        Badge(frame, copy.Bounds, new Scalar(65, 200, 245));
        var pair = Read(custom, small, copy);
        Check("#25 §1 Identical items can have different outlines", Render(pair[0]).RedAt(8, 41) && Render(pair[1]).Edge(copy.Bounds));
        Check("#25 §3 Both copies keep their price and rank", pair[0].Text == pair[1].Text && pair.All(l => l.MostValuable));
        var exact = custom with { DeferAboveExalted = book.Find("Above")!.Exalted };
        var disabled = custom with { HighlightDefer = false };
        Check("#25 §3 A new item follows the threshold and switch", Show(custom).RedAt(8, 41) && Show(exact).Plain() && Show(disabled).Plain());
        Badge(frame, tile, Scalar.All(95), -2);
        Check("#25 §1 A dim grey badge changes the same item to green", Show(custom).Edge(tile));
        Check("#25 §3 A deferred item follows the threshold and switch", Show(custom).Edge(tile) && Show(exact).Plain() && Show(disabled).Plain());
        var warning = new Scalar(15, 23, 195);
        Cv2.Line(frame, new Point(9, 11), new Point(74, 11), warning, 2);
        Check("#25 §2 One red edge leaves a deferred item green", Show(custom).Edge(tile));
        Cv2.Rectangle(frame, new OpenCvSharp.Rect(9, 11, 66, 66), warning, 2);
        Check("#25 §2 A deferred item with a warning has separate red dashes", Show(custom).Dashed());
        Check("#25 §3 An expiring item follows the threshold and switch", Show(custom).Dashed() && Show(exact).Plain() && Show(disabled).Plain());
        frame.SetTo(new Scalar(0, 0, 95));
        Badge(frame, gloves, Scalar.All(210));
        Check("#25 §2 Red ground alone leaves the whole deferred item green", Render(Read(custom, big).Single()).Edge(gloves));
        frame.SetTo(Scalar.Black);
        Check("#25 §1 The next roll clears the defer state", Show(custom).RedAt(8, 41));
        Check("#25 §4 All three hints explain the dashed warning", new[] { ("ru", "пунктир"), ("en", "dashed"), ("de", "gestrichelt") }
            .All(t => Texts.In(t.Item1, "TipDefer").Contains(t.Item2, StringComparison.OrdinalIgnoreCase)));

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

    // Draw the two side rails, centre stem and loop with lines, independent of the matcher.
    private static void Badge(Mat image, Box box, Scalar ink, int shift = 0)
    {
        int x = box.Right - 26 + shift, y = box.Bottom - 26;
        void Line(int offset, int first, int last) =>
            Cv2.Line(image, new Point(x + offset, y + first), new Point(x + offset, y + last), ink);
        foreach (int side in new[] { 0, 1, 20, 21 })
            Line(side, 9, 14);
        foreach (int side in new[] { 4, 5, 16, 17 })
            Line(side, 7, 18);
        Line(10, 12, 22);
        Line(11, 12, 22);
        Cv2.Circle(image, new Point(x + 10, y + 2), 2, ink);
        Cv2.Line(image, new Point(x + 5, y + 19), new Point(x + 7, y + 22), ink);
        Cv2.Line(image, new Point(x + 16, y + 19), new Point(x + 14, y + 22), ink);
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

        public bool RedAt(int x, int y)
        {
            int i = (y * 160 + x) * 4;
            return Pixels[i + 2] > 190 && Pixels[i + 1] < 95 && Pixels[i] < 95;
        }

        public bool Plain() => Enumerable.Range(12, 60).All(x => !RedAt(x, 10) && !GreenAt(x, 10));

        public bool Dashed() => Enumerable.Range(12, 59).Count(x => RedAt(x, 10) && !RedAt(x + 1, 10)) >= 3;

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
