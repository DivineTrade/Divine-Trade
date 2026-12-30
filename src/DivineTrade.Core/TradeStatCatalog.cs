// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using System.Globalization;
using System.Text.RegularExpressions;
namespace DivineTrade.Core;

// Optional local snapshot of trade data/stats. Text matches are candidates, never a tier assertion.
public sealed record TradeStat(string Id, string Text, string Group);
public sealed partial class TradeStatCatalog
{
    private readonly Dictionary<string, TradeStat[]> _byText;
    private readonly HashSet<string> _ids;
    private readonly Dictionary<string, TradeStat> _byId;
    public int Count { get; }
    private TradeStatCatalog(IEnumerable<TradeStat> stats)
    {
        var entries = stats.ToArray();
        _byId = entries.DistinctBy(x => x.Id).ToDictionary(x => x.Id, StringComparer.Ordinal);
        _ids = _byId.Keys.ToHashSet(StringComparer.Ordinal);
        Count = _ids.Count;
        _byText = entries.GroupBy(x => Normalize(x.Text), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.DistinctBy(x => (x.Id, x.Text)).ToArray(), StringComparer.OrdinalIgnoreCase);
    }
    public static TradeStatCatalog Load(string path)
    {
        using var stream = File.OpenRead(path);
        return Load(stream);
    }

    public static TradeStatCatalog Load(Stream stream)
    {
        using var doc = JsonDocument.Parse(stream);
        var stats = new List<TradeStat>();
        foreach (var group in doc.RootElement.GetProperty("result").EnumerateArray())
        {
            var label = group.TryGetProperty("label", out var l) ? l.GetString() ?? "" : "";
            foreach (var entry in group.GetProperty("entries").EnumerateArray())
            {
                var id = entry.GetProperty("id").GetString(); var text = entry.GetProperty("text").GetString();
                if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(text)) stats.Add(new(id, text, label));
            }
        }
        if (stats.Count == 0) throw new InvalidDataException("Trade stat snapshot is empty.");
        var catalog = new TradeStatCatalog(stats);
        return catalog;
    }
    // The only conversion from an official stat ID to visible text. The catalog
    // selected by the caller supplies the language and group. Never reverse this
    // label into an ID, as different modifiers can have the same wording.
    public static string DisplayTextForId(TradeStatCatalog? catalog, string? id, bool embedded=false)
    {
        // Previously cached search variants can contain multiple inline IDs.
        if (embedded)
            return Regex.Replace(id ?? "", @"\b(?:[a-z]+\.stat_[0-9]+(?:\|[0-9]+)?|pseudo\.pseudo_[a-z0-9_]+)\b",
                match => DisplayTextForId(catalog,match.Value), RegexOptions.CultureInvariant);
        if (string.IsNullOrWhiteSpace(id)) return "Choose a modifier";
        if (catalog is null) return "Modifier catalog unavailable";
        if (!catalog._byId.TryGetValue(id, out var stat)) return "Unknown modifier";
        if(StatCapabilities.DerivedKey(id) is string key && key.StartsWith("pseudo:empty-",StringComparison.Ordinal))
            return BaseItemSearch.SlotRow(key["pseudo:empty-".Length..],0).Label+" [Pseudo]";
        var text = WithoutSourceTag(stat.Text);
        if (string.IsNullOrWhiteSpace(text)) return "Unknown modifier";
        return string.IsNullOrWhiteSpace(stat.Group) || stat.Group.Equals("Explicit", StringComparison.OrdinalIgnoreCase)
            ? text : $"{text} [{stat.Group}]";
    }

    // Search is presentation-only: callers must persist the selected official ID, never the label.
    // A leading ~ enables token-based fuzzy matching, as on the trade website.
    public string EditorGroup(string id)=>_byId.GetValueOrDefault(id)?.Group??"";
    public string EditorText(string id)
    {
        var label=DisplayTextForId(this,id);
        var suffix=" ["+EditorGroup(id)+"]";
        return label.EndsWith(suffix,StringComparison.OrdinalIgnoreCase)?label[..^suffix.Length]:label;
    }

    // Limit within each source so a common Explicit match never hides a rarer source.
    public IEnumerable<IGrouping<string,TradeStat>> EditorGroups(string query,Func<string,bool> include)
    {
        bool empty=string.IsNullOrWhiteSpace(query);
        var matches=empty?_byId.Values.AsEnumerable():SearchForEditor(query,int.MaxValue,include);
        string[] order=["Pseudo","Explicit","Implicit","Fractured","Crafted","Enchant","Augment","Desecrated","Sanctum"];
        var grouped=matches.ToLookup(s=>s.Group,StringComparer.OrdinalIgnoreCase);
        return order.SelectMany(key=>grouped[key].Where(s=>!empty || include(s.Id)).Take(empty?12:70))
            .GroupBy(s=>s.Group,StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<TradeStat> SearchForEditor(string query, int limit = 60, Func<string,bool>? include = null)
    {
        var fuzzy = query.TrimStart().StartsWith("~", StringComparison.Ordinal);
        var needle = query.Trim().TrimStart('~').Trim();
        if (needle.Length == 0) return [];
        static string SearchText(string value) => Regex.Replace(value.ToLowerInvariant(), @"[^a-z0-9]+", " ").Trim();
        var normalized = SearchText(needle);
        var tokens = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return [];
        return _byId.Values
            .Where(s=>include==null || include(s.Id))
            .Select(s => (Stat: s, Text: SearchText(DisplayTextForId(this,s.Id)+(s.Id.StartsWith("pseudo.",StringComparison.Ordinal)?" "+s.Text:""))))
            .Where(x => fuzzy ? tokens.All(t => x.Text.Contains(t, StringComparison.Ordinal))
                              : x.Text.Contains(normalized, StringComparison.Ordinal))
            .OrderBy(x => x.Text.StartsWith(normalized, StringComparison.Ordinal) ? 0 : 1)
            .ThenBy(x => x.Text.Length)
            .ThenBy(x => x.Text, StringComparer.Ordinal)
            .ThenBy(x => x.Stat.Id, StringComparer.Ordinal)
            .Take(Math.Max(1, limit))
            .Select(x => x.Stat).ToArray();
    }

    public bool ContainsId(string id) => _ids.Contains(id);
    // The numeric shape is only an index. Match literal numbers in the
    // official template too, so e.g. "per 10 Dexterity" is not "per 20".
    // Plus is optional in the English official templates; a minus is not.
    private static string MatchText(string text) =>
        TradeStatOverrides.Default.ApplyAlias(
            Space().Replace(PositiveSign().Replace(WithoutSourceTag(ClipboardText.Clean(text)), ""), " ").Trim());
    private static Match TemplateMatch(string template, string input)
    {
        bool signed=TradeStatOverrides.Default.IsSigned(MatchText(template));
        string pattern = "\\A" + Regex.Escape(MatchText(template)).Replace(@"\#", "#")
            .Replace("#", signed?@"(?<roll>(?:-?[0-9]+(?:\.[0-9]+)?|#))":@"(?<roll>(?:[0-9]+(?:\.[0-9]+)?|#))") + "\\z";
        return Regex.Match(MatchText(input), pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    }

    public IReadOnlyList<TradeStat> Candidates(string mod) =>
        _byText.TryGetValue(Normalize(mod), out var matches)
            ? matches.Where(s => s.Text==mod || TemplateMatch(s.Text, mod).Success).OrderBy(SlotCount).DistinctBy(s => s.Id).ToArray() : [];

    // Extract only the wildcard slots, never constants embedded in stat text.
    // Unknown or conflicting slot semantics are left to presence-only search.
    internal static decimal? SingleTemplateValue(TradeStat stat, string mod)
    {
        var match = TemplateMatch(stat.Text, mod);
        if (SlotCount(stat) != 1 || !match.Success || match.Groups["roll"].Captures.Count != 1 || MatchText(stat.Text).Contains("-#")) return null;
        return decimal.TryParse(match.Groups["roll"].Value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out var value) ? value : null;
    }
    internal static int SlotCount(TradeStat stat) => MatchText(stat.Text).Count(c => c == '#');

    // Offline picker suggestions only. This does not resolve a trade ID or
    // change the literal matcher: local/clipboard wording can differ.
    public string[] PseudoTemplateSuggestions() => _byText.Values.SelectMany(group => group)
        .Where(stat => stat.Id.StartsWith("pseudo.", StringComparison.Ordinal))
        .Select(stat => DisplayTextForId(this,stat.Id))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(text => text, StringComparer.OrdinalIgnoreCase).ToArray();

    public string[] HighlightTemplateSuggestions() => _byText.Values.SelectMany(group => group)
        .Where(stat => !stat.Id.StartsWith("pseudo.", StringComparison.Ordinal) &&
            !stat.Id.StartsWith("skill.", StringComparison.Ordinal) &&
            !stat.Id.StartsWith("sanctum.", StringComparison.Ordinal))
        .Select(stat => DisplayTextForId(this,stat.Id))
        .Where(text => text.Length is > 0 and <= 400 && !text.Any(char.IsControl) && text.Count(c => c == '#') <= 12)
        .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(text => text,StringComparer.OrdinalIgnoreCase).ToArray();

    // A trade snapshot is an unverified hint source, not a reviewed mapping.
    // Never collapse multiple IDs into one just because their text is identical.
    public IReadOnlyList<TradeStat> Candidates(string mod, ModifierKind? kind) => Candidates(mod, kind, null);

    public IReadOnlyList<TradeStat> Candidates(string mod, ModifierKind? kind, string? source, ParsedItem? item = null)
    {
        var matches = Candidates(mod);
        var prefix = SourcePrefix(kind, source, item);
        if (prefix is not null) return matches.Where(x => x.Id.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        if (!string.IsNullOrWhiteSpace(source)) return []; // unrecognized source, not ordinary explicit
        return kind is null or ModifierKind.Unknown ? matches : [];
    }

    // Shared by exact-source trade resolution and base comparisons.
    internal static string? SourcePrefix(ModifierKind? kind, string? source, ParsedItem? item = null)
    {
        // Advanced item source takes precedence over prefix/suffix classification.
        // Never silently fall back to another group when the source is known.
        var sourcePrefix = source?.Trim().ToLowerInvariant() switch
        {
            "desecrated" => "desecrated.",
            "fractured" => "fractured.",
            "sanctum" => "sanctum.",
            "augment" or "rune" or "added rune" or "added augment" => "rune.",
            "bonded" => "bonded.",
            "corrupted" or "corrupted implicit" => "enchant.",
            "skill" => "skill.",
            "crafted" or "master crafted" => "crafted.",
            "enchant" => "enchant.",
            "implicit" => "implicit.",
            "explicit" => "explicit.",
            "prefix" or "suffix" => "explicit.",
            _ => null
        };
        // The game prints ordinary Relic affixes as Prefix/Suffix, but the
        // official stat IDs for that entire item category are sanctum.*.
        // Keep explicitly tagged alternate sources and unknown sources intact.
        // Never fall back to an unrelated namespace if the catalog lacks an ID.
        string? Context(string? prefix) => prefix == "explicit." && item is not null && EndgamePricing.IsRelic(item)
            ? "sanctum." : prefix;
        if (sourcePrefix is not null) return Context(sourcePrefix);
        if (!string.IsNullOrWhiteSpace(source)) return null;
        return Context(kind switch
        {
            ModifierKind.Prefix or ModifierKind.Suffix or ModifierKind.Explicit => "explicit.",
            ModifierKind.Implicit => "implicit.",
            ModifierKind.Crafted => "crafted.",
            ModifierKind.Enchant => "enchant.",
            ModifierKind.Rune => "rune.",
            ModifierKind.Unique => "explicit.",

            _ => null
        });
    }
    internal static bool IsUnscalable(string text) => Unscalable().IsMatch(Annotation().Replace(text.Trim(), ""));
    internal static string WithoutSourceTag(string text)
    {
        string previous;
        text = text.Trim();
        do
        {
            previous = text;
            text = Annotation().Replace(Unscalable().Replace(text, ""), "").Trim();
        } while (previous != text);
        return text;
    }
    internal static string Normalize(string s)
    {
        var text=MatchText(s);
        return TradeStatOverrides.Default.SignedShape(text)??Numeric().Replace(text,"#");
    }
    [GeneratedRegex(@"(?<![\d#])[0-9]+(?:\.[0-9]+)?", RegexOptions.CultureInvariant)] private static partial Regex Numeric();
    [GeneratedRegex(@"\+(?=[0-9#])", RegexOptions.CultureInvariant)] private static partial Regex PositiveSign();
    [GeneratedRegex(@"\s*\((?:explicit|implicit|crafted|enchant|rune|added rune|augment|added augment|fractured|desecrated|sanctified|sanctum|bonded|socketed|scourge)\)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Annotation();
    [GeneratedRegex(@"\s*[—–-]\s*Unscalable Value\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Unscalable();
    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)] private static partial Regex Space();
}
