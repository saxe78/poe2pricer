using System.Text.RegularExpressions;

namespace Poe2Pricer.Core;

// OCR-only reward text parser, independently testable without Windows capture.
public static partial class RemnantText
{
    [GeneratedRegex(@"^\s*([0-9OoQDlIi|!ZzSsBОоЗзВЧб]{1,3})\s*[xX×хХ]\s+(.{3,})$")]
    private static partial Regex Prefix();

    // Allow short trailing OCR artifacts after "(N)" caused by the decorative right border
    // of the remnant scroll, including a stray single letter/punctuation (e.g. "fi.", "К.").
    [GeneratedRegex(@"^(.{3,}?)\s*\(([0-9OoQDlIi|!ZzSsBОоЗзВЧб]{1,3})\)\s*(?:[^\p{IsCyrillic}\d]{0,4}|\p{L}[^\p{L}\d\s]{0,3})$")]
    private static partial Regex Suffix();

    // Only clearly separated symbol noise; do not strip genuine short words.
    [GeneratedRegex(@"^\s*[^\p{L}\p{N}\s]{1,6}\s+(?=\p{L})")]
    private static partial Regex RuneNoise();

    // Strip short trailing border-ornament OCR noise after "(N)" (e.g. "fi.", "К.") from Russian reward lines.
    [GeneratedRegex(@"(?<=\([0-9OoQDlIi|!ZzSsBОоЗзВЧб]{1,3}\))\s+(?:[^\p{IsCyrillic}\d\s()]{1,4}|\p{L}[^\p{L}\d\s]{0,3})$")]
    private static partial Regex TrailingBorderNoise();

    // Windows OCR sometimes drops the parentheses around "(N)" after "(Уровень X)" on clipped
    // top/bottom rows (e.g. "ародейский расплав Уровень 18 1"); capture that trailing count safely.
    [GeneratedRegex(@"^(.+?\b[Уу]ровень\s*\d{1,2}\)?)\s+([0-9OoQDlIi|!ZzSsBОоЗзВЧб]{1,2})\s*$")]
    private static partial Regex RussianLevelTrailingCount();

    public static (int Count, string Text)? Parse(string text, string language)
    {
        if (language == GameLanguage.Russian)
        {
            text = RuneNoise().Replace(text, "");
            text = TrailingBorderNoise().Replace(text, "");
        }
        if (Prefix().Match(text) is { Success: true } prefix && Count(prefix.Groups[1].Value) is { } count)
            return (count, prefix.Groups[2].Value.Trim());
        if (language == GameLanguage.Russian && Suffix().Match(text) is { Success: true } suffix && Count(suffix.Groups[2].Value) is { } trailing)
            return (trailing, suffix.Groups[1].Value.Trim());
        if (language == GameLanguage.Russian && RussianLevelTrailingCount().Match(text) is { Success: true } levelSuffix && Count(levelSuffix.Groups[2].Value) is { } levelTrailing)
            return (levelTrailing, levelSuffix.Groups[1].Value.Trim());
        return text.Count(char.IsLetter) >= 3 ? (1, text.Trim()) : null;
    }


    private static int? Count(string read) =>
        int.TryParse(new string(read.Select(Digit).ToArray()), out int n) && n > 0 ? n : null;

    private static char Digit(char read) => read switch
    {
        >= '0' and <= '9' => read,
        'O' or 'o' or 'Q' or 'D' or 'О' or 'о' => '0',
        'Z' or 'z' => '2',
        'З' or 'з' => '3',
        'Ч' => '4',
        'S' or 's' => '5',
        'б' => '6',
        'B' or 'В' => '8',
        _ => '1',
    };
}
