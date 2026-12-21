using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Poe2Pricer.Core.Market;

// Only known Expedition rewards can leave the OCR pipeline as a trade search.
public sealed partial record GemReward(string Name, int? Level)
{
    // Runeshape Combinations, checked against the trade site's gem types.
    private static readonly string[] Names =
    [
        "Rain of Blades", "Wardbound Minions", "Voltaic Barrier", "Hollow Shell", "Explosive Transmutation",
        "Animus Splinters", "Skyfall", "Triskelion Cascade", "Runic Reprieve", "Leylines", "Animus Exchange",
        "Verisium Manifestations", "Powered by Verisium", "Remnants of Kalguur", "Grim Pillars", "Bitter Dead",
        "Conductive Runes", "Repulsion", "Frostflame Nova", "Fragments Of The Past", "Eternal March", "Detonate Living",
        "Healing Runes", "Runic Infusion", "Runic Extraction", "Fist Of Kalguur", "Scouring Flame", "Runeforged Blades", "Concussive Runes",
    ];

    [GeneratedRegex(@"^(?:(?:Skill|Support)(?:\s+Level\s+([0-9]{1,2}))?\s*:\s*)?([a-z ]+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    public static GemReward? Read(string text)
    {
        var match = Pattern().Match(text.Trim());
        if (!match.Success)
            return null;
        int? level = null;
        if (match.Groups[1].Success)
        {
            if (!int.TryParse(match.Groups[1].Value, out var number) || number is < 1 or > 20)
                return null;
            level = number;
        }
        // OCR can return just the name when the prefix is a separate line.
        string title = string.Join(' ', match.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return Names.FirstOrDefault(n => n.Equals(title, StringComparison.OrdinalIgnoreCase)) is { } name ? new(name, level) : null;
    }

    internal JsonObject Query()
    {
        var misc = new JsonObject { ["corrupted"] = new JsonObject { ["option"] = "false" } };
        if (Level is int level)
            misc["gem_level"] = new JsonObject { ["min"] = level, ["max"] = level };
        var clean = new JsonObject { ["quality"] = new JsonObject { ["max"] = 0 } };
        return TradeEnvelope.Build(new JsonObject
        {
            ["misc_filters"] = new JsonObject { ["filters"] = misc },
            ["type_filters"] = new JsonObject { ["filters"] = clean },
        }, Name, [], []);
    }

    internal bool Accepts(JsonNode? item)
    {
        if (item is null || item["corrupted"]?.GetValue<bool>() == true ||
            !Name.Equals((item["baseType"] ?? item["typeLine"])?.GetValue<string>(), StringComparison.OrdinalIgnoreCase))
            return false;
        if (Level is null)
            return true;
        var property = item["properties"]?.AsArray().FirstOrDefault(p => p?["name"]?.ToString() == "Level" || p?["type"]?.ToString() == "5");
        var value = property?["values"]?.AsArray().FirstOrDefault()?.AsArray().FirstOrDefault()?.ToString();
        return value?.Split(' ')[0] == Level.Value.ToString(CultureInfo.InvariantCulture);
    }
}
