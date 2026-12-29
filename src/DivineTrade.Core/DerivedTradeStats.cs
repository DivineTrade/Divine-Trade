// SPDX-License-Identifier: GPL-3.0-only
namespace DivineTrade.Core;

// Item-derived pseudos share the official mapping registry with numeric totals.
// Search presets choose which values to show, never which ones rules can evaluate.
internal static class DerivedTradeStats
{
    internal static bool Supports(string key) => key is
        "pseudo:empty-prefix" or "pseudo:empty-suffix" or "pseudo:empty-affix" or
        "pseudo:movement" or "pseudo:waystone-mods" or "pseudo:tablet-uses";

    internal static TradeFilterRow? Movement(ParsedItem item,IEnumerable<TradeFilterRow> rows)
    {
        if(InspectionLayout.Kind(item)!=InspectionKind.Equipment)return null;
        var speed=rows.Where(r=>r.Field==TradeField.ExactStat && r.Actual>0 &&
            TradeStatCatalog.Normalize(r.Label)==TradeStatCatalog.Normalize("#% increased Movement Speed")).ToArray();
        if(speed.Length==0 || speed.Length==1 && CanonicalStatResolver.GroupForKey(item,speed[0].Key)?.Kind==ModifierKind.Implicit)return null;
        return new("pseudo:movement",TradeField.PseudoStat,"Movement Speed",speed.Sum(r=>r.Actual),null,
            "Total increased movement speed"){SourceKeys=speed.Select(r=>r.Key).ToArray()};
    }

    internal static TradeFilterRow? Waystone(ParsedItem item)
    {
        if(!EndgamePricing.IsWaystone(item))return null;
        int count=item.Modifiers.Count(g=>g.Kind is ModifierKind.Prefix or ModifierKind.Suffix or ModifierKind.Explicit || BaseItemSearch.IsFractured(g));
        return new("pseudo:waystone-mods",TradeField.PseudoStat,"Modifiers",count,null,"Minimum affix count");
    }

    internal static IEnumerable<TradeFilterRow> Observe(ParsedItem item,IReadOnlyList<TradeFilterRow> rows)
    {
        if(BaseItemSearch.FreeSlots(item) is {} slots)
        {
            yield return BaseItemSearch.SlotRow("prefix",slots.Prefix);
            yield return BaseItemSearch.SlotRow("suffix",slots.Suffix);
            yield return BaseItemSearch.SlotRow("affix",slots.Prefix+slots.Suffix);
        }
        if(Movement(item,rows) is {} movement)yield return movement;
        if(Waystone(item) is {} stone)yield return stone;
        if(rows.FirstOrDefault(r=>r.Key=="pseudo:tablet-uses") is {} uses)yield return uses;
    }
}
