using OpenCvSharp;
using Poe2Pricer.Core;

// Run from the repository root with dotnet run --project tests/StashIdols.
// Use the real slot layout with synthetic art, without a game capture or a market feed.
var reader = new StashTabReader("data/ui");
var idols = new StashTabWindow("Socketable Idole", UiMode.KeyboardMouse, 0, 0, 1);
using var panel = new Mat(1440, 2560, MatType.CV_8UC3, Scalar.All(0));
var slots = reader.Read(panel, idols);
var rabbit = slots.Single(s => s.Name == "Rabbit Idol");
var panther = slots.Single(s => s.Name == "Panther Idol");
var ground = new Scalar(55, 14, 14);
var failures = 0;

void Check(string name, bool pass)
{
    Console.WriteLine($"{(pass ? "PASS" : "FAIL")} {name}");
    if (!pass)
        failures++;
}

void Draw(StashSlot slot, Scalar background, int brightness, string count)
{
    using var cell = new Mat(panel, slot.Bounds.Rect());
    cell.SetTo(background);
    Cv2.Circle(cell, new Point(cell.Width / 2, cell.Height / 2), 13, Scalar.All(brightness), -1);
    if (count.Length == 0)
        return;

    var origin = new Point(9, 22);
    Cv2.PutText(cell, count, origin, HersheyFonts.HersheySimplex, .5, Scalar.All(0), 3);
    Cv2.PutText(cell, count, origin, HersheyFonts.HersheySimplex, .5, Scalar.All(255), 1);
}

// #16 §1. Two dark items and a removal on the same tab.
Draw(rabbit, ground, 121, "1");
Draw(panther, ground, 127, "2");
var first = reader.Read(panel, idols);
Check("Rabbit Idol is visible on opening", first[rabbit.Index] is { Present: true, Covered: false });
Check("Panther Idol is visible on opening", first[panther.Index] is { Present: true, Covered: false });
Draw(rabbit, Scalar.All(9), 47, "");
var remaining = reader.Read(panel, idols).Where(s => s.Present).ToArray();
Check("Removing Rabbit leaves only Panther", remaining is [{ Name: "Panther Idol" }]);

// #16 §2. Only a stack count on an occupied background qualifies.
bool Present() => reader.Read(panel, idols)[rabbit.Index].Present;
Draw(rabbit, Scalar.All(9), 121, "1");
Check("A digit on an empty background is ignored", !Present());
Draw(rabbit, ground, 121, "");
Check("A dark slot without a count stays empty", !Present());
Cv2.Rectangle(panel, new Rect(rabbit.Bounds.X + 10, rabbit.Bounds.Y + 10, 6, 6), Scalar.All(0), -1);
Cv2.Rectangle(panel, new Rect(rabbit.Bounds.X + 12, rabbit.Bounds.Y + 12, 2, 2), Scalar.All(255), -1);
Check("A small glint is not a stack count", !Present());
Draw(rabbit, ground, 121, "1");
using (var cell = new Mat(panel, rabbit.Bounds.Rect()))
    Cv2.Flip(cell, cell, FlipMode.XY);
Check("A lower-right mark is not a stack count", !Present());
Draw(rabbit, ground, 121, "1");
Cv2.Rectangle(panel, new Rect(rabbit.Bounds.X, rabbit.Bounds.Bottom - 15, rabbit.Bounds.Width, 15), Scalar.All(0), -1);
Check("An obscured price strip stays covered", reader.Read(panel, idols)[rabbit.Index] is { Present: true, Covered: true });

// #16 §3. Preserve the normal brightness path and the other tabs.
Draw(rabbit, ground, 181, "");
Check("Bright art still works without a count", Present());
var orbs = idols with { Kind = "Orbs" };
var orb = reader.Read(panel, orbs)[0];
Draw(orb, ground, 121, "1");
Check("A dark orb still fails the brightness test", !reader.Read(panel, orbs)[orb.Index].Present);
return failures;
