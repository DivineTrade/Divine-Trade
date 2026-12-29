// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace DivineTrade.Core;

// A locally reviewed mapping is separate from the unverified text candidate catalog.
// This file is a user-controlled trust input, not a signature or proof of server semantics.
public sealed record TradeMappingRule(string Key, string ItemClass, string Kind, string? Source, string? Affix,
    string? Template, string? PseudoId, string[] PseudoRuleIds, string TradeId, string Reduction, decimal Factor, string Evidence);
public sealed record TradeMappingDocument(int SchemaVersion, string Language, string Revision, string[] Leagues, TradeMappingRule[] Rules);
public sealed record ResolvedTradeMapping(string Id, decimal Factor, string Reduction, string Evidence, string Revision, IReadOnlyList<string> Leagues)
{
    public string? RuleKey { get; init; }
}

public sealed class TradeMappings
{
    private const string Slot = "{n}";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { RespectRequiredConstructorParameters = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private readonly TradeMappingDocument _document;
    private readonly (TradeMappingRule Rule, Regex? Pattern)[] _rules;
    public string Revision => _document.Revision;
    public int Count => _rules.Length;
    private TradeMappings(TradeMappingDocument doc)
    {
        _document = doc;
        _rules = doc.Rules.Select(r => (r, r.Template is null ? null : new Regex("\\A" +
            string.Join(@"([+-]?[0-9]+(?:\.[0-9]+)?)", r.Template.Split(Slot, StringSplitOptions.None).Select(Regex.Escape)) + "\\z",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking))).ToArray();
    }
    public static TradeMappings Load(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length is <= 0 or > 2_000_000) throw new InvalidDataException("Invalid trade mapping file size.");
        var bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        return Decode(bytes);
    }
    public static TradeMappings Decode(byte[] bytes)
    {
        if (bytes.Length is <= 0 or > 2_000_000) throw new InvalidDataException("Invalid trade mapping file size.");
        return Create(JsonSerializer.Deserialize<TradeMappingDocument>(bytes, Json) ?? throw new InvalidDataException("Missing trade mapping document."));
    }
    public static TradeMappings Create(TradeMappingDocument doc)
    {
        static bool Text(string? s, int max = 180) => !string.IsNullOrWhiteSpace(s) && s.Length <= max && !s.Any(char.IsControl);
        if (doc.SchemaVersion != 1 || doc.Language != "en" || !Text(doc.Revision) || doc.Leagues is not { Length: > 0 and <= 100 } ||
            doc.Leagues.Any(l => !TradeLeagueOptions.IsValidName(l)) || doc.Leagues.Distinct(StringComparer.Ordinal).Count() != doc.Leagues.Length ||
            doc.Rules is not { Length: <= 5000 }) throw new InvalidDataException("Invalid trade mapping document.");
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in doc.Rules)
        {
            if (r is null || !Text(r.Key) || !keys.Add(r.Key) || !Text(r.ItemClass) || !Text(r.Evidence, 500) ||
                !TradeFilters.IsSupportedStatId(r.TradeId, r.PseudoId is not null) || r.Factor == 0 || r.Factor is < -1000m or > 1000m ||
                r.PseudoRuleIds is null || r.PseudoRuleIds.Any(p => !Text(p)) || r.PseudoRuleIds.Distinct(StringComparer.Ordinal).Count() != r.PseudoRuleIds.Length)
                throw new InvalidDataException("Invalid trade mapping rule.");
            if (r.PseudoId is not null)
            {
                if (!Text(r.PseudoId) || r.Kind != "Pseudo" || r.Source is not null || r.Affix is not null || r.Template is not null ||
                    r.Reduction != "single" || r.PseudoRuleIds.Length == 0) throw new InvalidDataException("Invalid pseudo mapping rule.");
            }
            else
            {
                if (!Enum.TryParse<ModifierKind>(r.Kind, out var kind) || !Enum.IsDefined(kind) || kind == ModifierKind.Unknown || kind.ToString() != r.Kind ||
                    !Text(r.Template, 500) || r.PseudoRuleIds.Length != 0 || (r.Source is not null && !Text(r.Source)) || (r.Affix is not null && !Text(r.Affix)))
                    throw new InvalidDataException("Invalid exact mapping context.");
                var template = r.Template!;
                int slots = template.Split(Slot, StringSplitOptions.None).Length - 1;
                if (template.Replace(Slot, "", StringComparison.Ordinal).Any(c => c is '{' or '}') ||
                    !(r.Reduction switch { "presence" => slots <= 2 && r.Factor == 1, "single" => slots == 1, "sum" or "average" => slots == 2, _ => false }))
                    throw new InvalidDataException("Invalid mapping reduction or numeric template.");
            }
        }
        return new(doc);
    }
    internal TradeFilterRow Resolve(TradeFilterRow row, ParsedItem item, PseudoStatRow? pseudo, ModifierGroup? group, ModifierLine? line)
    {
        if (!row.IsStat) return row;
        // Reject unclassified/ordinary basic text: automatic exact mappings require advanced context.
        if (pseudo is null && (group is null || !group.IsAdvanced || line is null || line.Rolls.Any(r => !r.IsWithinRange))) return row;
        var matches = new List<(TradeMappingRule Rule, decimal? Actual)>();
        foreach (var (rule, pattern) in _rules)
        {
            if (rule.ItemClass != item.ItemClass) continue;
            if (pseudo is not null)
            {
                if (rule.PseudoId == pseudo.Id && pseudo.Contributions.Count > 0 && pseudo.Contributions.All(c => rule.PseudoRuleIds.Contains(c.RuleId, StringComparer.Ordinal)))
                    matches.Add((rule, pseudo.Value));
                continue;
            }
            if (rule.PseudoId is not null || group is null || line is null || pattern is null || rule.Kind != group.Kind.ToString() ||
                rule.Source != group.Source || (rule.Affix is not null && rule.Affix != group.Name)) continue;
            var match = pattern.Match(row.Label);
            if (!match.Success) continue;
            var values = new List<decimal>();
            bool valid = true;
            for (int i = 1; i < match.Groups.Count; i++)
            {
                if (!decimal.TryParse(match.Groups[i].Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) || n is < -1_000_000_000m or > 1_000_000_000m)
                { valid = false; break; }
                values.Add(n);
            }
            if (!valid || (line.Rolls.Count != 0 && !line.Rolls.Select(r => r.Actual).SequenceEqual(values))) continue;
            decimal? actual = rule.Reduction switch { "single" => values[0], "sum" => values.Sum(), "average" => values.Sum() / 2m, _ => null };
            if (actual is < -1_000_000_000m or > 1_000_000_000m) continue;
            matches.Add((rule, actual));
        }
        if (matches.Count == 0) return row;
        if (matches.Count != 1) return row with { Hint = row.Hint + "\nConflicting local rules: automatic ID withheld." };
        var (selected, value) = matches[0];
        var mapping = new ResolvedTradeMapping(selected.TradeId, selected.Factor, selected.Reduction, selected.Evidence, Revision, _document.Leagues) { RuleKey = selected.Key };
        return row with { Actual = value, Mapping = mapping, Hint = row.Hint + $"\nReviewed local mapping: {selected.Reduction} · factor {selected.Factor.ToString(CultureInfo.InvariantCulture)} · {Revision}\nEvidence: {selected.Evidence}" };
    }
}
