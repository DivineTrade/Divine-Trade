// SPDX-License-Identifier: GPL-3.0-only
namespace DivineTrade.Core;

// Read the editable draft, including hidden constraints. No re-selection or requests here.
public static class ComparisonSummary
{
    private static string Range(string min,string max) => (min,max) switch
    {
        ("","")=>"", ("",_)=>" ≤ "+max, (_,"")=>" ≥ "+min, _ when min==max=>" "+min, _=>" "+min+"–"+max
    };
    public static IReadOnlyList<string> Parts(TradeDraft draft)
    {
        var parts=new List<string>();
        if(draft.CountGroup is {} count)parts.Add($"{count.Minimum} of {count.Ids.Length} mods");
        foreach(var c in draft.Choices.Where(c=>c.Selected).OrderByDescending(c=>c.Row.IsStat))
        {
            var r=c.Row;
            if(r.IsOption)
            {
                parts.Add(r.Field==TradeField.Category ? TradeCategories.ForId(c.Option)?.Label??c.Option : c.Option);
                continue;
            }
            var label=r.Key switch
            {
                "pseudo:ele-res-sum"=>"Ele Res", "pseudo:chaos-res"=>"Chaos Res", "pseudo:life"=>"Life",
                "pseudo:movement"=>"Move speed","pseudo:tablet-uses"=>"Uses","ilvl"=>"iLvl",
                "pseudo:waystone-mods"=>"Mods", "dps"=>"DPS","edps"=>"eDPS","pdps"=>"pDPS",
                _=>r.Field==TradeField.ExactStat && r.IsNumeric ? TradeStatCatalog.Normalize(r.Label) : r.Label
            };
            parts.Add(label+Range(c.Minimum,c.Maximum));
        }
        if(draft.Corrupted!="any") parts.Add(draft.Corrupted=="false"?"Not corrupted":"Corrupted");
        foreach(var v in draft.Extra.OrderBy(v=>v.Option.Length>0))
        {
            var name=TradeOptions.Fields.Concat(TradeOptions.TemplateFields).FirstOrDefault(f=>f.Key==v.Key)?.Label??v.Key;
            parts.Add(name+Range(v.Min,v.Max)+(v.Option switch {""=>"","true"=>" Yes","false"=>" No",_=>" "+v.Option}));
        }
        return parts;
    }
}
