// Run from the repository root with dotnet run --project tests/Favours -c Release.
// Regression cases for #10. Only the shipped catalogue and UI art are needed.
using OpenCvSharp;
using Poe2Pricer.Core;

using var pipeline = new Pipeline("data/catalog", "data/ui");
var grid = new FavoursGrid(UiMode.KeyboardMouse, new Box(5, 5, 840, 700), 70, 1);
using var panel = new Mat(710, 850, MatType.CV_8UC3, Scalar.Black);
int failures = 0;

// 1. Hide the middle of a spear with two convincing single-cell pictures.
var spear = FavoursLocator.CellBox(grid, 0, 0, 1, 4);
Place("Tangletongue", spear.Rect());
// Dark blue item ground keeps the narrow tip's cell occupied.
using (var weapon = new Mat(panel, spear.Rect()))
    Cv2.Add(weapon, new Scalar(22, 0, 0), weapon);
Place("Rigwalds_Ferocity", Cell(0, 1));
Place("Rigwalds_Ferocity", Cell(0, 2));
Place("Rigwalds_Ferocity", Cell(1, 2));
Corner(Tuning.RarityCorner.TopLeftFile, false);
Corner(Tuning.RarityCorner.BottomRightFile, true);
var items = pipeline.Scan(panel, grid).Items;
Check("1. A socketed spear occupies four cells", items.Where(i => i.Column == 0).ToArray() is
    [{ CatalogId: "Tangletongue", Rows: 4, Uncertain: false }]);
Check("1. An adjacent gem stays separate", items.Any(i => i is
    { Column: 1, Row: 2, CatalogId: "Rigwalds_Ferocity", Uncertain: false }));
// The frame still identifies the slot when the ends no longer identify the weapon.
Cv2.Rectangle(panel, Cell(0, 0), new Scalar(22, 0, 0), -1);
Cv2.Rectangle(panel, Cell(0, 3), new Scalar(22, 0, 0), -1);
Corner(Tuning.RarityCorner.TopLeftFile, false);
Corner(Tuning.RarityCorner.BottomRightFile, true);
Check("1. An unknown weapon cannot price its socket", pipeline.Scan(panel, grid).Items.Where(i => i.Column == 0).ToArray() is
    [{ Rows: 4, Uncertain: true }]);
Cv2.Rectangle(panel, Cell(0, 1), Scalar.Black, -1);
Check("1. A gap breaks the pair of corners", pipeline.Scan(panel, grid).Items.Any(i => i is
    { Column: 0, Row: 2, CatalogId: "Rigwalds_Ferocity", Uncertain: false }));

// 2. A 69 px icon offset by one pixel on a 70 px grid narrowly misses the colour margin.
panel.SetTo(Scalar.Black);
var cell = Cell(2, 8);
Place("Omen_of_Resurgence", new Rect(cell.X, cell.Y - 1, 69, 69));
Place("Omen_of_Resurgence", Cell(1, 9));
Place("Omen_of_Sinistral_Annulment", Cell(4, 8));
var omens = pipeline.Scan(panel, grid).Items;
Check("2. Both turquoise omens are identified at their original bounds",
    omens.Where(i => !i.Uncertain && i.CatalogId == "Omen_of_Resurgence").Select(i => i.Bounds.Rect())
        .SequenceEqual(new[] { cell, Cell(1, 9) }));
Check("2. A purple omen keeps its own name", omens.Any(i => i is
    { Column: 4, CatalogId: "Omen_of_Sinistral_Annulment", Uncertain: false }));

// 3. A dimmed reward and an empty tile can have the same median brightness.
// Give the two tiles different patterns, then replace the reward with the empty tile.
panel.SetTo(Scalar.Black);
using var reward = new Mat(panel, Cell(0, 0));
using var empty = new Mat(panel, Cell(1, 0));
reward.SetTo(Scalar.All(60));
empty.SetTo(Scalar.All(12));
Cv2.Line(reward, new Point(35, 0), new Point(35, 69), Scalar.All(110), 9);
Cv2.Line(empty, new Point(0, 35), new Point(69, 35), Scalar.All(22), 9);
var memory = CellMemory.Empty(grid).With(GridPicture.Of(panel, grid), [0, 1], i => i == 0);
reward.ConvertTo(reward, -1, .2);
var dark = GridPicture.Of(panel, grid);
Check("3. A tooltip hides a reward without buying it", memory.Look(dark)[0] is { Covered: true } && !memory.LooksEmpty(dark, 0));
empty.CopyTo(reward);
Check("3. A purchase leaves a matching empty tile", memory.LooksEmpty(GridPicture.Of(panel, grid), 0));

// 4. A missing catalogue entry must fail even when there is no local market cache.
panel.SetTo(Scalar.Black);
var gloves = FavoursLocator.CellBox(grid, 0, 7, 2, 2);
Check("4. Caged Mammoth occupies a single 2x2 slot", Place("Caged_Mammoth", gloves.Rect())
    && pipeline.Scan(panel, grid).Items is [{ CatalogId: "Caged_Mammoth", Columns: 2, Rows: 2, Uncertain: false }]);
return failures;

void Check(string name, bool pass)
{
    Console.WriteLine($"{(pass ? "PASS" : "FAIL")} {name}");
    if (!pass)
        failures++;
}

Rect Cell(int x, int y) => FavoursLocator.CellBox(grid, x, y, 1, 1).Rect();

bool Place(string id, Rect bounds)
{
    var item = pipeline.Recognizer.Catalog.Items.SingleOrDefault(i => i.Id == id);
    if (item is null)
        return false;
    using var art = Cv2.ImRead(Path.Combine("data/catalog", item.Image), ImreadModes.Color);
    using var slot = new Mat(panel, bounds);
    Cv2.Resize(art, slot, slot.Size(), 0, 0, InterpolationFlags.Area);
    return true;
}

void Corner(string file, bool bottom)
{
    using var art = Cv2.ImRead(Path.Combine("data/ui", file), ImreadModes.Unchanged);
    using var scaled = new Mat();
    Cv2.Resize(art, scaled, new Size(), Tuning.RarityCorner.Scale, Tuning.RarityCorner.Scale, InterpolationFlags.Area);
    using var mask = new Mat();
    Cv2.ExtractChannel(scaled, mask, 3);
    using var color = new Mat();
    Cv2.CvtColor(scaled, color, ColorConversionCodes.BGRA2BGR);
    int x = bottom ? spear.Right - scaled.Width : spear.X;
    int y = bottom ? spear.Bottom - scaled.Height : spear.Y;
    using var slot = new Mat(panel, new Rect(x, y, scaled.Width, scaled.Height));
    color.CopyTo(slot, mask);
}
