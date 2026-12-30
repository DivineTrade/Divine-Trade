// SPDX-License-Identifier: GPL-3.0-only
namespace DivineTrade.Core;

// Exact-base comparison with independent selections and exact modifier origins.
// No selections, DPS or aggregate stats are inherited from Mods / Pseudo.
public static class BaseItemSearch
{
    internal const string ExceptionalPrefix = "Exceptional ";

    // Only inspect a confirmed base, never a magic item's decorated display name.
    private static string? BaseName(ParsedItem item) =>
        item.Rarity.Equals("Magic",StringComparison.OrdinalIgnoreCase)
            ? item.CanonicalBaseType : item.CanonicalBaseType ?? item.BaseType;

    public static bool IsExceptional(ParsedItem item) =>
        InspectionLayout.Kind(item) == InspectionKind.Equipment &&
        BaseName(item) is string name && name.StartsWith(ExceptionalPrefix,StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(name[ExceptionalPrefix.Length..]);

    public static string DefaultCorruption(ParsedItem item) =>
        !IsExceptional(item) && item.States.Contains("Corrupted",StringComparer.OrdinalIgnoreCase) ? "true" : "false";

    public static string? ExactBase(ParsedItem item)
    {
        if (InspectionLayout.Kind(item) != InspectionKind.Equipment && !IsUnrevealedUnique(item)) return null;
        var value = BaseName(item);
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (IsExceptional(item)) return value[ExceptionalPrefix.Length..].Trim();
        if (TradeStatOverrides.Default.Document.BasePrefixes.TryGetValue(item.ItemClass,out var prefix) &&
            value.StartsWith(prefix,StringComparison.Ordinal))
            return value[prefix.Length..];
        return value;
    }

    // Only the official pseudo count is used; placeholder affixes have no revealed stats.
    public const string UnrevealedStatId = "pseudo.pseudo_number_of_unrevealed_mods";
    public static int UnrevealedCount(ParsedItem item) => item.Modifiers.Sum(g =>
        g.Lines.Count(l => l.Raw.Trim().Equals("Desecrated Prefix", StringComparison.OrdinalIgnoreCase) ||
                           l.Raw.Trim().Equals("Desecrated Suffix", StringComparison.OrdinalIgnoreCase)));
    public static bool IsUnrevealedUnique(ParsedItem item) =>
        item.Rarity.Equals("Unique", StringComparison.OrdinalIgnoreCase) && UnrevealedCount(item) > 0;

    public static bool PersistentModifier(TradeFilterRow row, ModifierGroup? group) =>
        row.Field == TradeField.ExactStat && group is not null &&
        (group.Kind == ModifierKind.Implicit || IsFractured(group) || IsAnointment(row,group));

    // Retain every supported original affix as a candidate, but never confuse
    // a fractured, desecrated or crafted stat with its comparable explicit ID.
    private static string? ModifierPrefix(TradeFilterRow row, ModifierGroup? group, ParsedItem? item)
    {
        if (row.Field != TradeField.ExactStat || group is null ||
            group is { IsAdvanced: true, Kind: ModifierKind.Unknown } ||
            group.Kind is ModifierKind.Rune or ModifierKind.Unique) return null;
        var prefix = TradeStatCatalog.SourcePrefix(CanonicalStatResolver.CandidateKind(group), group.Source, item);
        return prefix is "explicit." or "implicit." or "fractured." or "desecrated." or
            "crafted." or "enchant." or "sanctum." or "bonded." ? prefix : null;
    }

    public static bool IncludesModifier(ParsedItem item, TradeFilterRow row, ModifierGroup? group) =>
        ModifierPrefix(row, group, item) is not null &&
        (!IsUnrevealedUnique(item) || PersistentModifier(row, group));

    public static bool RequiresRolledRarity(TradeFilterRow row, ModifierGroup? group, ParsedItem? item = null) =>
        row.Field == TradeField.PseudoStat && row.Key.StartsWith("pseudo:empty-", StringComparison.Ordinal) ||
        ModifierPrefix(row, group, item) is "explicit." or "fractured." or "desecrated." or "crafted." or "sanctum.";

    public static bool HasExactSource(TradeFilterChoice choice, ModifierGroup? group, ParsedItem? item = null)
    {
        var prefix = ModifierPrefix(choice.Row, group, item);
        if (prefix is null) return false;
        if (IsAnointment(choice.Row, group)) return IsAnointmentId(choice.TradeId);
        bool Valid(string id) => TradeFilters.IsSupportedStatId(id, false) && id.StartsWith(prefix, StringComparison.Ordinal);
        return choice.Row.Mapping is null && (TradeFilters.HasAlternatives(choice.Row)
            ? choice.TradeId.Length == 0 && choice.Row.Alternative!.Ids.All(Valid)
            : Valid(choice.TradeId));
    }

    public static bool IsFracturedItem(ParsedItem item) =>
        item.Modifiers.Any(IsFractured) || item.States.Any(s => s is "Fractured" or "Fractured Item");

    // EE2 exact preset: high-tier ordinary rolls, implicit/enchant and
    // fractured modifiers; crafted/desecrated and lesser rolls are opt-in.
    // In a fractured base prioritize the fracture over replaceable rolls.
    public static bool DefaultModifier(ParsedItem item, TradeFilterChoice choice, ModifierGroup? group, int maxTier)
    {
        if (!IncludesModifier(item, choice.Row, group) || !HasExactSource(choice, group, item)) return false;
        var prefix = ModifierPrefix(choice.Row, group, item);
        return prefix switch
        {
            "fractured." or "enchant." => true,
            "implicit." => maxTier > 0 && !IsFracturedItem(item) && !IsUnrevealedUnique(item),
            "explicit." => maxTier > 0 && !IsFracturedItem(item) && item.Rarity is "Magic" or "Rare" &&
                group!.Tier is > 0 && group.Tier <= maxTier,
            _ => false
        };
    }

    // Distinct from pseudo totals: actual unoccupied crafting slots. Only
    // count complete advanced affixes with a known capacity. Do not infer
    // extra or altered capacities from unverified clipboard descriptions.
    public static TradeFilterRow? EmptyModifierRow(ParsedItem item)
    {
        if (FreeSlots(item) is not {} slots || slots.Prefix + slots.Suffix == 0) return null;
        return SlotRow(slots.Prefix==0 ? "suffix" : slots.Suffix==0 ? "prefix" : "affix", slots.Prefix+slots.Suffix);
    }

    internal static TradeFilterRow SlotRow(string slot,int free) =>
        new("pseudo:empty-" + slot, TradeField.PseudoStat, "Empty " + slot + " slots", free, null, "Minimum proven free modifier slots");

    internal static (int Prefix,int Suffix)? FreeSlots(ParsedItem item)
    {
        if (item.Rarity is not ("Magic" or "Rare") || item.States.Any(s =>
            s is "Unidentified" or "Corrupted" or "Twice Corrupted" or "Sanctified" or "Mirrored" or "Unmodifiable") ||
            item.Modifiers.Any(g => g.Lines.Any(l =>
                l.Raw.Contains("Prefix Modifier", StringComparison.OrdinalIgnoreCase) ||
                l.Raw.Contains("Suffix Modifier", StringComparison.OrdinalIgnoreCase)))) return null;
        var category = TradeCategories.ForItemClass(item.ItemClass)?.Id;
        if (category is null || !(category.StartsWith("weapon.", StringComparison.Ordinal) ||
            category.StartsWith("armour.", StringComparison.Ordinal) || category.StartsWith("accessory.", StringComparison.Ordinal) ||
            category is "jewel" or "flask" or "flask.charm" or "sanctum.relic")) return null;
        // A missing generation or unexpected source could hide an occupied slot.
        if (item.Modifiers.Any(g => g.Kind switch
        {
            ModifierKind.Prefix or ModifierKind.Suffix => !g.IsAdvanced ||
                TradeStatCatalog.SourcePrefix(g.Kind, g.Source) is not ("explicit." or "fractured." or "crafted." or "desecrated."),
            ModifierKind.Implicit or ModifierKind.Enchant or ModifierKind.Rune => false,
            _ => true
        })) return null;
        int cap = item.Rarity == "Magic" ? 1 : category is "jewel" or "sanctum.relic" ? 2 : 3;
        int prefix = item.Modifiers.Count(g => g.Kind == ModifierKind.Prefix);
        int suffix = item.Modifiers.Count(g => g.Kind == ModifierKind.Suffix);
        if (prefix + suffix == 0 || prefix > cap || suffix > cap) return null;
        return (cap-prefix,cap-suffix);
    }

    public const string AnointmentPrefix="enchant.stat_2954116742|";
    internal static bool IsAllocationText(string text) =>
        text.StartsWith("Allocates ",StringComparison.OrdinalIgnoreCase) && text.Length>10 &&
        char.IsLetter(text[10]) && !text.Contains('\n');

    public static bool IsAnointment(TradeFilterRow row,ModifierGroup? group) =>
        row.Field==TradeField.ExactStat && group?.Kind==ModifierKind.Enchant && IsAllocationText(row.Label);

    public static bool IsAnointmentId(string id) =>
        id.StartsWith(AnointmentPrefix,StringComparison.Ordinal) && TradeFilters.IsSupportedStatId(id,false);

    public static bool IsFractured(ModifierGroup? group) =>
        string.Equals(group?.Source, "Fractured", StringComparison.OrdinalIgnoreCase);

    public static string DefaultRarity(ParsedItem item) => IsExceptional(item) ? "any" : item.Rarity.ToLowerInvariant() switch
    {
        "normal" => "normal", "magic" => "magic", "rare" => "rare", "unique" => "unique", _ => "nonunique"
    };

    public static IReadOnlyList<TradeFilterChoice> Choices(ParsedItem item, string rarity,
        IEnumerable<TradeFilterChoice> selectedBaseRows)
    {
        var exact = ExactBase(item) ?? throw new InvalidDataException("Exact base is unavailable.");
        bool omitRarity=rarity=="any" && (IsUnrevealedUnique(item) || IsExceptional(item));
        if (!omitRarity && rarity is not ("normal" or "magic" or "rare" or "nonunique") && !(rarity == "unique" && IsUnrevealedUnique(item)))
            throw new InvalidDataException("Choose a non-unique rarity for the base search.");
        var rows = new List<TradeFilterChoice>
        {
            new(new("base", TradeField.BaseType, "Base / type", null, exact, "Exact inspected base."), true, Option: exact),
            new(new("rarity", TradeField.Rarity, "Rarity", null, rarity, "Base rarity."), true, Option: rarity)
        };
        if(omitRarity)rows.RemoveAll(c=>c.Row.Field==TradeField.Rarity);
        if (IsUnrevealedUnique(item))
        {
            rows.Add(new(new("name", TradeField.UniqueName, "Unique name", null, item.Name, "Exact unique identity."), true, Option: item.Name));
            // The inspected number is a minimum, matching the player's verified trade URL.
            rows.Add(new(new("unrevealed-count", TradeField.PseudoStat, "Unrevealed Modifiers",
                UnrevealedCount(item), null, "Official unrevealed modifier count."), true,
                Minimum: UnrevealedCount(item).ToString(System.Globalization.CultureInfo.InvariantCulture), TradeId: UnrevealedStatId));
        }
        var empty = EmptyModifierRow(item);
        foreach (var choice in selectedBaseRows)
        {
            if (choice.Row.Field == TradeField.ItemLevel) { rows.Add(choice); continue; }
            if (empty is not null && choice.Row.Key == empty.Key && choice.Row.Field == TradeField.PseudoStat)
            {
                if (choice.Selected && (rarity == "normal" || choice.TradeId != TradeStatOverrides.Default.Document.PseudoIds.GetValueOrDefault(empty.Key)))
                    throw new InvalidDataException("Empty modifier slots require a rolled rarity and the official slot-count filter.");
                rows.Add(choice);
                continue;
            }
            if (choice.Row.Field != TradeField.ExactStat) continue;
            var parts=choice.Row.Key.Split(':');
            if (parts.Length != 3 || parts[0] != "mod" || !int.TryParse(parts[1],out int index) ||
                index < 0 || index >= item.Modifiers.Count) continue;
            var group=item.Modifiers[index];
            if (!IncludesModifier(item,choice.Row,group)) continue;
            if (choice.Selected)
            {
                if (rarity == "normal" && RequiresRolledRarity(choice.Row,group,item))
                    throw new InvalidDataException("Select magic, rare or non-unique rarity for this rolled modifier: " + choice.Row.Label);
                if (!HasExactSource(choice,group,item))
                    throw new InvalidDataException("Base stat requires the official ID for its original source: " + choice.Row.Label);
            }
            rows.Add(choice);
        }
        return rows;
    }
}
