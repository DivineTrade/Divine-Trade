// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using DivineTrade.Core;
namespace DivineTrade.Windows;

// Maps already parsed semantic roles to theme resources. No item or mod stats live here.
internal static class ItemPresentation
{
    private static readonly Regex AnnotatedNumber = new(
        @"(?<number>[+-]?\d+(?:\.\d+)?%?(?:\s*[-–—−]\s*\d+(?:\.\d+)?%?)?)(?<tags>(?:\s*\([^()]+\))+)",
        RegexOptions.CultureInvariant);
    private static readonly Regex Tag = new(@"\(([^()]+)\)", RegexOptions.CultureInvariant);
    internal static Brush Ink(string key) => (Brush)Application.Current.FindResource(key);
    internal static Brush HighlightInk(string color)
    {
        var brush = new SolidColorBrush(ColorConverter.ConvertFromString(color) is Color parsed ? parsed : Colors.Gold);
        brush.Freeze();
        return brush;
    }
    internal static Brush Rarity(string rarity) => Ink(rarity.ToLowerInvariant() switch
    {
        "normal" => "RarityNormal", "magic" => "RarityMagic", "rare" => "RarityRare",
        "unique" => "RarityUnique", _ => "Text"
    });
    private static string? DamageKey(string role) => role.ToLowerInvariant() switch
    {
        "physical" => "DamagePhysical", "elemental" or "elemental (combined)" => "DamageElemental",
        "fire" => "DamageFire", "cold" => "DamageCold", "lightning" => "DamageLightning",
        "chaos" => "DamageChaos", _ => null
    };
    internal static Brush Damage(string role) => Ink(DamageKey(role) ?? "Text");
    internal static Brush State(string state) => Ink(state.Equals("Corrupted", StringComparison.OrdinalIgnoreCase) ? "Corrupted" : "Muted");
    internal static Brush Modifier(ModifierGroup group) => Ink(ModifierVisual.TextColorKey(group));
    internal static Brush ModifierBackground(ModifierGroup? group) =>
        ModifierVisual.BackgroundKey(group) is { } key ? Ink(key) : Brushes.Transparent;
    internal static Brush ModifierAccent(ModifierGroup? group, string fallback = "Muted") =>
        Ink(ModifierVisual.SourceAccentKey(group) ?? fallback);

    internal static IReadOnlyList<ValuePart> PropertyParts(ItemProperty property, ClipboardSchema schema)
    {
        var role = schema.Roles.FirstOrDefault(pair => pair.Value.Contains(property.Label, StringComparer.OrdinalIgnoreCase)).Key;
        string? typedKey = role is null ? null : DamageKey(role);
        var defaultKey = typedKey ?? "Text";
        var known = new HashSet<string>(schema.NumericAnnotations, StringComparer.OrdinalIgnoreCase);
        var parts = new List<ValuePart>();
        int offset = 0;
        foreach (Match match in AnnotatedNumber.Matches(property.Value))
        {
            var tags = Tag.Matches(match.Groups["tags"].Value).Cast<Match>().Select(t => t.Groups[1].Value.Trim()).ToArray();
            // Preserve any unfamiliar annotation verbatim instead of claiming we understand it.
            if (tags.Any(t => !known.Contains(t))) continue;
            if (match.Index > offset) parts.Add(new(property.Value[offset..match.Index], Ink(defaultKey)));
            var damage = tags.Select(DamageKey).FirstOrDefault(k => k is not null);
            var key = damage ?? (tags.Contains("augmented", StringComparer.OrdinalIgnoreCase) ? "Augmented" : defaultKey);
            parts.Add(new(match.Groups["number"].Value, Ink(key)));
            offset = match.Index + match.Length;
        }
        if (offset < property.Value.Length) parts.Add(new(property.Value[offset..], Ink(defaultKey)));
        return parts;
    }
    public sealed record ValuePart(string Text, Brush Ink);
}
