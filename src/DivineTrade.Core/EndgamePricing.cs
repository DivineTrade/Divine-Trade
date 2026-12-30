// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.RegularExpressions;

namespace DivineTrade.Core;

// These classes need their own trade identity and property filters. Their
// clipboard rarity alone does not distinguish an Atlas item from equipment.
public static class EndgamePricing
{
    private static readonly HashSet<string> RolledClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Waystones", "Precursor Tablets", "Tablets", "Tablet", "Relics", "Sanctified Relics",
        "Trial Coins", "Ultimatums", "Inscribed Ultimatum", "Inscribed Ultimatums", "Wombgifts"
    };
    public static bool IsEndgame(ParsedItem item) => RolledClasses.Contains(item.ItemClass);
    public static bool IsTablet(ParsedItem item) => IsTablet(item.ItemClass);
    internal static bool IsTablet(string itemClass) => itemClass.Equals("Precursor Tablets", StringComparison.OrdinalIgnoreCase) ||
        itemClass.Equals("Tablets", StringComparison.OrdinalIgnoreCase) ||
        itemClass.Equals("Tablet", StringComparison.OrdinalIgnoreCase);
    public static bool IsRelic(ParsedItem item) => TradeCategories.ForItemClass(item.ItemClass)?.Id == "sanctum.relic";
    public static bool IsWaystone(ParsedItem item) => item.ItemClass.Equals("Waystones", StringComparison.OrdinalIgnoreCase);
    private static readonly HashSet<string> CommodityClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Map Fragments", "Map Fragment", "Breachstones", "Omens", "Essences", "Socketables", "Runes", "Soul Cores"
    };
    public static bool IsFixedCommodity(ParsedItem item) => IsLogbook(item) ||
        (CommodityClasses.Contains(item.ItemClass) && (item.Rarity is "Normal" or "Currency"));
    public static bool IsLogbook(ParsedItem item) =>
        item.ItemClass.Equals("Expedition Logbook", StringComparison.OrdinalIgnoreCase) ||
        item.ItemClass.Equals("Expedition Logbooks", StringComparison.OrdinalIgnoreCase);

    public static string? ExactBase(ParsedItem item) => item.Rarity.Equals("Magic", StringComparison.OrdinalIgnoreCase)
        ? item.CanonicalBaseType : item.CanonicalBaseType ?? item.BaseType;

    public static string? WaystoneTier(ParsedItem item)
    {
        if (!IsWaystone(item)) return null;
        var observed = new List<int>();
        var label = ExactBase(item);
        if (label is not null && Regex.Match(label, @"^Waystone \(Tier ([0-9]{1,2})\)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) is { Success: true } match)
            observed.Add(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
        foreach (var p in item.Properties.Where(p => p.Label.Equals("Map Tier", StringComparison.OrdinalIgnoreCase) ||
            p.Label.Equals("Waystone Tier", StringComparison.OrdinalIgnoreCase)))
        {
            if (!int.TryParse(p.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int n)) return null;
            observed.Add(n);
        }
        return observed.Count > 0 && observed.All(n => n is >= 1 and <= 16 && n == observed[0])
            ? observed[0].ToString(CultureInfo.InvariantCulture) : null;
    }

    // Only structural/discrete constraints are preselected. Other endgame
    // properties and explicit modifiers remain independently editable.
    public static IReadOnlyList<SiteValue> DefaultFilters(ParsedItem item, IReadOnlyDictionary<string,string> detected)
    {
        if (!IsEndgame(item)) return [];
        var result = new List<SiteValue>();
        if (IsWaystone(item) && detected.TryGetValue("map_tier", out var tier))
            result.Add(new("map_tier", tier, tier));
        if (detected.TryGetValue("area_level", out var level))
            result.Add(new("area_level", level, level));
        return result;
    }
}

// Same one-shot semantics as the unique and Community gates. A changed
// draft or unresolved base/tier can never trigger a broad automatic search.
public sealed class EndgameInspectionSearch
{
    private bool _scheduled;
    private string? _pendingJson;
    private string? _league;
    public bool TrySchedule(ParsedItem item, TradeDraft draft, bool enabled)
    {
        if (_scheduled) return false;
        _scheduled = true;
        if (!enabled || InspectionLayout.Kind(item) != InspectionKind.Endgame ||
            draft.Choices.Any(TradeFilters.NeedsTradeId)) return false;
        var selected = draft.Choices.Where(c => c.Selected).ToArray();
        if (EndgamePricing.IsWaystone(item))
        {
            var tier = EndgamePricing.WaystoneTier(item);
            if (tier is null || !selected.Any(c => c.Row.Field == TradeField.Category && c.Option == "map.waystone") ||
                !draft.Extra.Any(v => v.Key == "map_tier" && v.Min == tier && v.Max == tier)) return false;
        }
        else
        {
            var exact = EndgamePricing.ExactBase(item);
            if (exact is null || !selected.Any(c => c.Row.Field == TradeField.BaseType && c.Option == exact)) return false;
        }
        if ((item.Rarity is "Normal" or "Magic" or "Rare") &&
            !selected.Any(c => c.Row.Field == TradeField.Rarity && c.Option == item.Rarity.ToLowerInvariant()) &&
            !CommunitySearchSelection.CompleteTabletRolls(item,draft.Choices)) return false;
        try
        {
            var link = TradeFilters.Build(draft);
            if (link.Warnings.Count != 0) return false;
            _league = draft.League; _pendingJson = link.Json; return true;
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException) { return false; }
    }
    public void Cancel() => _pendingJson = null;
    public bool TryConsume(TradeDraft draft, bool canRun)
    {
        var expected = _pendingJson; _pendingJson = null;
        if (!canRun || expected is null || draft.League != _league) return false;
        try { var link = TradeFilters.Build(draft); return link.Warnings.Count == 0 && link.Json == expected; }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException) { return false; }
    }
}
