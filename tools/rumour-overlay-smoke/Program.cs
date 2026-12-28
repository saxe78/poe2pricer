using System.Text.Json;
using Poe2Pricer.Core;
using Poe2Pricer.App;
int checks = 0;
void Check(bool ok, string name) {
    if (!ok) throw new Exception("FAIL: " + name);
    checks++; Console.WriteLine("PASS: " + name);
}
Check(RumourDisplay.Mods("ru", "Gold") == "Золото", "gold");
Check(RumourDisplay.Mods("ru", "Azmeri Spirits") == "Духи азмири", "spirits");
Check(RumourDisplay.Mods("ru", "Monster effectivenss") == "Эффективность монстров", "source typo");
Check(RumourDisplay.Mods("ru", "Monster effectiveness") == "Эффективность монстров", "normal spelling");
Check(RumourDisplay.Mods("en", "Gold") == "Gold", "English unchanged");
Check(RumourDisplay.Mods("de", "Gold") == "Gold", "German unchanged");
Check(RumourDisplay.Mods("ru", "A new unreviewed modifier") == "A new unreviewed modifier", "unknown source preserved");
Check(RumourDisplay.Hint("ru", "is a gamble", "", "Моя заметка") == "Моя заметка", "player note unchanged");
Check(RumourDisplay.Hint("ru", "is a gamble", "", "") == "Результат непредсказуем.", "older sheet note");
Check(RumourDisplay.Hint("ru", "Less explosives has fucked both gully and praire would avoid for now", "", "") ==
    "Стало меньше взрывчатки, поэтому овраг и прерии пока лучше избегать.", "current rating note");
Check(RumourDisplay.Hint("ru", "", "Horrible layout and likely to spawn monsters out of bounds, bricking your map", "") ==
    "Неудачная планировка: монстры могут появиться за пределами доступной области, из-за чего карту невозможно завершить.", "current warning");
Check(RumourDisplay.Hint("ru", "Unknown updated source note", "", "") == "Unknown updated source note", "changed source preserved");
Check(RumourDisplay.Names("ru", "Warm but risky", "Grazed Praire") == ("Тепло, но опасно...", "Травянистые прерии"), "warm rumour and source spelling");
Check(RumourDisplay.Names("ru", "Bleak and Awful", "Bleached Shoals") == ("Мрачна и ужасна...", "Выбеленная отмель"), "corrected map");
Check(RumourDisplay.Names("ru", "It's dry at least", "Sloughed Gully") == ("Хотя бы сухо...", "Осыпавшийся овраг"), "dry rumour");
foreach (var r in RumourTexts.All)
    Check(RumourDisplay.Names("ru", r.Text, r.Island) == RumourTexts.Shown("ru", r.Text)!.Value, "all game names: " + r.Text);
foreach (var (name, screenWidth, scale) in new[] {
    ("720p", 1280d, .5), ("1080p", 1920d, .75), ("1440p", 2560d, 1d), ("4K", 3840d, 1.5), ("ultrawide", 3440d, 1d), ("DPI 125%", 2048d, .8) })
{
    double vw = screenWidth / scale;
    var span = RumourCardLayout.Horizontal(vw / 2 - 240, vw / 2 + 240, 4, vw - 4);
    Check(span.X >= 4 && span.X + span.Width <= vw - 4 && span.Width == 620, name + " card within screen");
}
var right = RumourCardLayout.Horizontal(100, 600, 4, 1280);
Check(right.X >= 612 && right.X + right.Width <= 1280, "card to right");
var narrow = RumourCardLayout.Horizontal(100, 510, 4, 620);
Check(narrow.X >= 4 && narrow.X + narrow.Width <= 620, "narrow viewport stays visible");
var outside = RumourCardLayout.Horizontal(1500, 1800, 4, 1020);
Check(outside.X >= 4 && outside.X + outside.Width <= 1020, "offscreen anchor clamped");
double shortRow = RumourCardLayout.RowHeight(21, 16, 0, 22);
double longRow = RumourCardLayout.RowHeight(42, 32, 64, 22);
Check(longRow > shortRow && longRow == 156, "wrap extends height, no overlap");
Check(RumourCardLayout.Top(-100, 350, 4, 720) == 4, "top clamped");
Check(RumourCardLayout.Top(600, 350, 4, 720) == 370, "bottom clamped");
double fit = RumourCardLayout.Fit(1700, 1400);
Check(fit < 1 && 1700 * fit <= 1400 + .001, "oversized card fits all rows");
if (args.Length > 0)
{
    var rows = JsonSerializer.Deserialize<SourceRow[]>(File.ReadAllText(args[0]))!;
    foreach (var row in rows)
    {
        if (row.Mods.Length > 0)
            Check(RumourDisplay.Mods("ru", row.Mods) != row.Mods, "live mod: " + row.Mods);
        foreach (var note in row.Notes)
            Check(RumourDisplay.Hint("ru", note, "", "") != note, "reviewed source note");
    }
}
Console.WriteLine($"PASSED {checks} checks");
record SourceRow(string Mods, string[] Notes);
