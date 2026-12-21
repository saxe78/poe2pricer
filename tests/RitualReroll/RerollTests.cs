// Run from the repository root with dotnet run --project tests/RitualReroll -c Release
// Exercise the real window reader using only the shipped catalogue and UI art.
using OpenCvSharp;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using System.Text.Json.Nodes;

using var pipeline = new Pipeline("data/catalog", "data/ui", new IconStore("tests/RitualReroll", fetch: false));
var book = new PriceBook("Test");
book.AddExchange(JsonNode.Parse("""
    {"core":{"primary":"divine","rates":{"exalted":100}},
     "items":[{"id":"a","name":"Ming's Heart"},
              {"id":"b","name":"Omen of Resurgence"},{"id":"c","name":"Omen of Amelioration"}],
     "lines":[{"id":"a","primaryValue":0.07},
              {"id":"b","primaryValue":0.02},{"id":"c","primaryValue":0.45}]}
    """)!, "Test");
var prices = Task.FromResult(book);
var context = new LookContext(RumourBook.LoadCached("tests/RitualReroll"), new Settings(), _ => { });
var screen = new Box(0, 0, 1920, 1440);
var failures = 0;
using var before = Board("2", "Mings_Heart", "Mings_Heart", "Omen_of_Resurgence");
using var after = Board("2", "Omen_of_Amelioration", "Omen_of_Amelioration");
var grid = pipeline.Locator.Locate(before.Image)!;
var button = RerollCount.Button(grid).Rect();
var original = await Read(before);
var expected = await Read(after);
if (original.Labels is not [{ Text: "7 ex" }, { Text: "7 ex" }, { Text: "2 ex" }]
    || expected.Labels is not [{ Text: "45 ex", MostValuable: true }, { Text: "45 ex", MostValuable: true }]
    || RerollMark.Of(before.Image, grid)?.OtherNumber(after.Image, grid) != false)
    throw new InvalidDataException("Check the fixture items and the unchanged reroll digit");

var updated = await Read(after, original);
Check("#20 §1 The first follow replaces all prices and removes the old third label", updated.Labels.SequenceEqual(expected.Labels));
Check("#20 §1 The next follow retains the corrected prices", (await Read(after, updated)).Labels.SequenceEqual(expected.Labels));
using var covered = new GameCapture.Frame(before.Image.Clone(), screen);
Cv2.Rectangle(covered.Image, button, Scalar.Black, -1);
Check("#20 §1 An unreadable initial counter still permits a new roll",
    (await Read(after, await Read(covered))).Labels.SequenceEqual(expected.Labels));

using var bought = Board("2", "Mings_Heart", "Mings_Heart");
var remaining = await Read(bought, original);
Check("#20 §2 A purchase keeps the other two labels", remaining.Labels.SequenceEqual(original.Labels.Take(2)));
using var dim = new GameCapture.Frame(before.Image.Clone(), screen);
dim.Image.ConvertTo(dim.Image, -1, .52);
Check("#20 §2 A dimmed frame retains the same rewards", (await Read(dim, original)).Labels.SequenceEqual(original.Labels));
using var partial = Board("2", "Omen_of_Amelioration", "Mings_Heart", "Omen_of_Resurgence");
// The second slot is still occupied but has no identifiable item.
Cv2.Rectangle(partial.Image, FavoursLocator.CellBox(grid, 0, 1, 1, 1).Rect(), new Scalar(26, 0, 0), -1);
var temporary = await Read(partial, original);
Check("#20 §2 A single conflicting item cannot replace the remembered roll",
    temporary.Labels.All(l => l.Text != "45 ex") && (await Read(before, temporary)).Labels.SequenceEqual(original.Labels));
using var rerolled = Board("1", "Omen_of_Amelioration");
Check("#20 §2 A changed counter still clears prices immediately",
    original.Next.Glance(rerolled.Image, book, context) is Glance.Reread { ClearNow: true });
return failures;

void Check(string name, bool pass)
{
    Console.WriteLine($"{(pass ? "PASS" : "FAIL")} {name}");
    if (!pass)
        failures++;
}

async Task<Picture> Read(GameCapture.Frame frame, Picture? last = null)
{
    var window = last is null
        ? await new FavoursGameWindow(pipeline).LookAsync(frame, context)
        : await last.Next.FollowAsync(frame, context);
    return await window!.LabelAsync(frame, prices, context);
}

GameCapture.Frame Board(string digit, params string[] items)
{
    var image = new Mat(screen.Height, screen.Width, MatType.CV_8UC3, Scalar.All(7));
    var (_, top, dx, dy) = Tuning.Favours.GridTop.Single(g => g.Mode == UiMode.KeyboardMouse);
    using var anchor = Cv2.ImRead(Path.Combine("data/ui", Tuning.Favours.AnchorFile));
    using (var target = new Mat(image, new Rect(400 + dx, top + dy, anchor.Width, anchor.Height)))
        anchor.CopyTo(target);
    var layout = pipeline.Locator.Locate(image)!;
    using (var counter = new Mat(image, RerollCount.Button(layout).Rect()))
    {
        counter.SetTo(Scalar.All(28));
        Cv2.Circle(counter, new Point(43, 42), 23, Scalar.All(110), -1);
        Cv2.PutText(counter, digit, new Point(12, 80), HersheyFonts.HersheySimplex, .55, Scalar.White, 2);
    }
    for (int i = 0; i < items.Length; i++)
    {
        var item = pipeline.Recognizer.Catalog.Items.Single(t => t.Id == items[i]);
        using var art = Cv2.ImRead(Path.Combine("data/catalog", item.Image));
        using var slot = new Mat(image, FavoursLocator.CellBox(layout, 0, i, 1, 1).Rect());
        Cv2.Resize(art, slot, slot.Size(), 0, 0, InterpolationFlags.Area);
    }
    return new GameCapture.Frame(image, screen);
}
