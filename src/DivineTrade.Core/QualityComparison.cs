// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.RegularExpressions;

namespace DivineTrade.Core;

// Comparison estimate for the editable Q20 toggle. The parsed item, trade stat
// IDs, quality filter and actual roll remain unchanged.
public static class QualityComparison
{
    private static readonly HashSet<string> Weapons = new(StringComparer.OrdinalIgnoreCase)
    {
        "Two Hand Swords","One Hand Swords","Two Hand Axes","One Hand Axes",
        "Two Hand Maces","One Hand Maces","Bows","Crossbows","Warstaves","Daggers","Spears","Flails"
    };
    private static readonly HashSet<string> Armour = new(StringComparer.OrdinalIgnoreCase)
    {
        "Body Armours","Boots","Gloves","Helmets","Shields","Crest Shields",
        "Tower Shields","Bucklers","Foci"
    };

    public static decimal? CurrentQuality(ParsedItem item)
    {
        if(item.States.Any(s => s.Equals("Corrupted",StringComparison.OrdinalIgnoreCase) ||
            s.Equals("Unidentified",StringComparison.OrdinalIgnoreCase) ||
            s.Equals("Mirrored",StringComparison.OrdinalIgnoreCase) ||
            s.Equals("Sanctified",StringComparison.OrdinalIgnoreCase))) return null;
        if(item.Modifiers.SelectMany(m=>m.Lines).Any(l=>l.Raw.Contains("quality",StringComparison.OrdinalIgnoreCase)) ||
            item.OtherSections.SelectMany(s=>s.Lines).Any(l=>l.Contains("quality",StringComparison.OrdinalIgnoreCase))) return null;
        var values=item.Properties.Where(p=>p.Label.Equals("Quality",StringComparison.OrdinalIgnoreCase)).ToArray();
        if(values.Length==0) return 0m;
        if(values.Length!=1) return null;
        var match=Regex.Match(values[0].Value.Trim(),@"^\+?([0-9]{1,2})%(?: \(augmented\))?$");
        return match.Success && decimal.TryParse(match.Groups[1].Value,NumberStyles.None,CultureInfo.InvariantCulture,out var q) && q<20 ? q : null;
    }

    public static decimal? WeaponValue(ParsedItem item,DpsResult actual,QualityDpsEstimate? estimate,TradeField field)
    {
        if(!Weapons.Contains(item.ItemClass)||CurrentQuality(item) is not decimal q||estimate is null||
            estimate.CurrentQuality!=q||actual.Warnings.Count!=0) return null;
        var projected=field switch {TradeField.TotalDps=>estimate.Total,TradeField.PhysicalDps=>estimate.Physical,_=>0m};
        return projected is >0 and <=1_000_000_000m ? projected : null;
    }

    public static decimal? DefenceValue(ParsedItem item,string key,string actual)
    {
        if(!Armour.Contains(item.ItemClass)||key is not ("ar" or "ev" or "es" or "ward")||
            CurrentQuality(item) is not decimal q||
            !decimal.TryParse(actual,NumberStyles.None,CultureInfo.InvariantCulture,out var value)||
            value<=0||value>1_000_000_000m) return null;
        var target=decimal.Floor(value*120m/(100m+q));
        return target<=1_000_000_000m && target>value ? target : null;
    }
}
