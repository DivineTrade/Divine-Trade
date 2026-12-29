// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
namespace DivineTrade.Core;

// Only translate a flat, presence-only count group with a minimum uses condition.
public sealed record TabletComparison(int Uses, int Minimum, string[] Options)
{
    public string[] CountedKeys { get; init; } = [];
    internal static TabletComparison? FromRule(System.Text.Json.JsonElement rule)
    {
        if(!rule.TryGetProperty("all",out var all))return null;
        var entries=all.EnumerateArray().ToArray();
        var uses=entries.Where(x=>x.TryGetProperty("tabletUses",out _)).ToArray();
        var counts=entries.Where(x=>x.TryGetProperty("count",out _)).ToArray();
        if(uses.Length!=1 || counts.Length!=1)return null;
        var bound=uses[0].GetProperty("tabletUses");
        var group=counts[0].GetProperty("count");
        if(bound.TryGetProperty("max",out _) || group.TryGetProperty("max",out _))return null;
        if(group.GetProperty("filters").EnumerateArray().Any(x=>!x.TryGetProperty("tradeStat",out _)))return null;
        var stats=group.GetProperty("filters").EnumerateArray().Select(x=>x.GetProperty("tradeStat")).ToArray();
        if(stats.Any(m=>m.EnumerateObject().Any(p=>p.Name!="id")))return null;
        return new(bound.GetProperty("min").GetInt32(),group.GetProperty("min").GetInt32(),
            stats.Select(m=>m.GetProperty("id").GetString()!).ToArray());
    }
    public TabletCount Resolve(TradeStatCatalog? catalog)
    {
        var ids=Options.Where(id=>TradeFilters.IsSupportedStatId(id,false) && catalog?.ContainsId(id)==true)
            .Distinct(StringComparer.Ordinal).ToArray();
        return ids.Length==Options.Length?new(Minimum,ids):new(Minimum,[]);
    }
}

public sealed record TabletCount(int Minimum,string[] Ids)
{
    internal IReadOnlyDictionary<string,TradeFilterChoice> Ranges { get; init; }
        = new Dictionary<string,TradeFilterChoice>();
}

// A rule hit is evidence, not an arbitrary executable query.
public static class CommunitySearchSelection
{
    // Presentation does not depend on resolving an official ID. An unfamiliar
    // rolled modifier must still appear in the inspector, and a resolved one
    // can participate in the current-roll comparison. The type-defining implicit
    // is redundant with the exact tablet base.
    public static bool IsTabletAffix(ParsedItem item,TradeFilterRow row) =>
        EndgamePricing.IsTablet(item) && row.Field==TradeField.ExactStat &&
        CanonicalStatResolver.GroupForKey(item,row.Key) is {} group && group.Kind!=ModifierKind.Implicit;

    // The automatic current-roll search intentionally omits rarity. Only allow
    // this variant when ALL copied rolls and the actual uses are still constrained.
    // Unknown or deselected modifiers never cause a silently broader auto-search.
    internal static bool CompleteTabletRolls(ParsedItem item,IReadOnlyList<TradeFilterChoice> choices)
    {
        if(!EndgamePricing.IsTablet(item) || item.TabletUses is not int uses || uses<=0)return false;
        var affixes=choices.Where(c=>IsTabletAffix(item,c.Row)).ToArray();
        if(affixes.Length==0)return false;
        var represented=affixes.SelectMany(c=>c.Row.SourceKeys.Append(c.Row.Key)).ToHashSet(StringComparer.Ordinal);
        for(int g=0;g<item.Modifiers.Count;g++)
            if(item.Modifiers[g].Kind!=ModifierKind.Implicit)
                for(int l=0;l<item.Modifiers[g].Lines.Count;l++)
                    if(!represented.Contains($"mod:{g}:{l}"))return false;
        return affixes.All(Exact) && choices.Any(c=>c.Row.Key=="pseudo:tablet-uses" && c.Row.Actual==uses && Exact(c));
        static bool Exact(TradeFilterChoice c) =>
            c.Selected && !TradeFilters.NeedsTradeId(c) && c.Maximum.Length==0 &&
            (c.Row.Actual is decimal value
                ? decimal.TryParse(c.Minimum,NumberStyles.Number,CultureInfo.InvariantCulture,out var min) && min==value
                : c.Minimum.Length==0);
    }

    public static TradeFilterChoice[] TabletRolls(ParsedItem item,IReadOnlyList<TradeFilterChoice> choices)
    {
        if(!EndgamePricing.IsTablet(item))return choices.ToArray();
        return choices.Select(c=>{
            if(c.Row.Key=="pseudo:tablet-uses" || IsTabletAffix(item,c.Row))
            {
                var roll=c with {Selected=true,Minimum=Format(c.Row.Actual),Maximum=""};
                return roll with {Selected=!TradeFilters.NeedsTradeId(roll)};
            }
            if(c.Row.Field==TradeField.BaseType && EndgamePricing.ExactBase(item) is {} name)
                return c with {Selected=true,Option=name};
            return c.Row.IsStat || c.Row.Field is TradeField.Rarity or TradeField.ItemLevel ? c with {Selected=false} : c;
        }).ToArray();
    }

    public static HighlightEvaluation[] TabletPresets(ParsedItem item,HighlightEvaluation highlights) =>
        EndgamePricing.IsTablet(item) ? highlights.Matches.Where(m=>m.Category.Length>0 && m.RowKeys.Count>0)
            .Select(m=>new HighlightEvaluation([m])).ToArray() : [];

    public static bool HasMatch(HighlightEvaluation highlights) => highlights.Matches.Any(m=>m.Category.Length!=0);
    public static bool RequiresUncorrupted(HighlightEvaluation highlights) =>
        highlights.Matches.Any(m=>m.Category.Length!=0 && m.RequiresUncorrupted);
    public static IReadOnlyList<TradeFilterChoice> Apply(IReadOnlyList<TradeFilterChoice> choices,
        HighlightEvaluation highlights, int percent)
    {
        var matches=highlights.Matches.Where(m=>m.Category.Length!=0).ToArray();
        if (matches.Length==0) return choices;
        var keys=matches.SelectMany(m=>m.RowKeys).ToHashSet(StringComparer.Ordinal);
        string? exactBase=matches.Select(m=>m.ExactBase).FirstOrDefault(b=>b is not null);
        var rarity=matches.FirstOrDefault(m=>m.RequiredRarity!=null)?.RequiredRarity;
        int? levelMin=matches.Max(m=>m.MinimumItemLevel), levelMax=matches.Min(m=>m.MaximumItemLevel);
        return choices.Select(c=>
        {
            if(matches.Length==1 && matches[0].Comparison is {} comparison)
            {
                if(c.Row.Key=="pseudo:tablet-uses")return c with {Selected=true,Minimum=Format(comparison.Uses),Maximum=""};
                if(c.Row.Field is TradeField.Rarity or TradeField.ItemLevel)return c with {Selected=false};
                if(c.Row.Field==TradeField.ExactStat && keys.Contains(c.Row.Key))
                {
                    bool optional=comparison.CountedKeys.Contains(c.Row.Key);
                    return c with {Selected=!optional,Minimum="",Maximum=""};
                }
            }
            if(c.Row.Field==TradeField.Category && exactBase is not null && choices.Any(x=>x.Row.Field==TradeField.BaseType))
                return c with {Selected=false};
            if(c.Row.Field==TradeField.Rarity && rarity!=null)
                return c with {Selected=true,Option=rarity};
            if(c.Row.Field==TradeField.BaseType && exactBase is not null)
                return c with { Selected=true, Option=exactBase };
            if(c.Row.Field==TradeField.ItemLevel && (levelMin.HasValue||levelMax.HasValue))
                return c with { Selected=true, Minimum=Format(levelMin), Maximum=Format(levelMax) };
            if(c.Row.Field==TradeField.PseudoStat)
            {
                if(!keys.Contains(c.Row.Key))return c;
            }
            else if(c.Row.Field!=TradeField.ExactStat || !(keys.Contains(c.Row.Key) || c.Row.SourceKeys.Any(keys.Contains)))return c;
            var bounds=matches.SelectMany(m=>m.SearchBounds).Where(b=>b.Key==c.Row.Key).ToArray();
            var exactIds=bounds.Select(b=>b.ExactTradeId).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
            if(exactIds.Length==1 && exactIds[0]!=c.TradeId)
                c=c with {TradeId=exactIds[0],Row=c.Row with {Mapping=null}};
            if (c.Row.SourceKeys.Count > 1 && !c.Row.IsNumeric) return c with { Selected=true, Minimum="", Maximum="" };
            decimal? min=bounds.Select(b=>b.Min).DefaultIfEmpty().Max(), max=bounds.Select(b=>b.Max).DefaultIfEmpty().Min();
            string suggested=max.HasValue&&!min.HasValue ? "" : TradeFilters.SuggestedMinimum(c.Row,percent);
            if(c.Row.IsNumeric && min.HasValue && (!decimal.TryParse(suggested,NumberStyles.Number,CultureInfo.InvariantCulture,out var parsed)||parsed<min.Value))
                suggested=Format(min);
            if(max.HasValue && decimal.TryParse(suggested,NumberStyles.Number,CultureInfo.InvariantCulture,out var lo) && lo>max.Value)
                suggested=Format(min);
            return c with { Selected=true,Minimum=c.Row.IsNumeric?suggested:"",Maximum=c.Row.IsNumeric?Format(max):"" };
        }).ToArray();
    }
    private static string Format(decimal? value)=>value?.ToString(CultureInfo.InvariantCulture)??"";
}

// One delayed search per new inspection, only for the unchanged, validated
// draft. Never re-arm after editing, dismissal, or a request-budget denial.
public sealed class CommunityInspectionSearch
{
    private bool _scheduled;
    private string? _pendingJson;
    public bool TrySchedule(HighlightEvaluation highlights, TradeDraft draft, bool enabled)
    {
        if(_scheduled) return false;
        _scheduled=true;
        if(!enabled || !CommunitySearchSelection.HasMatch(highlights) ||
            draft.Choices.Any(TradeFilters.NeedsTradeId) ||
            !draft.Choices.Any(c=>c.Selected && (c.Row.IsStat || c.Row.Field is TradeField.BaseType or TradeField.ItemLevel))) return false;
        foreach(var hit in highlights.Matches)
        {
            if(hit.Fractured is bool required && !draft.Extra.Contains(RuleTradeConverter.StateFilter("Fractured",required)))return false;
            if(hit.RowKeys.Any(k=>k.StartsWith("pseudo:empty-",StringComparison.Ordinal) &&
                !draft.Choices.Any(c=>c.Selected && c.Row.Key==k)))return false;
        }
        // Never auto-run a broader comparable search when the matching
        // rule requires an exact modifier origin not represented in the draft.
        if(highlights.Matches.SelectMany(m=>m.SearchBounds).Any(b=>b.ExactTradeId is {} id &&
            !draft.Choices.Any(c=>c.Selected && c.Row.Key==b.Key && c.TradeId==id))) return false;
        try
        {
            var link=TradeFilters.Build(draft);
            if(link.Warnings.Count!=0) return false;
            _pendingJson=link.Json;return true;
        }
        catch(Exception ex) when(ex is InvalidDataException or ArgumentException or InvalidOperationException) { return false; }
    }
    public void Cancel()=>_pendingJson=null;
    public bool TryConsume(TradeDraft draft,bool canRun)
    {
        var expected=_pendingJson;_pendingJson=null;
        if(!canRun || expected is null) return false;
        try { var link=TradeFilters.Build(draft);return link.Warnings.Count==0 && link.Json==expected; }
        catch(Exception ex) when(ex is InvalidDataException or ArgumentException or InvalidOperationException) { return false; }
    }
}
