// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace DivineTrade.Core;

public sealed record PseudoStatDefinition(string Id, string Label, string Unit, string Scope);
public sealed record PseudoRule(string Id, string Template, string[] Kinds, string[] ItemClasses, string[] Targets)
{
    // Ordinary affixes remain eligible by kind. Special sources must be explicitly
    // opted into by the rule; old schema-1 documents retain their previous behavior.
    public string[] Sources { get; init; } = [];
}
public sealed record PseudoAggregate(string Id, string Label, string[] Inputs);
public sealed record PseudoRuleDocument(int SchemaVersion, string Language, PseudoStatDefinition[] Stats, PseudoRule[] Rules, PseudoAggregate[] Aggregates);
public sealed record PseudoContribution(string StatId, decimal Value, ModifierGroup Group, ModifierLine Line, string RuleId);
public sealed record PseudoStatRow(string Id, string Label, string Unit, string Scope, decimal Value,
    IReadOnlyList<PseudoContribution> Contributions, bool IsAggregate);
public sealed record PseudoResult(IReadOnlyList<PseudoStatRow> Rows, int RecognizedLines, int UnrecognizedLines, string? Warning = null);

// A narrow, explicit English clipboard vocabulary, NOT a trade-ID or internal-stat mapping.
// Unknown and conditional wording is not interpreted; known special sources require an explicit rule opt-in.
public sealed class PseudoStats
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { RespectRequiredConstructorParameters = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private const string Slot = "{value}";
    private readonly PseudoRuleDocument _document;
    private readonly Dictionary<string, PseudoStatDefinition> _stats;
    private readonly (PseudoRule Rule, Regex Pattern)[] _rules;
    private PseudoStats(PseudoRuleDocument document)
    {
        _document = document;
        _stats = document.Stats.ToDictionary(s => s.Id, StringComparer.Ordinal);
        _rules = document.Rules.Select(r => (Rule: r, Pattern: new Regex("\\A" + Regex.Escape(r.Template[..r.Template.IndexOf(Slot, StringComparison.Ordinal)]) +
            @"(?<value>[+-]?[0-9]+(?:\.[0-9]+)?)" + Regex.Escape(r.Template[(r.Template.IndexOf(Slot, StringComparison.Ordinal) + Slot.Length)..]) + "\\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking))).ToArray();
    }
    public static PseudoStats Load(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length is <= 0 or > 131072) throw new InvalidDataException("Invalid pseudo-rule file size.");
        var bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        return Decode(bytes);
    }
    public static PseudoStats Decode(byte[] bytes)
    {
        if (bytes.Length is <= 0 or > 131072) throw new InvalidDataException("Invalid pseudo-rule file size.");
        var doc = JsonSerializer.Deserialize<PseudoRuleDocument>(bytes, Json) ?? throw new InvalidDataException("Missing pseudo rules.");
        return Create(doc);
    }
    public static PseudoStats Create(PseudoRuleDocument doc)
    {
        static bool Text(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160 && !s.Any(char.IsControl);
        static bool Unique(string[]? values) => values is not null && values.All(Text) && values.Distinct(StringComparer.Ordinal).Count() == values.Length;
        if (doc.SchemaVersion != 1 || doc.Language != "en" || doc.Stats is not { Length: > 0 and <= 100 } ||
            doc.Rules is not { Length: > 0 and <= 200 } || doc.Aggregates is not { Length: <= 50 })
            throw new InvalidDataException("Unsupported pseudo-rule schema.");
        if (doc.Stats.Any(s => s is null || !Text(s.Id) || !Text(s.Label) || s.Unit is not ("percent" or "flat") ||
            s.Scope is not ("unconditional" or "weapon-context" or "explicit-global")) || !Unique(doc.Stats.Select(s => s.Id).ToArray()))
            throw new InvalidDataException("Invalid pseudo stat definition.");
        var stats = doc.Stats.ToDictionary(s => s.Id, StringComparer.Ordinal);
        foreach (var r in doc.Rules)
        {
            if (r is null || !Text(r.Id) || !Text(r.Template) || r.Template.Split(Slot, StringSplitOptions.None).Length != 2 ||
                r.Template.Replace(Slot, "", StringComparison.Ordinal).Any(c => c is '{' or '}') ||
                !Unique(r.Kinds) || r.Kinds.Length == 0 || r.Kinds.Any(k => k is not ("Prefix" or "Suffix" or "Implicit" or "Explicit" or "Crafted" or "Unique")) ||
                !Unique(r.Sources) || r.Sources.Any(source => source is not ("Crafted" or "Master Crafted" or "Desecrated" or "Fractured")) ||
                !Unique(r.ItemClasses) || !Unique(r.Targets) || r.Targets.Length == 0 || r.Targets.Any(t => !stats.ContainsKey(t)))
                throw new InvalidDataException("Invalid pseudo rule.");
            var first = stats[r.Targets[0]];
            if (r.Targets.Any(t => stats[t].Scope != first.Scope || stats[t].Unit != first.Unit) ||
                first.Scope == "weapon-context" && (r.ItemClasses.Length == 0 || !r.Kinds.SequenceEqual(new[]{"Prefix"})) ||
                first.Scope != "unconditional" && (r.Sources.Length > 0 || r.Kinds.Contains("Crafted")) ||
                r.Kinds.Contains("Crafted") && !r.Sources.Contains("Crafted"))
                throw new InvalidDataException("Incompatible pseudo-rule targets or missing weapon context.");
        }
        if (!Unique(doc.Rules.Select(r => r.Id).ToArray()) || !Unique(doc.Rules.Select(r => r.Template).ToArray()))
            throw new InvalidDataException("Duplicate pseudo rule.");
        foreach (var a in doc.Aggregates)
        {
            if (a is null || !Text(a.Id) || !Text(a.Label) || stats.ContainsKey(a.Id) || !Unique(a.Inputs) || a.Inputs.Length < 2 || a.Inputs.Any(i => !stats.ContainsKey(i)))
                throw new InvalidDataException("Invalid pseudo aggregate.");
            var first = stats[a.Inputs[0]];
            if (first.Scope != "unconditional" || a.Inputs.Any(i => stats[i].Scope != first.Scope || stats[i].Unit != first.Unit))
                throw new InvalidDataException("Cannot combine different units or scopes.");
        }
        if (!Unique(doc.Aggregates.Select(a => a.Id).ToArray())) throw new InvalidDataException("Duplicate aggregate.");
        return new(doc);
    }
    public bool SupportsTradeId(string id) =>
        TradeStatOverrides.Default.Document.PseudoIds.Any(pair => pair.Value==id &&
            (DerivedTradeStats.Supports(pair.Key) || _stats.ContainsKey(pair.Key["pseudo:".Length..]) ||
             _document.Aggregates.Any(a=>a.Id==pair.Key["pseudo:".Length..])));

    public PseudoResult Calculate(ParsedItem item)
    {
        var contributions = new List<PseudoContribution>(); int recognized = 0;
        int total = item.Modifiers.Sum(g => g.Lines.Count);
        try
        {
            foreach (var group in item.Modifiers)
            {
                // Basic/unclassified sections can contain descriptions rather than actual affixes.
                if (!group.IsAdvanced || (string.IsNullOrWhiteSpace(group.Name) && group.Kind is (ModifierKind.Prefix or ModifierKind.Suffix))) continue;
                // Standalone crafted headers have a crafting kind rather than an affix slot.
                string? source = group.Source ?? (group.Kind == ModifierKind.Crafted ? "Crafted" : null);
                var pending = new List<PseudoContribution>(); int lines = 0;
                foreach (var line in group.Lines)
                {
                    var text = NumericText(line);
                    if (text is not null && source is not null) text = StripSourceTag(text, source);
                    if (text is null) continue;
                    var matches = _rules.Where(r => r.Rule.Kinds.Contains(group.Kind.ToString(), StringComparer.Ordinal) &&
                        (source is null || r.Rule.Sources.Contains(source, StringComparer.OrdinalIgnoreCase)) &&
                        (r.Rule.ItemClasses.Length == 0 || r.Rule.ItemClasses.Contains(item.ItemClass, StringComparer.Ordinal)) &&
                        (_stats[r.Rule.Targets[0]].Scope != "weapon-context" || item.Properties.Any(p => p.Label == "Physical Damage")))
                        .Select(r => (r.Rule, Match: r.Pattern.Match(text))).Where(r => r.Match.Success).Take(2).ToArray();
                    if (matches.Length != 1 || !decimal.TryParse(matches[0].Match.Groups["value"].Value,
                        NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)) continue;
                    if (line.Rolls.Count == 1 && value != line.Rolls[0].Actual) continue;
                    var rule = matches[0].Rule;
                    if (_stats[rule.Targets[0]].Scope != "unconditional" && value < 0) continue;
                    pending.AddRange(rule.Targets.Select(id => new PseudoContribution(id, value, group, line, rule.Id)));
                    lines++;
                }
                // A single affix repeating a semantic stat is not a second independent contribution.
                if (pending.GroupBy(c => c.StatId, StringComparer.Ordinal).Any(g => g.Count() > 1)) continue;
                contributions.AddRange(pending); recognized += lines;
            }
            // PoE2 grants two maximum Life per Strength. Preserve the original
            // Strength contributions while including their derived Life exactly once.
            contributions.AddRange(contributions.Where(c => c.StatId == "strength")
                .Select(c => c with { StatId = "life", Value = c.Value * 2m }).ToArray());
            bool suppressRarity=item.Modifiers.SelectMany(g=>g.Lines).Any(l=>
                l.Raw.Contains("Your other Modifiers to Rarity of Items found do not apply",StringComparison.OrdinalIgnoreCase) ||
                l.Raw.Contains("You cannot increase the Rarity of Items found",StringComparison.OrdinalIgnoreCase));
            var rows = new List<PseudoStatRow>();
            foreach (var s in _document.Stats)
            {
                if(s.Id=="item-rarity" && suppressRarity) continue;
                var cs = contributions.Where(c => c.StatId == s.Id).ToArray();
                if (cs.Length > 0) rows.Add(new(s.Id, s.Label, s.Unit, s.Scope, cs.Sum(c => c.Value), cs, false));
            }
            foreach (var a in _document.Aggregates)
            {
                var cs = contributions.Where(c => a.Inputs.Contains(c.StatId, StringComparer.Ordinal)).ToArray();
                if (cs.Length > 0)
                {
                    var first = _stats[a.Inputs[0]];
                    rows.Add(new(a.Id, a.Label, first.Unit, first.Scope, cs.Sum(c => c.Value), cs, true));
                }
            }
            return new(rows, recognized, total - recognized);
        }
        catch (OverflowException) { return new([], 0, total, "Numeric overflow; pseudo stats omitted."); }
    }
    private static string StripSourceTag(string text, string source)
    {
        string annotation = "(" + (source.Equals("Master Crafted", StringComparison.OrdinalIgnoreCase) ? "crafted" : source) + ")";
        return text.EndsWith(annotation, StringComparison.OrdinalIgnoreCase) ? text[..^annotation.Length].TrimEnd() : text;
    }
    private static string? NumericText(ModifierLine line)
    {
        if (line.Rolls.Count == 0) return line.Raw;
        if (line.Rolls.Count != 1) return null;
        var roll = line.Rolls[0];
        int start = line.Raw.IndexOf(roll.Raw, StringComparison.Ordinal), paren = roll.Raw.IndexOf('(');
        if (!roll.IsWithinRange || start < 0 || paren <= 0 || line.Raw.IndexOf(roll.Raw, start + roll.Raw.Length, StringComparison.Ordinal) >= 0) return null;
        return line.Raw.Remove(start, roll.Raw.Length).Insert(start, roll.Raw[..paren].TrimEnd());
    }
}
