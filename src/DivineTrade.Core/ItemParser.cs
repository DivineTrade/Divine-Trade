// SPDX-License-Identifier: GPL-3.0-only
namespace DivineTrade.Core;

public sealed record ItemProperty(string Label, string Value);
public sealed record ItemSection(int Number, IReadOnlyList<string> Lines);
public sealed record ParsedItem(string ItemClass, string Rarity, string Name, string BaseType,
    IReadOnlyList<ItemProperty> Properties, IReadOnlyList<ItemSection> OtherSections,
    IReadOnlyList<string> States, string RawText)
{
    public IReadOnlyList<ModifierGroup> Modifiers { get; init; } = [];
    public int? TabletUses { get; init; }
    public string? CanonicalBaseType { get; init; }
}

// Composition root for the clipboard grammar. Each stage is independent of WPF.
public sealed class ItemParser(ClipboardSchema schema, CommunityBaseCatalog? baseCatalog = null)
{
    private readonly ItemHeaderParser _header = new(schema);
    private readonly PropertyParser _properties = new(schema);
    private readonly ModifierParser _modifiers = new(schema);
    private readonly HashSet<string> _usageInstructions = new(
        schema.UsageInstructionSections.Select(NormalizeSectionText), StringComparer.OrdinalIgnoreCase);
    private static string NormalizeSectionText(string text) =>
        string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    private bool IsUsageInstruction(ItemSection section) =>
        _usageInstructions.Contains(NormalizeSectionText(string.Join(" ", section.Lines)));

    public bool TryParse(string? text, out ParsedItem? item)
    {
        item = null;
        if (string.IsNullOrWhiteSpace(text) || text.Length > 250_000) return false;
        var sections = ClipboardTokenizer.Tokenize(text);
        if (sections.Count == 0 || !_header.TryParse(sections[0].Lines, out var header, baseCatalog is not null) || header is null) return false;
        var body = _properties.Parse(sections.Skip(1),header.ItemClass);
        // A usage instruction is clipboard metadata, not an item effect.
        // Match only complete, known instruction blocks. Keep unknown text
        // and genuine modifier lines even when they mention Jewel Sockets.
        var mechanicalSections = body.OtherSections.Where(section => !IsUsageInstruction(section));
        int? uses = null;
        if (EndgamePricing.IsTablet(header.ItemClass))
        {
            foreach (var property in body.Properties)
                if (property.Label is "Remaining Uses" or "Uses Remaining" &&
                    int.TryParse(property.Value, out int value) && value >= 0) uses = value;
            bool KeepLine(string line)
            {
                var match = System.Text.RegularExpressions.Regex.Match(line, @"^([0-9]+) uses? remaining(?: \(implicit\))?$");
                if (!match.Success || !int.TryParse(match.Groups[1].Value, out int count)) return true;
                uses = count;
                return false;
            }
            // The game can use a plural for one extra modifier. Keep RawText intact.
            static string TabletLine(string line) => line is "Map has 1 additional random Modifiers" or
                "Map has 1 additional random Map Modifier" or "Map has 1 additional random Map Modifiers"
                ? "Map has 1 additional random Modifier" : line;
            mechanicalSections = mechanicalSections.Select(s => s with { Lines = s.Lines.Where(KeepLine).Select(TabletLine).ToArray() })
                .Where(s => s.Lines.Count > 0).ToArray();
        }
        var modifiers = ExcludeUniqueFooter(header.Rarity, _modifiers.Parse(mechanicalSections,header.ItemClass.Equals("Amulets",StringComparison.OrdinalIgnoreCase) &&
            header.Rarity.Equals("Normal",StringComparison.OrdinalIgnoreCase)));
        var parsed = new ParsedItem(header.ItemClass, header.Rarity, header.Name, header.BaseType,
            body.Properties, body.OtherSections, body.States, text)
        { Modifiers = modifiers, TabletUses = uses };
        var canonical = ItemBaseIdentity.Resolve(parsed, baseCatalog);
        if (string.IsNullOrEmpty(parsed.ItemClass))
        {
            if (canonical is null || baseCatalog is null ||
                ItemBaseIdentity.ResolveClass(canonical, baseCatalog) is not { } recoveredClass) return false;
            parsed = parsed with { ItemClass = recoveredClass };
        }
        item = parsed with { CanonicalBaseType = canonical };
        return true;
    }

    // Advanced unique item copies identify mechanical modifiers via headers.
    // Separate, unclassified sections after the last advanced modifier are
    // flavour or other footer text, irrespective of punctuation or numbers.
    // Keep source-tagged sections, unknown headers, and their continuations.
    // Basic copies have no reliable boundary, so retain their original parsing.
    private static IReadOnlyList<ModifierGroup> ExcludeUniqueFooter(
        string rarity, IReadOnlyList<ModifierGroup> modifiers)
    {
        if (!rarity.Equals("Unique", StringComparison.OrdinalIgnoreCase) ||
            !modifiers.Any(m => m.IsAdvanced && m.Kind != ModifierKind.Unknown && m.Lines.Count > 0))
            return modifiers;

        int lastAdvancedSection = modifiers.Where(m => m.IsAdvanced).Max(m => m.Section);
        var knownModifierSections = modifiers.Where(m => m.Kind != ModifierKind.Unknown)
            .Select(m => m.Section).ToHashSet();

        return modifiers.Where(m => m.Section <= lastAdvancedSection ||
            knownModifierSections.Contains(m.Section)).ToArray();
    }
}
