// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
namespace DivineTrade.Core;

// A one-time plan for a new inspection. Edits and search retries never reapply defaults.
public sealed class InspectionDefaults
{
    private static readonly string[] Selectors = ["pseudo:ele-res-sum","pseudo:chaos-res","pseudo:life","pseudo:movement",
        "dps","pdps","edps","ar","ev","es","spirit","unique-roll","tablet","relic","charm","waystone",
        "gem_level","gem_sockets","gem_quality","quality","charm_quality","rune_sockets","corrupted","state",
        "ilvl","exact-mod","skill","crossbow","rarity","area_level","uncut","empty"];
    internal static bool ValidRule(SmartFilterRule r) => Selectors.Contains(r.Selector) &&
        r.Threshold is >=0 and <=100000 && (r.Selector switch
        {
            "ilvl" => r.Threshold is >=1 and <=100,
            "pdps" or "edps" => r.Threshold<=100,
            "unique-roll" => r.Threshold<=6,
            _ => true
        }) && r.Bound is "automatic" or "minimumPercent";

    private readonly ParsedItem item;
    private readonly DpsResult dps;
    private readonly int percent;
    private readonly InspectionKind kind;
    private readonly Dictionary<string,SmartFilterRule> rules = new();
    private bool State(string value) => item.States.Contains(value,StringComparer.OrdinalIgnoreCase);
    private bool Unidentified => State("Unidentified");
    private bool Unique => kind == InspectionKind.Unique;
    private bool Relic => item.ItemClass is "Relics" or "Sanctified Relics" or "Sanctum Relics";
    private bool Flask => item.ItemClass.EndsWith("Flasks",StringComparison.Ordinal);
    private bool Charm => item.ItemClass == "Charms";
    private bool Jewel => item.ItemClass == "Jewels";
    private bool Weapon => TradeCategories.ForItemClass(item.ItemClass)?.Id.StartsWith("weapon.",StringComparison.Ordinal)==true;
    private bool Exact => !Unique && (Unidentified || Flask || Relic || Charm || EndgamePricing.IsEndgame(item));
    private bool On(string key) => rules.TryGetValue(key,out var r) && r.Enabled;
    private int Limit(string key) => rules.GetValueOrDefault(key)?.Threshold ?? 0;
    private int Percent(string key) => rules.GetValueOrDefault(key)?.Percent ?? percent;
    private static string F(decimal n) => n.ToString("0.##",CultureInfo.InvariantCulture);

    public InspectionDefaults(ParsedItem item,DpsResult dps,int percent,SmartFilterLayers layers,bool communityHit=false)
    {
        this.item=item; this.dps=dps; this.percent=percent; kind=InspectionLayout.Kind(item);
        var archetype=dps.Total is >0 ? dps.Physical/dps.Total >= .75m ? "physical" :
            dps.Elemental/dps.Total >= .75m ? "elemental" : "mixed" : "general";
        // A matched community search supplies a complete comparison, including its own bounds.
        foreach(var profile in new[]{communityHit?null:layers.Official,communityHit?null:layers.Community,layers.Personal})
        {
            if(profile is null) continue;
            foreach(var rule in profile.Rules.Where(r=>r.Mode=="Category" && (r.Category=="*" || r.Category==item.ItemClass)
                && (r.Archetype=="*" || r.Archetype==archetype))
                .OrderBy(r=>r.Category!="*").ThenBy(r=>r.Archetype!="*"))
                rules[rule.Selector]=rule;
        }
    }

    public static bool IsUncut(ParsedItem it) => it.BaseType is "Uncut Skill Gem" or "Uncut Spirit Gem" or "Uncut Support Gem";
    public string Corruption(string preference)
    {
        if(kind==InspectionKind.Currency) return "any";
        if(!On("corrupted") || preference!="any" || EndgamePricing.IsWaystone(item) || State("Sanctified") || State("Unmodifiable") || IsUncut(item)) return preference;
        if(State("Corrupted") || State("Twice Corrupted")) return Jewel && item.Rarity=="Magic" ? "true" : "any";
        return "false";
    }

    public decimal? Level(decimal? value)
    {
        if(!On("ilvl")) return value;
        if(Unique || Flask || Charm || Jewel || EndgamePricing.IsTablet(item) || EndgamePricing.IsWaystone(item)
            || item.ItemClass is "Trial Coins" or "Assassin Coins" || value==null) return null;
        return Math.Min(value.Value,Math.Min(Limit("ilvl"),Relic?80:item.ItemClass is "Wands" or "Staves"?81:100));
    }

    private ModifierGroup? Group(string key)
    {
        var parts=key.Split(':');
        return parts.Length==3 && int.TryParse(parts[1],out var n) && n>=0 && n<item.Modifiers.Count ? item.Modifiers[n] : null;
    }

    public void PrepareRows(List<TradeFilterRow> rows,TradeStatCatalog? catalog)
    {
        if(On("rarity") && kind==InspectionKind.Equipment && item.Rarity is "Magic" or "Rare" &&
            !(Jewel && item.Rarity=="Magic") && !Unidentified)
        {
            int i=rows.FindIndex(r=>r.Field==TradeField.Rarity);
            if(i>=0) rows[i]=rows[i] with { Option="nonunique" };
        }
        if(On("exact-mod") && Exact && kind==InspectionKind.Equipment && BaseItemSearch.ExactBase(item) is {} name)
        {
            for(int i=0;i<rows.Count;i++)
                if(rows[i].Field==TradeField.Category) rows[i]=rows[i] with { DefaultSelected=false };
                else if(rows[i].Field==TradeField.BaseType) rows[i]=rows[i] with { DefaultSelected=true,Option=name };
        }
        if(catalog==null) return;
        if(!Exact && On("pseudo:movement") && DerivedTradeStats.Movement(item,rows) is {} speed) rows.Add(speed);
        if(On("waystone") && DerivedTradeStats.Waystone(item) is {} stone && stone.Actual>=Limit("waystone")) rows.Add(stone);
        if (Exact && EmptyModifierRow(catalog) is {} empty) rows.Add(empty);
        if(On("crossbow") && item.ItemClass=="Crossbows" && !Unique && !item.BaseType.Contains("Trarthan Cannon",StringComparison.Ordinal)
            && catalog.ContainsId("implicit.stat_3663551379") && !rows.Any(r=>r.Label.Contains("Cannot load or fire Ammunition",StringComparison.Ordinal)))
            rows.Add(new("exclude-ammo",TradeField.ExactStat,"Exclude: Cannot load or fire Ammunition",null,null,"Exclude unusable crossbows"));
    }

    public TradeFilterRow? EmptyModifierRow(TradeStatCatalog? catalog)
    {
        if (!On("empty") || catalog is null || BaseItemSearch.EmptyModifierRow(item) is not {} row ||
            row.Actual < Math.Max(1, Limit("empty"))) return null;
        return TradeStatOverrides.Default.Document.PseudoIds.TryGetValue(row.Key, out var id) && catalog.ContainsId(id)
            ? row : null;
    }

    public bool SelectBaseModifier(TradeFilterChoice choice, ModifierGroup? group) =>
        BaseItemSearch.DefaultModifier(item, choice, group, On("exact-mod") ? Limit("exact-mod") : 0);

    public int BaseModifierPercent => Math.Max(98, Percent("exact-mod"));

    public TradeFilterChoice[] Select(IReadOnlyList<TradeFilterChoice> choices,QualityDpsEstimate? estimate)
    {
        var result=choices.ToArray();
        if(InspectionLayout.IdentityOnly(kind)) return result;
        var physical=QualityComparison.WeaponValue(item,dps,estimate,TradeField.PhysicalDps) ?? dps.Physical ?? 0;
        var elemental=dps.Elemental ?? 0;
        var total=physical+elemental;
        var rolls=Unique ? choices.Where(c=>Group(c.Row.Key)?.Kind!=ModifierKind.Rune &&
            InspectionLayout.UniqueRoll(kind,c.Row,Group(c.Row.Key))!=null).ToArray() : [];
        var ids=new HashSet<string>();
        var candidates=new List<(int Index,string Key)>();
        for(int i=0;i<result.Length;i++)
        {
            var c=result[i]; var r=c.Row;
            if(r.IsOption || c.Selected) continue;
            if(r.Field==TradeField.ItemLevel)
            {
                if((Exact || State("Unrevealed")) && On("ilvl") && Level(r.Actual) is decimal level)
                    result[i]=c with {Selected=true,Minimum=F(level)};
                continue;
            }
            if(r.IsStat && TradeFilters.NeedsTradeId(c with {Selected=true})) continue;
            var group=Group(r.Key);
            string? key=null;
            if(Unidentified)
            {
                if(r.Field==TradeField.ExactStat && group?.Kind==ModifierKind.Implicit) key="exact-mod";
            }
            else if(Unique)
            {
                if(rolls.Length<=Limit("unique-roll") && rolls.Contains(c)) key="unique-roll";
                else if(rolls.Length>Limit("unique-roll") && (Jewel || item.ItemClass is "Amulets" or "Belts" or "Rings") &&
                    r.Field==TradeField.PseudoStat && r.Actual>0 && r.Actual>=Limit(r.Key) &&
                    (r.Key!="pseudo:life" || choices.Any(x=>r.SourceKeys.Contains(x.Row.Key) &&
                     x.Row.Label.Contains("maximum Life",StringComparison.OrdinalIgnoreCase)))) key=r.Key;
            }
            else if(r.Key.StartsWith("pseudo:empty-",StringComparison.Ordinal)) key="empty";
            else if(r.Key=="pseudo:waystone-mods") key="waystone";
            else if(r.Key=="exclude-ammo") key="crossbow";
            else if(Exact)
            {
                if(r.Field!=TradeField.ExactStat || group?.Kind==ModifierKind.Rune) continue;
                if(EndgamePricing.IsTablet(item)) { if(group?.Kind!=ModifierKind.Implicit) key="tablet"; }
                else if(Relic) key="relic";
                else if(Charm) key="charm";
                else if(!EndgamePricing.IsWaystone(item) && group?.Kind!=ModifierKind.Crafted &&
                    group?.Source is not ("Crafted" or "Desecrated") &&
                    (BaseItemSearch.IsFractured(group) || !item.Modifiers.Any(BaseItemSearch.IsFractured) &&
                    (group?.Kind==ModifierKind.Implicit || group?.Tier is >0 && group.Tier<=Limit("exact-mod")))) key="exact-mod";
            }
            else if(r.Field==TradeField.PseudoStat && r.Actual>0 && r.Actual>=Limit(r.Key))
            {
                if(r.Key=="pseudo:life" && !choices.Any(x=>r.SourceKeys.Contains(x.Row.Key) &&
                    x.Row.Label.Contains("maximum Life",StringComparison.OrdinalIgnoreCase))) continue;
                if(r.Key=="pseudo:chaos-res" && r.SourceKeys.Count==1 && Group(r.SourceKeys[0])?.Kind==ModifierKind.Rune) continue;
                key=r.Key;
            }
            else if(total>0 && dps.Warnings.Count==0 && r.Actual>0)
            {
                if(r.Key=="dps" && elemental>0 || r.Key=="edps" && elemental*100>=Limit("edps")*total ||
                   r.Key=="pdps" && physical*100>=Limit("pdps")*total && Weapon &&
                   item.ItemClass is not ("Wands" or "Staves" or "Sceptres" or "Daggers" or "Claws")) key=r.Key;
            }
            if(!Unidentified && !Unique && r.Field==TradeField.ExactStat && r.Label.StartsWith("Grants Level ",StringComparison.Ordinal) && r.Actual>=Limit("skill")) key="skill";
            if(key!=null && On(key)) candidates.Add((i,key));
        }
        int stats=result.Count(c=>c.Selected && c.Row.IsStat);
        foreach(var (i,key) in candidates.OrderByDescending(x=>rules[x.Key].Priority))
        {
            var c=result[i]; var row=c.Row;
            if(row.IsStat)
            {
                if(stats>=6 || c.TradeId.Length>0 && !ids.Add(c.TradeId)) continue;
                stats++;
            }
            int pct=key is "tablet" or "relic" or "waystone" or "skill" or "empty" ? 100 :
                Exact ? Math.Max(98,Percent(key)) : Percent(key);
            var actual=QualityComparison.WeaponValue(item,dps,estimate,row.Field) ?? row.Actual;
            var min=TradeFilters.SuggestedMinimum(row with {Actual=actual},pct);
            var max="";
            if(InspectionLayout.UniqueRoll(kind,row,Group(row.Key)) is {} roll)
            {
                var delta=(roll.Max-roll.Min)*(100-pct)/100;
                if(roll.Actual<0) max=F(roll.Actual==roll.Min ? roll.Min : Math.Min(roll.Max,roll.Actual+delta));
                else min=F(roll.Actual==roll.Max ? roll.Max : Math.Max(roll.Min,roll.Actual-delta));
            }
            else if(actual is <0) max=F(actual.Value*pct/100);
            result[i]=c with { Selected=true, Minimum=min, Maximum=max };
        }
        return result;
    }

    public Dictionary<string,SiteValue> Properties(IReadOnlyDictionary<string,string> detected,bool basis=false)
    {
        var values=EndgamePricing.DefaultFilters(item,detected).ToDictionary(v=>v.Key);
        int Number(string key)=>int.TryParse(detected.GetValueOrDefault(key),NumberStyles.None,CultureInfo.InvariantCulture,out int n)?n:0;
        void Minimum(string key,int n) { if(n>0) values[key]=new(key,F(n)); }
        void Exclude(string key)=>values[key]=new(key,Option:"false");
        if(IsUncut(item))
        {
            int n=Number("gem_level");
            if(On("uncut") && n>0)
                values["gem_level"]=n<Limit("uncut") && item.BaseType!="Uncut Support Gem"
                    ? new("gem_level",F(Math.Max(1,n-1)),F(n+1)) : new("gem_level",F(n));
            return values;
        }
        if(kind==InspectionKind.Gem)
        {
            if(rules.Count==0)
                return InspectionLayout.DefaultGemFilters(detected).ToDictionary(v=>v.Key);
            foreach(var key in new[]{"gem_level","gem_sockets","quality"})
            {
                string rule=key=="quality"?"gem_quality":key;
                if(On(rule) && Number(key)>=Limit(rule)) Minimum(key,Number(key));
            }
            return values;
        }
        if(On("area_level") && Number("area_level") is >0 and var level)
        {
            string name=item.CanonicalBaseType??item.BaseType;
            if(EndgamePricing.IsLogbook(item)) Minimum("area_level",level);
            if(name is "Djinn Barya" or "Inscribed Ultimatum")
            {
                int lower=level>=75?75:level>=60?60:name=="Djinn Barya" && level>=45?45:1;
                values["area_level"]=new("area_level",F(lower),F(level));
            }
        }
        if(kind==InspectionKind.Currency) return values;
        bool corrupted=State("Corrupted") || State("Twice Corrupted");
        if(On("state") && !State("Unmodifiable"))
        {
            if((basis || Exact) && !Unique && !State("Fractured") && !State("Fractured Item") &&
                !item.Modifiers.Any(BaseItemSearch.IsFractured)) Exclude("fractured_item");
            if(!basis)
            {
                if(Unique && State("Unrevealed")) values["veiled"]=new("veiled",Option:"true");
                if(!Unique && !State("Mirrored")) Exclude("mirrored");
                if(!Unique && !State("Sanctified") && !corrupted) Exclude("sanctified");
                if(corrupted && !State("Twice Corrupted") && !EndgamePricing.IsWaystone(item)) Exclude("twice_corrupted");
                if(Unidentified && Number("unidentified_tier")>=5) Minimum("unidentified_tier",Number("unidentified_tier"));
                else if(Unidentified && Unique) Exclude("identified");
            }
        }
        int normal=item.ItemClass is "Body Armours" or "Two Hand Swords" or "Two Hand Axes" or "Two Hand Maces"
            or "Crossbows" or "Bows" or "Warstaves" or "Staves" or "Talismans" or "Traps" ? 2 : 1;
        normal=item.Name switch
        {
            "Atziri's Splendour"=>6, "Runeseeker's Call"=>5,
            "Greymake" or "Morior Invictus" or "The Bringer of Rain"=>4, "Serle's Grit"=>3,
            "Darkness Enthroned" or "Mahuxotl's Machination"=>2, _=>normal
        };
        if(On("rune_sockets") && (corrupted || Number("rune_sockets")>normal)) Minimum("rune_sockets",Number("rune_sockets"));
        var quality=Charm?"charm_quality":"quality";
        if(On(quality) && Number("quality")>=Limit(quality) && (Flask || Charm || item.Rarity!="Rare" &&
            (Weapon || TradeCategories.ForItemClass(item.ItemClass)?.Id.StartsWith("armour.",StringComparison.Ordinal)==true)))
            Minimum("quality",Number("quality"));
        if(!basis && !Unique && !Exact && kind==InspectionKind.Equipment)
            foreach(string key in new[]{"ar","ev","es","spirit"})
            {
                if(!On(key) || key=="spirit" && !Weapon || Number(key)<=0 || Number(key)<Limit(key)) continue;
                decimal projected=QualityComparison.DefenceValue(item,key,detected[key]) ?? Number(key);
                Minimum(key,Math.Max(1,(int)Math.Floor(projected*Percent(key)/100)));
            }
        return values;
    }
}
