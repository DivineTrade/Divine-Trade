// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.RegularExpressions;

namespace DivineTrade.Core;

// Fixed browser field vocabulary. User input supplies values only, never JSON paths.
public sealed record SiteField(string Section, string Key, string Label, string[]? Options = null,
    bool Whole = false, bool Ceiling = false);
public sealed record SiteValue(string Key, string Min = "", string Max = "", string Option = "");
public static class TradeOptions
{
    private static readonly string[] Flag = ["true","false"];
    public static readonly SiteField[] Fields = [
        new("type","quality","Item Quality",Whole:true),
        new("equipment","damage","Damage"),
        new("equipment","aps","Attacks per Second"),
        new("equipment","crit","Critical Chance"),
        new("equipment","dps","Damage per Second"),
        new("equipment","pdps","Physical DPS"),
        new("equipment","edps","Elemental DPS"),
        new("equipment","reload_time","Reload Time",Ceiling:true),
        new("equipment","ar","Armour",Whole:true),
        new("equipment","ev","Evasion",Whole:true),
        new("equipment","es","Energy Shield",Whole:true),
        new("equipment","ward","Runic Ward",Whole:true),
        new("equipment","block","Block Chance"),
        new("equipment","spirit","Spirit",Whole:true),
        new("equipment","rune_sockets","Augmentable Sockets",Whole:true),
        new("req","lvl","Level",Whole:true,Ceiling:true),
        new("req","str","Strength",Whole:true,Ceiling:true),
        new("req","dex","Dexterity",Whole:true,Ceiling:true),
        new("req","int","Intelligence",Whole:true,Ceiling:true),
        new("map","map_tier","Waystone Tier",Whole:true),
        new("map","map_packsize","Waystone Pack Size"),
        new("map","map_iir","Waystone IIR"),
        new("map","map_magic_monsters","Magic Monsters"),
        new("map","map_rare_monsters","Rare Monsters"),

        new("map","map_revives","Waystone Revives",Whole:true),
        new("map","map_bonus","Waystone Drop Chance"),
        new("map","ultimatum_hint","Ultimatum Trial Hint",["Victorious","Cowardly","Deadly"]),
        new("misc","gem_level","Gem Level",Whole:true),
        new("misc","gem_sockets","Gem Sockets",Whole:true),
        new("misc","area_level","Area Level",Whole:true),
        new("misc","stack_size","Stack Size",Whole:true),
        new("misc","identified","Identified",Flag),
        new("misc","fractured_item","Fractured",Flag),
        new("misc","sanctified","Sanctified",Flag),
        new("misc","twice_corrupted","Twice Corrupted",Flag),
        new("misc","veiled","Unrevealed",Flag),
        new("misc","desecrated","Desecrated",Flag),
        new("misc","foreseeing","Foreseeing",Flag),
        new("misc","mirrored","Mirrored",Flag),
        new("misc","sanctum_gold","Barya Sacred Water",Whole:true),
        new("misc","unidentified_tier","Unidentified Tier",Whole:true),
        new("trade","account","Seller Account"),
        new("trade","collapse","Collapse Listings by Account",["true"]),
        new("trade","indexed","Listed",["1hour","3hours","12hours","1day","3days","1week","2weeks","1month","2months"]),
        new("trade","sale_type","Sale Type",["any","priced_with_info","unpriced"]),
        new("trade","fee","Gold Fee",Whole:true),
        new("trade","price","Buyout Price",["exalted","exalted_divine","chaos","divine","aug","transmute","regal","vaal","annul","alch","mirror"])
    ];

    // New website fields have changed names between leagues. Use only a field
    // observed in a single-filter browser template supplied by the player.
    public static readonly SiteField[] TemplateFields = [
        new("equipment","total-augments","Total Augment Sockets",Whole:true),
        new("map","effectiveness","Monster Effectiveness"),
        new("map","monster-rarity","Monster Rarity"),
        new("misc","cultivated","Cultivated Vaal Unique",Flag),
        new("misc","crafted","Crafted",Flag)
    ];

    // The overlay only offers recognized properties of this inspected item.
    // Generic price and listing age are the only opt-in trade constraints.
    public static IEnumerable<SiteField> RelevantFields(IReadOnlyDictionary<string,string> detected, string? itemClass = null) =>
        Fields.Where(f => (detected.ContainsKey(f.Key) && (f.Section != "map" || itemClass is null ||
            itemClass.Contains("Waystone", StringComparison.OrdinalIgnoreCase) || itemClass.Contains("Map", StringComparison.OrdinalIgnoreCase) ||
            itemClass.Contains("Tablet", StringComparison.OrdinalIgnoreCase) || itemClass.Contains("Ultimatum", StringComparison.OrdinalIgnoreCase))) || f.Key is "price" or "indexed");

    public static Dictionary<string,string> Detect(ParsedItem item, DpsResult dps)
    {
        var found = new Dictionary<string,string>(StringComparer.Ordinal);
        void Number(string key, params string[] labels)
        {
            var values = item.Properties.Where(p=>labels.Contains(p.Label, StringComparer.OrdinalIgnoreCase)).Select(p=>p.Value.Trim()).ToArray();
            if (values.Length != 1) return;
            var parts = values[0].Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length != 1 && (key!="crit" || parts.Length!=2)) return;
            foreach (string part in parts)
            {
                var m = Regex.Match(part, @"^\+?([0-9]{1,9}(?:\.[0-9]+)?)%?(?: s| sec| seconds)?(?: \(augmented\))?$");
                if (!m.Success || (found.TryGetValue(key,out var old) && old!=m.Groups[1].Value))
                { found.Remove(key); return; }
                found[key] = m.Groups[1].Value;
            }
        }
        Number("quality","Quality"); Number("crit","Critical Hit Chance","Critical Strike Chance");
        Number("ar","Armour"); Number("ev","Evasion Rating"); Number("es","Energy Shield");
        Number("ward","Runic Ward"); Number("block","Block Chance","Chance to Block");
        Number("spirit","Spirit"); Number("reload_time","Reload Time");
        Number("rune_sockets","Rune Sockets","Augmentable Sockets");
        if (EndgamePricing.WaystoneTier(item) is { } tier) found["map_tier"] = tier;
        Number("map_packsize","Waystone Pack Size","Pack Size");
        Number("map_iir","Waystone IIR","Item Rarity"); Number("map_revives","Waystone Revives","Revives","Revives Available");
        Number("map_bonus","Waystone Drop Chance");
        Number("map_magic_monsters","Magic Monsters"); Number("map_rare_monsters","Rare Monsters"); 
        Number("gem_sockets","Gem Sockets"); Number("area_level","Area Level");
        Number("sanctum_gold","Sacred Water"); Number("unidentified_tier","Unidentified Tier");
        bool isGem = InspectionLayout.Kind(item) == InspectionKind.Gem;
        if (isGem || InspectionDefaults.IsUncut(item)) Number("gem_level","Level","Gem Level");
        if (dps is { Warnings.Count: 0, Chaos: 0, Total: >0, AttacksPerSecond: >0 })
            found["damage"] = decimal.Round(dps.Breakdown.Sum(b=>b.Range.Average),2).ToString(CultureInfo.InvariantCulture);
        var req = item.Properties.Where(p=>p.Label=="Requires").Select(p=>p.Value).ToArray();
        if (req.Length==1)
        {
            var tokens = req[0].Split(',',StringSplitOptions.TrimEntries);
            foreach (var (key,pattern) in new[]{("lvl",@"^Level (\d+)$"),("str",@"^(\d+)(?: \(augmented\))? Str$"),
                ("dex",@"^(\d+)(?: \(augmented\))? Dex$"),("int",@"^(\d+)(?: \(augmented\))? Int$")})
            {
                var hits=tokens.Select(t=>Regex.Match(t,pattern)).Where(m=>m.Success).ToArray();
                if (hits.Length==1) found[key]=hits[0].Groups[1].Value;
            }
        }
        foreach (var p in item.Properties)
        {
            if (p.Label=="Stack Size" && Regex.Match(p.Value,@"^(\d+)\s*/\s*\d+$") is {Success:true} stack)
                found["stack_size"]=stack.Groups[1].Value;
            if (!isGem && p.Label=="Sockets" && Regex.IsMatch(p.Value,@"^S(?:\s+S)*$"))
                found["rune_sockets"]=p.Value.Count(c=>c=='S').ToString(CultureInfo.InvariantCulture);
        }
        if (isGem)
        {
            // Gem support socket counts are not equipment rune sockets.
            found.Remove("rune_sockets");
            var sockets = item.Properties.Where(p=>p.Label.Equals("Sockets",StringComparison.OrdinalIgnoreCase) ||
                p.Label.Equals("Gem Sockets",StringComparison.OrdinalIgnoreCase)).Select(p=>InspectionLayout.GemSocketCount(p.Value)).ToArray();
            if (sockets.Length > 0 && sockets.All(v=>v is not null) && sockets.Distinct().Count()==1)
                found["gem_sockets"] = sockets[0]!;
            else found.Remove("gem_sockets");
        }
        foreach(var state in item.States)
        {
            var key=state switch { "Fractured" or "Fractured Item"=>"fractured_item","Unidentified"=>"identified",
                "Mirrored"=>"mirrored","Sanctified"=>"sanctified","Twice Corrupted"=>"twice_corrupted",
                "Desecrated"=>"desecrated","Unrevealed"=>"veiled",_=>null };
            if(key!=null) found[key]=key=="identified"?"false":"true";
        }
        Number("total-augments","Total Augment Sockets");
        Number("effectiveness","Monster Effectiveness"); Number("monster-rarity","Monster Rarity");
        if(item.States.Contains("Cultivated Vaal Unique")) found["cultivated"]="true";
        if(item.States.Contains("Foreseeing")) found["foreseeing"]="true";
        if(item.Modifiers.Any(g=>g.Source=="Crafted" || g.Kind==ModifierKind.Crafted)) found["crafted"]="true";
        return found;
    }
}
