using System.Security.Cryptography;
using System.Text;

namespace Poe2Pricer.Core;

// Display-only localisation of the community table. Keep the original names,
// ratings, notes and cache intact for matching, updates and user overrides.
public static class RumourDisplay
{
    private static string Key(string text) => new(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Key(text))));

    private static readonly IReadOnlyDictionary<string, string> RussianMods = new Dictionary<string, string>
    {
        ["precursorleylines"] = "Силовые линии Предтеч",
        ["oldexpedition"] = "Старая экспедиция",
        ["oil"] = "Масло",
        ["rarityrogueexiles"] = "Редкость предметов / изгнанники",
        ["increasedrarity"] = "Повышенная редкость предметов",
        ["gold"] = "Золото",
        ["azmerispirits"] = "Духи азмири",
        ["monstereffectiveness"] = "Эффективность монстров",
        ["monstereffectivenss"] = "Эффективность монстров", // spelling in the community table
        ["expbeyondhoards"] = "Опыт / За гранью / сокровища",
        ["strongbox"] = "Ларцы",
        ["strongboxes"] = "Ларцы",
        ["runestone810"] = "Рунические камни 8–10",
        ["runestones"] = "Рунические камни",
        ["buffsexpeditions"] = "Усиление экспедиций",
        ["bossnode"] = "Узел босса",
        ["ringbases"] = "Основы колец",
        ["exp"] = "Опыт",
        ["experience"] = "Опыт",
        ["seer"] = "Провидец",
        ["bosscandroprakiatasflow"] = "С босса может выпасть «Поток Ракиаты»",
        ["olroth"] = "Олрот",
        ["uhtred"] = "Утред",
        ["vorana"] = "Ворана",
        ["medved"] = "Медвед",
        ["rarity"] = "Редкость предметов",
        ["rogueexiles"] = "Изгнанники",
        ["beyond"] = "За гранью",
        ["hoards"] = "Сокровища"
    };

    // Notes are downloaded at runtime. Key reviewed summaries by a normalised
    // hash so that a changed source comment is never given an obsolete translation.
    // Preserve unmatched/new comments and all player-written notes verbatim.
    private static readonly IReadOnlyDictionary<string, string> RussianNotes = new Dictionary<string, string>
    {
        ["87E3B413C1035088EE929A36897291AA8395B8A717443C65B36ADFCE46232380"] = "Результат непредсказуем.",
        ["9FA9650A8F4B5A4017306E079E77C0193326EB959A309EB033454A9299E068A9"] = "Силовые линии иногда появляются в неудобных местах: там нельзя открыть ещё одну экспедицию, из-за чего линии могут не появиться.",
        ["DDCE02B4F3B67380C229C799B8A70F458DD54BC50ED6CF7CC4DAB185D3A05D7C"] = "Стало меньше взрывчатки, поэтому овраг и прерии пока лучше избегать.",
        ["87830AFD4EED84D0ED869490A2803F88280A31360C0A53E4144A6705F126C2FC"] = "Неудачная планировка: монстры могут появиться за пределами доступной области, из-за чего карту невозможно завершить.",
        ["5DE78E16D7492C0CCFD9E3485B96CAC891A11841599755F662EE88AAEC084E7B"] = "Монстры из реликтов могут появляться на утёсах, где до них нельзя добраться. Возможно, обновление исправило ошибку, но это ещё нужно проверить.",
        ["D17CE00D5D384BE03F59AA3AE893126B35A43360C13A4F17D48FBD0D82DC4EA0"] = "Ошибку с бессмертными и невидимыми врагами предположительно исправили в версии 0.5.4b.",
        ["2BE572C7252E015C124C3CB148C1920C02B0D27055E6F2C18745D2DAB232D1CC"] = "Может выпасть истощённая руна маны, необходимая для «Клича искателя рун».",
    };

    private static string CanonicalName(string text) => Key(text) switch
    {
        "somethingfishy" => "somethinfishy",
        "nothingtodrink" => "nothintodrink",
        "lasttofall" => "thelasttofall",
        "itswarm" => "warmbutrisky",
        "itsdry" => "itsdryatleast",
        _ => Key(text)
    };

    private static string CanonicalMap(string text) => Key(text) switch
    {
        "grazedpraire" => "grazedprairie",
        "lushisland" => "lushisle",
        "moor" => "mooroffallenskies",
        "lakeofkalandra" => "thefracturedlake",
        "jadeislesnonexpboss" or "jadeisles" => "thejadeisles",
        _ => Key(text)
    };

    // Active and previously seen (rotated) rumours use the same game names,
    // even when the community source abbreviates or misspells them.
    public static (string Name, string Map) Names(string language, string name, string map)
    {
        if (language != GameLanguage.Russian && language != GameLanguage.German)
            return (name, map);
        var known = RumourTexts.All.FirstOrDefault(r => CanonicalMap(r.Island) == CanonicalMap(map))
            ?? RumourTexts.All.FirstOrDefault(r => CanonicalName(r.Text) == CanonicalName(name));
        return known is not null && RumourTexts.Shown(language, known.Text) is { } shown
            ? (shown.Rumour, shown.Island) : (name, map);
    }

    public static string Mods(string language, string text) => language == GameLanguage.Russian
        ? RussianMods.GetValueOrDefault(Key(text), text) : text;

    private static string Note(string language, string text) => language != GameLanguage.Russian || text.Length == 0
        ? text
        : string.Join(" — ", text.Split(" — ", StringSplitOptions.None)
            .Select(part => RussianNotes.GetValueOrDefault(Hash(part), part)));

    public static string Hint(string language, string remark, string warning, string ownNote) =>
        ownNote.Length > 0 ? ownNote : Note(language, warning.Length > 0 ? warning : remark);
}
