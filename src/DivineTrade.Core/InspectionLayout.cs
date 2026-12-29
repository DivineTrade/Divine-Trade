// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.RegularExpressions;

namespace DivineTrade.Core;

// Presentation and trade routing for the inspected item.
public enum InspectionKind { Equipment, Unique, Gem, Currency, Other, Endgame }
public sealed record InspectionRow(TradeFilterRow Row, ModifierGroup? Group, bool Selected, bool Highlighted, bool Searchable = true, string? CurrentOption = null);

public static class InspectionLayout
{
    private static readonly string[] Attributes = ["pseudo:strength", "pseudo:dexterity", "pseudo:intelligence"];
    // A new draft always opens compact. Keep the dedicated base searches
    // for white equipment and unrevealed uniques.
    public static bool StartsInBaseMode(ParsedItem item) =>
        ((Kind(item)==InspectionKind.Equipment && item.Rarity.Equals("Normal",StringComparison.OrdinalIgnoreCase))
         || BaseItemSearch.IsUnrevealedUnique(item)) && BaseItemSearch.ExactBase(item)!=null;

    public static InspectionKind Kind(ParsedItem item)
    {
        if (item.Rarity.Equals("Unique", StringComparison.OrdinalIgnoreCase)) return InspectionKind.Unique;
        if (EndgamePricing.IsEndgame(item)) return InspectionKind.Endgame;
        if (EndgamePricing.IsFixedCommodity(item)) return InspectionKind.Currency;
        if (item.Rarity.Equals("Gem", StringComparison.OrdinalIgnoreCase) ||
            item.ItemClass.Equals("Gems", StringComparison.OrdinalIgnoreCase) ||
            item.ItemClass.EndsWith(" Gems", StringComparison.OrdinalIgnoreCase)) return InspectionKind.Gem;
        if (item.Rarity.Equals("Currency", StringComparison.OrdinalIgnoreCase) ||
            item.ItemClass.Equals("Currency", StringComparison.OrdinalIgnoreCase) ||
            item.ItemClass.Equals("Currency Item", StringComparison.OrdinalIgnoreCase) ||
            item.ItemClass.Equals("Stackable Currency", StringComparison.OrdinalIgnoreCase))
            return InspectionKind.Currency;
        if (item.Rarity.Equals("Rare", StringComparison.OrdinalIgnoreCase) ||
            item.Rarity.Equals("Magic", StringComparison.OrdinalIgnoreCase) ||
            item.Rarity.Equals("Normal", StringComparison.OrdinalIgnoreCase)) return InspectionKind.Equipment;
        return InspectionKind.Other;
    }

    public static bool IdentityOnly(InspectionKind kind) => kind is InspectionKind.Gem or InspectionKind.Currency;
    public static string Title(ParsedItem item) => Kind(item) switch
    {
        InspectionKind.Unique => item.Name,
        InspectionKind.Gem or InspectionKind.Currency => item.BaseType,
        InspectionKind.Endgame => EndgamePricing.ExactBase(item) ?? TradeCategories.ForItemClass(item.ItemClass)?.Label ?? item.ItemClass,
        InspectionKind.Equipment => EquipmentTitle(item),
        _ => TradeCategories.ForItemClass(item.ItemClass)?.Label ?? item.ItemClass
    };
    private static string EquipmentTitle(ParsedItem item)
    {
        var name = item.Rarity.Equals("Normal", StringComparison.OrdinalIgnoreCase)
            ? item.CanonicalBaseType ?? item.BaseType
            : item.Name;
        if (string.IsNullOrWhiteSpace(name)) name = item.BaseType;
        var category = TradeCategories.ForItemClass(item.ItemClass)?.Label ?? item.ItemClass;
        return string.IsNullOrWhiteSpace(category) ? name : name + " · " + category;
    }
    public static string State(ParsedItem item)
    {
        var states = item.States.Where(s => !s.Equals("Corrupted", StringComparison.OrdinalIgnoreCase)).ToList();
        if (Kind(item) != InspectionKind.Currency)
            states.Insert(0, item.States.Contains("Corrupted", StringComparer.OrdinalIgnoreCase) ? "Corrupted" : "Not corrupted");
        return string.Join(" · ", states);
    }

    // Fallback when no smart profile could be loaded. Level is
    // opt-in, quality and sockets are the same-or-better comparisons.
    public static IReadOnlyList<SiteValue> DefaultGemFilters(IReadOnlyDictionary<string,string> detected) =>
        new[] { "gem_sockets", "quality" }.Where(k => detected.TryGetValue(k, out var value) &&
            int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n > 0)
            .Select(k => new SiteValue(k, detected[k])).ToArray();

    // Exceptional bases target at least three sockets independently of the copied count.
    // Keep the existing automatic selection for ordinary three-socket body armours.
    public static IReadOnlyList<SiteValue> DefaultBaseFilters(ParsedItem item, IReadOnlyDictionary<string,string> detected) =>
        BaseItemSearch.IsExceptional(item) ||
        (item.ItemClass.Equals("Body Armours", StringComparison.OrdinalIgnoreCase) &&
         detected.TryGetValue("rune_sockets", out var sockets) && sockets == "3")
            ? [new SiteValue("rune_sockets", "3")]
            : [];

    internal static string? GemSocketCount(string value)
    {
        string v = value.Trim();
        if (v.EndsWith(" (augmented)", StringComparison.OrdinalIgnoreCase)) v = v[..^12].TrimEnd();
        if (int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n is >= 0 and <= 12)
            return n.ToString(CultureInfo.InvariantCulture);
        if (Regex.IsMatch(v, @"^S(?:\s+S)*$", RegexOptions.CultureInvariant) && v.Count(c => c == 'S') <= 12)
            return v.Count(c => c == 'S').ToString(CultureInfo.InvariantCulture);
        return null;
    }

    // View policy only. Rows, IDs, numeric bounds, and selections stay in
    // the same draft. Selected/highlighted filters cannot be hidden here.
    public static IReadOnlySet<string> HiddenInCompact(InspectionKind kind, IReadOnlyList<InspectionRow> rows)
    {
        var hidden = new HashSet<string>(StringComparer.Ordinal);
        bool Protected(InspectionRow r) => r.Selected || r.Highlighted;
        void Hide(InspectionRow r) { if (!Protected(r)) hidden.Add(r.Row.Key); }
        var pseudo = rows.Where(r => r.Row.Field == TradeField.PseudoStat).ToArray();
        if (kind == InspectionKind.Unique)
        {
            foreach (var r in rows.Where(r => (r.Row.Field is TradeField.TotalDps or TradeField.PhysicalDps or
                TradeField.ElementalDps or TradeField.AttacksPerSecond) || r.Row.Field == TradeField.PseudoStat ||
                (r.Row.Field == TradeField.ExactStat && !r.Row.IsNumeric &&
                    r.Group?.Kind is not (ModifierKind.Rune or ModifierKind.Implicit or ModifierKind.Unknown))))
                Hide(r);
            return hidden;
        }
        if (kind != InspectionKind.Equipment) return hidden;

        // Only suppress redundant aggregate views, never the active filter.
        // Equal contribution keys alone are not equality: +all attributes
        // has three different values in the sum.
        foreach (var r in pseudo.Where(r=>!r.Searchable)) Hide(r);
        InspectionRow? Get(string key) => pseudo.FirstOrDefault(r => r.Row.Key == key && r.Searchable);
        void Family(string sum, string[] members, bool preferSum)
        {
            var aggregate = Get(sum);
            if (aggregate is null) return;
            var actual = members.Select(Get).OfType<InspectionRow>().Where(r => r.Row.Actual is > 0).ToArray();
            if (actual.Length == 1 && actual[0].Row.Actual == aggregate.Row.Actual)
                Hide(aggregate);
            else if (preferSum && actual.Length > 1 && aggregate.Row.Actual is > 0)
                foreach (var r in actual) Hide(r);
        }
        // EE2 keeps ordinary item rarity as a normal modifier. A one-source
        // rarity aggregate is a more expensive, different search (implicit + explicit).
        // Prefer the resolvable original in compact view; keep the sum deliberately
        // selectable in All filters. Multi-source totals remain useful.
        var rarity = Get("pseudo:item-rarity");
        if (rarity is not null && TradeFilters.HasRarityAggregate(rarity.Row) &&
            rarity.Row.SourceKeys.Count == 1 && rows.Any(r =>
                r.Searchable && r.Row.Field == TradeField.ExactStat &&
                r.Row.SourceKeys.SequenceEqual(rarity.Row.SourceKeys, StringComparer.Ordinal) &&
                r.Row.Actual == rarity.Row.Actual))
            Hide(rarity);

        Family("pseudo:attribute-sum", Attributes, true);
        // A visible aggregate is the convenient way to search an ordinary
        // contribution. Its exact source remains accessible in All filters.
        var covered = pseudo.Where(r => r.Searchable && !hidden.Contains(r.Row.Key)).SelectMany(r => r.Row.SourceKeys).ToHashSet(StringComparer.Ordinal);
        foreach (var r in rows.Where(r => r.Row.Field == TradeField.ExactStat &&
            (r.Group?.Kind is ModifierKind.Prefix or ModifierKind.Suffix or ModifierKind.Explicit) &&
            string.IsNullOrWhiteSpace(r.Group?.Source) && r.Row.SourceKeys.Count == 1 && r.Row.SourceKeys.All(covered.Contains)))
            Hide(r);

        var total = rows.FirstOrDefault(r => r.Row.Field == TradeField.TotalDps);
        var physical = rows.FirstOrDefault(r => r.Row.Field == TradeField.PhysicalDps);
        var elemental = rows.FirstOrDefault(r => r.Row.Field == TradeField.ElementalDps);
        if (total?.Row.Actual is > 0 &&
            (total.Row.Actual == physical?.Row.Actual || total.Row.Actual == elemental?.Row.Actual)) Hide(total);
        return hidden;
    }

    public static ModifierRoll? UniqueRoll(InspectionKind kind, TradeFilterRow row, ModifierGroup? group)
    {
        if (kind != InspectionKind.Unique || row.Field != TradeField.ExactStat || row.SourceKeys.Count > 1 || group is null) return null;
        var key = row.Key.Split(':');
        if (key.Length != 3 || !int.TryParse(key[2], out int line) || line < 0 || line >= group.Lines.Count) return null;
        var rolls = group.Lines[line].Rolls;
        return rolls.Count == 1 && rolls[0].IsWithinRange && rolls[0].Max > rolls[0].Min && rolls[0].Min >= -1_000_000_000m && rolls[0].Max <= 1_000_000_000m &&
            row.Actual == rolls[0].Actual ? rolls[0] : null;
    }

    // A missing API property is displayed as unavailable; no invented
    // quality, sockets, stack size or per-unit price. No additional fetch.
    public static IReadOnlyList<string> ListingColumns(InspectionKind kind) => kind switch
    {
        InspectionKind.Gem => ["PRICE", "LEVEL", "SOCKETS", "QUALITY", "LISTED"],
        InspectionKind.Currency => ["PRICE", "STACK", "LISTED"],
        InspectionKind.Unique => ["PRICE", "LISTED"],
        _ => ["PRICE", "iLVL", "LISTED"]
    };
    public static IReadOnlyList<string> ListingDetails(InspectionKind kind, PricingListing listing)
    {
        string? Prop(params string[] labels)
        {
            var candidates = listing.Properties.Select(p => p.Split(':', 2, StringSplitOptions.TrimEntries))
                .Where(p => p.Length == 2 && labels.Contains(p[0], StringComparer.OrdinalIgnoreCase))
                .Select(p => p[1]).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            return candidates.Length == 1 ? candidates[0] : null;
        }
        string Number(string? text, bool percent = false)
        {
            var m = Regex.Match(text ?? "", @"^\+?([0-9]{1,9})(?:%)?(?: \(augmented\))?$", RegexOptions.CultureInvariant);
            return m.Success ? m.Groups[1].Value + (percent ? "%" : "") : "—";
        }
        string Int(int? n) => n?.ToString(CultureInfo.InvariantCulture) ?? "—";
        string Stack()
        {
            if (listing.StackSize is > 0) return Int(listing.StackSize);
            var m = Regex.Match(Prop("Stack Size") ?? "", @"^([0-9]{1,9})\s*(?:/\s*[0-9]{1,9})?$");
            return m.Success ? m.Groups[1].Value : "—";
        }
        return kind switch
        {
            InspectionKind.Gem => [Number(Prop("Level", "Gem Level")), GemSocketCount(Prop("Gem Sockets", "Sockets") ?? "") ?? Int(listing.SocketCount),
                Number(Prop("Quality"), true)],
            InspectionKind.Currency => [Stack()],
            InspectionKind.Unique => [],
            _ => [Int(listing.ItemLevel)]
        };
    }
}
