// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.ObjectModel;
using System.Collections.Frozen;
using System.Globalization;

namespace DivineTrade.Core;

// A preset is input data for editors, not a live draft. It contains neither
// WPF controls nor search scheduling. User edits never change these defaults.
public sealed record InspectionPresetRow(TradeFilterChoice Initial, TradeFilterChoice Choice,
    ModifierGroup? Group, ModifierTradeResolution? Resolution, int Percent, bool ProjectQuality = false);

public sealed record InspectionPropertyPreset(IReadOnlyDictionary<string,string> Detected,
    IReadOnlyDictionary<string,SiteValue> Selected, IReadOnlySet<string> UsedKeys);

public sealed record InspectionFilterPreset(IReadOnlyList<InspectionPresetRow> Rows,
    InspectionPropertyPreset Properties, string Corruption)
{
    public IReadOnlyList<TradeFilterChoice> Choices => Rows.Select(r=>r.Choice).ToArray();
    public string? Rarity { get; init; }
    public IReadOnlyList<string> Rarities { get; init; } = [];
    public int? UnrevealedCount { get; init; }
}

public sealed record TabletFilterPreset(HighlightMatch? Match, IReadOnlyList<TradeFilterChoice> Choices,
    string Corruption, bool CountEnabled);

// One composition root per inspected item. The smart profile policies,
// original-source base rules and community rules remain the authorities for
// their own decisions. This is the only place they are assembled into presets.
public sealed class InspectionPresets
{
    private readonly ItemAnalysis analysis;
    private readonly SmartFilterLayers layers;
    private readonly HighlightEvaluation highlights;
    private readonly int percent;
    private readonly Dictionary<string,string> detected;
    private readonly Lazy<InspectionFilterPreset?> basis;
    private ParsedItem Item => analysis.Item;
    public InspectionFilterPreset Mods { get; }
    public InspectionFilterPreset? Base => basis.Value;
    public bool CanCompareBase { get; }
    public bool StartsInBaseMode { get; }
    public IReadOnlyList<TabletFilterPreset> Tablets { get; }

    public InspectionPresets(ItemAnalysis analysis, SmartFilterLayers layers, int percent,
        string corruption, HighlightEvaluation? highlights = null, QualityDpsEstimate? quality = null)
    {
        this.analysis=analysis;
        this.layers=layers;
        this.percent=percent;
        this.highlights=highlights??HighlightEvaluation.Empty;
        var kind=InspectionLayout.Kind(Item);
        CanCompareBase=BaseItemSearch.ExactBase(Item)!=null;
        StartsInBaseMode=InspectionLayout.StartsInBaseMode(Item);
        detected=TradeOptions.Detect(Item,analysis.Dps);

        var plan=new InspectionDefaults(Item,analysis.Dps,percent,layers,CommunitySearchSelection.HasMatch(this.highlights));
        var rows=analysis.Rows.ToList();
        if(kind==InspectionKind.Equipment && rows.Any(r=>r.Field==TradeField.Category))
            rows.Insert(1,new("base",TradeField.BaseType,"Base / type",null,
                Item.Rarity.Equals("Magic",StringComparison.OrdinalIgnoreCase)?Item.CanonicalBaseType??Item.BaseType:Item.BaseType,
                "Compare exact base instead of category."));
        plan.PrepareRows(rows,analysis.Catalog);
        // Community hits bypass ordinary presets. Mount the actual requested slot
        // counters so the editable inspector and the outgoing query agree.
        if(kind==InspectionKind.Equipment)
        {
            var needed=this.highlights.Matches.SelectMany(m=>m.RowKeys)
                .Where(k=>k.StartsWith("pseudo:empty-",StringComparison.Ordinal)).ToHashSet();
            if(needed.Count>0)
                foreach(var stat in analysis.Canonical.Where(s=>needed.Contains(s.Key)))
                    if(rows.All(r=>r.Key!=stat.Key) && stat.Value is decimal free)
                        rows.Add(BaseItemSearch.SlotRow(stat.Key["pseudo:empty-".Length..],(int)free));
        }
        var ordered=rows.OrderBy(r=>r.Field switch
        {
            TradeField.TotalDps=>-4, TradeField.ElementalDps=>-3,
            TradeField.PhysicalDps=>-2, TradeField.AttacksPerSecond=>-1, _=>0
        }).Select(r=>Prepare(r,percent)).ToArray();
        var planned=plan.Select(ordered.Select(r=>r.Initial).ToArray(),quality);
        for(int i=0;i<ordered.Length;i++)
        {
            var row=ordered[i];
            var choice=planned[i];
            // A smart DPS selection uses the same Q20 value displayed by the
            // editor. Its original unprojected value is retained in Initial.
            var projected=choice!=row.Initial && choice.Selected
                ?QualityComparison.WeaponValue(Item,analysis.Dps,quality,choice.Row.Field):null;
            ordered[i]=row with {Choice=projected is decimal target?choice with {Row=choice.Row with {Actual=target}}:choice,
                ProjectQuality=projected!=null};
        }

        string initialCorruption=plan.Corruption(corruption);
        var tabletRules=CommunitySearchSelection.TabletPresets(Item,this.highlights);
        bool rollTablet=EndgamePricing.IsTablet(Item) && !Item.Rarity.Equals("Unique",StringComparison.OrdinalIgnoreCase)
            && ordered.Any(r=>CommunitySearchSelection.IsTabletAffix(Item,r.Initial.Row));
        var choices=ordered.Select(r=>r.Choice).ToArray();
        if(rollTablet || tabletRules.Length>0)
        {
            var variants=new List<TabletFilterPreset>();
            if(rollTablet)
                variants.Add(new(null,ReadOnly(CommunitySearchSelection.TabletRolls(Item,choices)),initialCorruption,false));
            foreach(var evaluation in tabletRules.OrderByDescending(p=>p.Matches.Single().Comparison!=null))
            {
                var hit=evaluation.Matches.Single();
                variants.Add(new(hit,ReadOnly(CommunitySearchSelection.Apply(choices,evaluation,percent)),
                    CommunitySearchSelection.RequiresUncorrupted(evaluation)?"false":initialCorruption,hit.Comparison!=null));
            }
            Tablets=variants.AsReadOnly();
        }
        else
        {
            Tablets=[];
            if(!InspectionLayout.IdentityOnly(kind) && CommunitySearchSelection.HasMatch(this.highlights))
            {
                var selected=CommunitySearchSelection.Apply(choices,this.highlights,percent);
                for(int i=0;i<ordered.Length;i++) ordered[i]=ordered[i] with {Choice=selected[i]};
                if(CommunitySearchSelection.RequiresUncorrupted(this.highlights)) initialCorruption="false";
            }
        }
        Mods=new(ReadOnly(ordered),Properties(plan,rows,false),initialCorruption);
        basis=new(()=>CanCompareBase?BuildBase(rows):null);
    }

    private InspectionPresetRow Prepare(TradeFilterRow row,int minimumPercent,bool exactSource=false)
    {
        var group=CanonicalStatResolver.GroupForKey(Item,row.Key);
        var resolution=row.IsStat?(!exactSource?row.InspectionResolution:null)??
            CanonicalStatResolver.Resolve(analysis.Catalog,row,group,Item,matchExactSource:exactSource):null;
        bool selected=row.DefaultSelected;
        if(BaseItemSearch.IsAnointment(row,group))
            selected=BaseItemSearch.IsAnointmentId(resolution?.Id??"") && Item.Rarity.Equals("Normal",StringComparison.OrdinalIgnoreCase);
        var choice=new TradeFilterChoice(row,selected,
            row.IsNumeric?TradeFilters.SuggestedMinimum(row,minimumPercent):"",
            Option:row.IsOption?row.Option??"":"",TradeId:resolution?.Id??"");
        return new(choice,choice,group,resolution,minimumPercent);
    }

    private InspectionFilterPreset BuildBase(IReadOnlyList<TradeFilterRow> rows)
    {
        // Base comparison always has its own profile, independent of a
        // community override or edits in Mods / Pseudo.
        var plan=new InspectionDefaults(Item,analysis.Dps,percent,layers);
        bool unrevealed=BaseItemSearch.IsUnrevealedUnique(Item);
        bool compareUnrevealed=unrevealed && highlights.Matches.Any(m=>m.CompareUnrevealed);
        string rarity=compareUnrevealed?"any":BaseItemSearch.DefaultRarity(Item);
        var prepared=new List<InspectionPresetRow>();
        if(rows.FirstOrDefault(r=>r.Field==TradeField.ItemLevel) is {} level)
        {
            var capped=plan.Level(level.Actual);
            var row=Prepare(level with {DefaultSelected=!compareUnrevealed && capped!=null},100);
            if(capped!=null) row=row with {Choice=row.Choice with {Minimum=capped.Value.ToString(CultureInfo.InvariantCulture)}};
            prepared.Add(row);
        }
        // Same order as the Mods editors, but never inherit their choices.
        foreach(var original in Mods.Rows)
        {
            if(!BaseItemSearch.IncludesModifier(Item,original.Initial.Row,original.Group)) continue;
            var row=Prepare(original.Initial.Row with {DefaultSelected=false,Mapping=null},plan.BaseModifierPercent,true);
            prepared.Add(row with {Choice=row.Choice with {Selected=plan.SelectBaseModifier(row.Choice,row.Group)}});
        }
        if(plan.EmptyModifierRow(analysis.Catalog) is {} empty)
            prepared.Add(Prepare(empty with {DefaultSelected=true},100));
        if(rarity=="normal")
            for(int i=0;i<prepared.Count;i++)
            {
                var row=prepared[i];
                if(BaseItemSearch.RequiresRolledRarity(row.Choice.Row,row.Group,Item))
                    prepared[i]=row with {Choice=row.Choice with {Selected=false}};
            }
        return new(ReadOnly(prepared),Properties(plan,rows,true),
            compareUnrevealed?"any":BaseItemSearch.DefaultCorruption(Item))
        {
            Rarity=rarity,
            Rarities=ReadOnly(unrevealed?new[]{"any","unique"}:
                BaseItemSearch.IsExceptional(Item)?new[]{"any","normal","magic","rare","nonunique"}:
                new[]{"normal","magic","rare","nonunique"}),
            UnrevealedCount=unrevealed?BaseItemSearch.UnrevealedCount(Item):null
        };
    }

    private InspectionPropertyPreset Properties(InspectionDefaults plan,IReadOnlyList<TradeFilterRow> rows,bool baseComparison)
    {
        // Detect once, then give each preset independent property dictionaries.
        var actual=new Dictionary<string,string>(detected);
        var planned=plan.Properties(actual,baseComparison);
        var used=rows.Where(r=>!r.IsStat).Select(r=>r.Key).ToHashSet(StringComparer.Ordinal);
        var selected=new Dictionary<string,SiteValue>();
        if(InspectionLayout.Kind(Item)==InspectionKind.Gem && !InspectionDefaults.IsUncut(Item))
            foreach(string key in new[]{"gem_level","gem_sockets","quality"})
            {
                if(!actual.TryGetValue(key,out var value)) continue;
                used.Add(key);
                if(planned.ContainsKey(key)) selected[key]=new(key,value);
            }
        foreach(var value in planned.Values)
        {
            if(used.Contains(value.Key)) continue;
            selected[value.Key]=value;
            actual.TryAdd(value.Key,"");
        }
        if(!baseComparison && InspectionLayout.Kind(Item)==InspectionKind.Equipment &&
           highlights.Matches.FirstOrDefault(m=>m.Fractured.HasValue)?.Fractured is bool fractured)
        {
            var flag=RuleTradeConverter.StateFilter("Fractured",fractured);
            selected[flag.Key]=flag;
            actual.TryAdd(flag.Key,"");
        }
        if(baseComparison)
            foreach(var value in InspectionLayout.DefaultBaseFilters(Item,actual))
            {
                selected[value.Key]=value;
                actual.TryAdd(value.Key,"");
            }
        return new(new ReadOnlyDictionary<string,string>(actual),
            new ReadOnlyDictionary<string,SiteValue>(selected),used.ToFrozenSet(StringComparer.Ordinal));
    }

    private static IReadOnlyList<T> ReadOnly<T>(IEnumerable<T> values)=>Array.AsReadOnly(values.ToArray());
}
