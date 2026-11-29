using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Poise;

// Every sentence Poise shows comes from here, by a key that never changes. The English text is
// Strings/en.json; another language is one more file beside it (Strings/fr.json, Strings/pt-BR.json),
// picked up when the app is built. See docs/LOCALIZATION.md.
//
//   T.S("Link.AllowOnce")                    a sentence
//   T.F("Link.Keys", shortcut)               a sentence with places for values: "…press {0}."
//   T.N("Link.Restore.PutBack", count)       a sentence that depends on a number: keys ending .one, .other
//                                            (and .zero, .two, .few, .many where a language needs them)
//
// Values are formatted with the user's own culture (dates, times, numbers). What scripts read (JSON keys,
// identifiers, the names of the built-in scenes) is not text for people and never comes through here.
public static class T
{
    static readonly Dictionary<string, string> english = Load("en") ?? throw new InvalidOperationException("Strings/en.json is missing.");
    static Dictionary<string, string> strings = english;
    static string language = "en";
    static readonly HashSet<string> missing = [];
    // The culture used for dates, times and numbers. The user's own; set for tests.
    public static CultureInfo Culture { get; set; } = CultureInfo.CurrentCulture;
    // The language in use: a file name under Strings, without ".json".
    public static string Language => language;
    // Every string is replaced by a longer, accented version of the English, so that text which is still
    // hard-coded stands out and text that only just fits no longer does. For testing: see docs/LOCALIZATION.md.
    public static bool Pseudo { get; set; }
#if POISE_PSEUDO
        = true;
#endif
    // Whether the language in use is written right to left. Windows set their FlowDirection from this.
    public static bool RightToLeft { get; set; }
    public const string PseudoOpen = "[", PseudoClose = "]";

    // A language is Strings/<name>.json. It may be split over several files, <name>.<part>.json, which are read together.
    const string Prefix = "Poise.Strings.", Suffix = ".json";
    static IEnumerable<(string Language, string Resource)> Files() =>
        typeof(T).Assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && n.EndsWith(Suffix, StringComparison.Ordinal)).Select(n => (n[Prefix.Length..^Suffix.Length].Split('.')[0], n));
    public static IReadOnlyList<string> Languages { get; } = [.. Files().Select(f => f.Language).Distinct().Order(StringComparer.Ordinal)];
    static Dictionary<string, string>? Load(string name)
    {
        Dictionary<string, string>? all = null;
        foreach (var (_, resource) in Files().Where(f => f.Language == name).OrderBy(f => f.Resource, StringComparer.Ordinal))
        {
            using var stream = typeof(T).Assembly.GetManifestResourceStream(resource)!;
            var part = JsonSerializer.Deserialize<Dictionary<string, string>>(stream, new JsonSerializerOptions { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) ?? [];
            all ??= [];
            foreach (var pair in part) if (!all.TryAdd(pair.Key, pair.Value)) throw new InvalidDataException($"The string {pair.Key} is defined twice for {name}.");
        }
        return all;
    }
    // The strings of one language as they are in its file, for the checks that compare languages.
    public static IReadOnlyDictionary<string, string> File(string name) => Load(name) ?? throw new ArgumentException("No such language: " + name);
    // Chooses the language for a UI culture: its own file ("pt-BR"), else its parent's ("pt"), else English.
    // Returns the language chosen.
    public static string Use(CultureInfo ui)
    {
        for (var c = ui; !string.IsNullOrEmpty(c.Name); c = c.Parent)
            if (Languages.FirstOrDefault(l => l.Equals(c.Name, StringComparison.OrdinalIgnoreCase)) is string found && Load(found) is { } loaded)
            {
                strings = found == "en" ? english : loaded; language = found; RightToLeft = c.TextInfo.IsRightToLeft; return found;
            }
        strings = english; language = "en"; RightToLeft = false; return "en";
    }
    public static bool Has(string key) => english.ContainsKey(key);
    // Keys asked for that no file has. Empty in a correct build; the tests and the smoke walk check it.
    public static IReadOnlyCollection<string> Missing => missing;

    public static string S(string key)
    {
        if (!strings.TryGetValue(key, out string? text) && !english.TryGetValue(key, out text)) { lock (missing) missing.Add(key); return key; }
        return Pseudo ? Pseudolocalize(text) : text;
    }
    public static string F(string key, params object?[] args) => Fill(S(key), args);
    // The form of the sentence for this number, with the number as {0} and anything else after it.
    public static string N(string key, int count, params object?[] args)
    {
        string category = Plural(Pseudo ? "en" : language, count);
        string chosen = strings.ContainsKey($"{key}.{category}") || english.ContainsKey($"{key}.{category}") ? $"{key}.{category}" : $"{key}.other";
        return Fill(S(chosen), [count, .. args]);
    }
    static string Fill(string format, object?[] args)
    {
        try { return string.Format(Culture, format, args); }
        catch (FormatException) { return format; }
    }
    // "a", "a and b", "a, b and c", in the words of the language in use.
    public static string List(IReadOnlyList<string> items) => items.Count switch
    {
        0 => "", 1 => items[0], 2 => F("List.Two", items[0], items[1]),
        _ => F("List.End", items.Skip(1).Take(items.Count - 2).Aggregate(items[0], (all, next) => F("List.Middle", all, next)), items[^1]),
    };

    // The CLDR plural category of a whole number, for the languages most likely to be added. A language not
    // listed here uses "other" for everything except 1, which is right for most of the rest of Europe.
    public static string Plural(string language, int n)
    {
        n = Math.Abs(n); int n10 = n % 10, n100 = n % 100;
        string two = language.Length >= 2 ? language[..2].ToLowerInvariant() : language;
        switch (two)
        {
            case "ja" or "zh" or "ko" or "vi" or "th" or "id" or "ms" or "tr": return "other";
            case "fr" or "hi" or "bn" or "fa": return n <= 1 ? "one" : "other";
            case "pt": return language.Equals("pt-PT", StringComparison.OrdinalIgnoreCase) ? n == 1 ? "one" : "other" : n <= 1 ? "one" : "other";
            case "ru" or "uk" or "be" or "sr" or "hr" or "bs":
                return n10 == 1 && n100 != 11 ? "one" : n10 is >= 2 and <= 4 && n100 is not (>= 12 and <= 14) ? "few" : "many";
            case "pl": return n == 1 ? "one" : n10 is >= 2 and <= 4 && n100 is not (>= 12 and <= 14) ? "few" : "many";
            case "cs" or "sk": return n == 1 ? "one" : n is >= 2 and <= 4 ? "few" : "other";
            case "lt": return n10 == 1 && n100 is not (>= 11 and <= 19) ? "one" : n10 is >= 2 and <= 9 && n100 is not (>= 11 and <= 19) ? "few" : "other";
            case "lv": return n10 == 0 || n100 is >= 11 and <= 19 ? "zero" : n10 == 1 && n100 != 11 ? "one" : "other";
            case "ro": return n == 1 ? "one" : n == 0 || n100 is >= 1 and <= 19 ? "few" : "other";
            case "sl": return n100 == 1 ? "one" : n100 == 2 ? "two" : n100 is 3 or 4 ? "few" : "other";
            case "ar": return n == 0 ? "zero" : n == 1 ? "one" : n == 2 ? "two" : n100 is >= 3 and <= 10 ? "few" : n100 is >= 11 and <= 99 ? "many" : "other";
            case "he" or "iw": return n == 1 ? "one" : n == 2 ? "two" : "other";
            case "cy": return n switch { 0 => "zero", 1 => "one", 2 => "two", 3 => "few", 6 => "many", _ => "other" };
            case "ga": return n == 1 ? "one" : n == 2 ? "two" : n is >= 3 and <= 6 ? "few" : n is >= 7 and <= 10 ? "many" : "other";
            default: return n == 1 ? "one" : "other";
        }
    }

    // Accented letters, about a third longer, in brackets. Places for values ({0}, {1:d}) are left alone, as
    // are line breaks. A string with no letters (a symbol, a number) is returned as it is.
    public static string Pseudolocalize(string text)
    {
        if (!text.Any(char.IsLetter)) return text;
        const string plain = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ", accented = "åƀçđéƒĝĥîĵķļɱñöþǫŕšţûṽŵẋýžÅƁÇĐÉƑĜĤÎĴĶĻṀÑÖÞǪŔŠŢÛṼŴẊÝŽ";
        var result = new StringBuilder(PseudoOpen); int letters = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '{' && i + 1 < text.Length && text[i + 1] != '{' && text.IndexOf('}', i) is int end and > 0) { result.Append(text, i, end - i + 1); i = end; continue; }
            int at = plain.IndexOf(c);
            if (at >= 0) { result.Append(accented[at]); letters++; } else result.Append(c);
        }
        // Other languages need more room than English: about 35% more, and more than that for short strings.
        int extra = Math.Max(2, (int)Math.Ceiling(letters * 0.35));
        result.Append(' ').Append('~', extra).Append(PseudoClose);
        return result.ToString();
    }
    // Whether a piece of visible text came through here while pseudo-localizing. Text that is not for
    // translating says so by being exempt: see the callers.
    public static bool LooksPseudo(string text) => text.Contains(PseudoOpen) && text.Contains(PseudoClose) && text.Contains('~');
}
