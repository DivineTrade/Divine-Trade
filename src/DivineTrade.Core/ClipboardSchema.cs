// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
namespace DivineTrade.Core;

// Only the clipboard grammar lives here; item bases, rolls and mod IDs do not.
public sealed class ClipboardSchema
{
    public int SchemaVersion { get; init; }
    public string Locale { get; init; } = "";
    public string ItemClass { get; init; } = "";
    public string Rarity { get; init; } = "";
    public Dictionary<string, string[]> Roles { get; init; } = new();
    public string[] NumericAnnotations { get; init; } = [];
    // Locale-specific keywords following a descending positive-magnitude roll.
    public string[] DescendingRollQualifiers { get; init; } = [];
    // Exceptional signed ranges are described by their surrounding text, not item names.
    public DescendingRollPattern[] DescendingRollPatterns { get; init; } = [];

    public string[] PropertyLabels { get; init; } = [];
    public string[] StateLines { get; init; } = [];
    // Exact, standalone non-modifier instruction blocks; whitespace is normalized.
    public string[] UsageInstructionSections { get; init; } = [];
    public string[] BuiltInSkillLines { get; init; } = [];
    public string AdvancedModifierKeyword { get; init; } = "Modifier";
    public string AdvancedTierLabel { get; init; } = "Tier";
    public string AdvancedRankLabel { get; init; } = "Rank";
    public Dictionary<string, string> ModifierHeaderKinds { get; init; } = new();
    public Dictionary<string, string> ModifierAnnotations { get; init; } = new();
    public static ClipboardSchema Load(string path)
    {
        var schema = JsonSerializer.Deserialize<ClipboardSchema>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("Empty clipboard schema.");
        if (schema.SchemaVersion != 1 || string.IsNullOrWhiteSpace(schema.ItemClass) || string.IsNullOrWhiteSpace(schema.Rarity))
            throw new InvalidDataException("Unsupported or incomplete clipboard schema.");
        foreach (var role in new[] { "physical", "elemental", "fire", "cold", "lightning", "chaos", "attackRate" })
            if (!schema.Roles.TryGetValue(role, out var labels) || labels.Length == 0 || labels.Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException($"Missing label for {role}.");
        if (schema.UsageInstructionSections is null || schema.UsageInstructionSections.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("Invalid usage instruction in clipboard schema.");
        if (schema.BuiltInSkillLines is null || schema.BuiltInSkillLines.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("Invalid built-in skill line.");
        if (schema.NumericAnnotations.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("Invalid numeric annotation in clipboard schema.");
        if (schema.DescendingRollQualifiers is null || schema.DescendingRollQualifiers.Any(string.IsNullOrWhiteSpace) ||
            schema.DescendingRollPatterns is null || schema.DescendingRollPatterns.Any(p =>
                string.IsNullOrWhiteSpace(p.Prefix) || string.IsNullOrWhiteSpace(p.Suffix)))
            throw new InvalidDataException("Invalid descending-roll configuration.");
        var all = schema.Roles.Values.SelectMany(x => x).ToArray();
        if (all.Distinct(StringComparer.OrdinalIgnoreCase).Count() != all.Length)
            throw new InvalidDataException("Clipboard role labels must be unique.");
        if (string.IsNullOrWhiteSpace(schema.AdvancedModifierKeyword) || string.IsNullOrWhiteSpace(schema.AdvancedTierLabel) || string.IsNullOrWhiteSpace(schema.AdvancedRankLabel))
            throw new InvalidDataException("Invalid advanced modifier grammar.");
        foreach (var map in new[] { schema.ModifierHeaderKinds, schema.ModifierAnnotations })
            if (map.Any(p => string.IsNullOrWhiteSpace(p.Key) || !Enum.TryParse<ModifierKind>(p.Value, true, out var kind) || !Enum.IsDefined(kind)))
                throw new InvalidDataException("Invalid modifier kind mapping.");
        return schema;
    }
}

// A reusable grammar rule for signed or otherwise nonstandard descending ranges.
public sealed class DescendingRollPattern
{
    public string Prefix { get; init; } = "";
    public string Suffix { get; init; } = "";
    public bool RequireNegativeEndpoints { get; init; }
}
