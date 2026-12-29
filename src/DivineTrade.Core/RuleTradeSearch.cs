// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;

namespace DivineTrade.Core;

// A rule describes possible items. Each alternative is a separate, user-initiated search.
public sealed record RuleTradeSearch(TradeDraft Draft,string[] Details,string[] Notes)
{
    private sealed record Term(string Key,JsonElement Value);
    private const int MaxBranches=32;

    public static RuleTradeSearch[] Create(JsonElement when,TradeStatCatalog catalog,string league,string listing)
    {
        CommunityRulePack.ValidateCondition(when);
        var branches=Expand(when);
        return branches.Select(terms=>Translate(terms,catalog,league,listing)).ToArray();
    }

    private static List<Term[]> Expand(JsonElement node)
    {
        var property=node.EnumerateObject().Single();
        var key=property.Name;
        var value=property.Value;
        var shape=RuleOperators.Get(key).Shape;
        if(shape==RuleShape.Selectors)
        {
            var values=value.EnumerateArray().DistinctBy(v=>key=="itemClass"
                ? TradeCategories.ForItemClass(v.GetString()!)?.Id??v.GetString() : v.GetString()).ToArray();
            return values.Select(v=>new Term[]{new(key,v)}).ToList();
        }
        if(shape!=RuleShape.Conditions)return [[new(key,value)]];
        List<Term[]> result=key=="all"?[[]]:[];
        foreach(var child in value.EnumerateArray())
        {
            var options=Expand(child);
            if(key=="any")result.AddRange(options);
            else result=result.SelectMany(left=>options.Select(right=>left.Concat(right).ToArray())).ToList();
            if(result.Count>MaxBranches)throw new InvalidDataException("Too many alternatives. Narrow the rule to 32 searches or fewer.");
        }
        return result;
    }

    private static RuleTradeSearch Translate(Term[] terms,TradeStatCatalog catalog,string league,string listing)
    {
        string Identity(string key)=>terms.FirstOrDefault(t=>t.Key==key)?.Value.GetString()??"";
        var unique=Identity("uniqueName");
        var baseType=Identity("baseType");
        var itemClass=Identity("itemClass");
        var category=TradeCategories.ForItemClass(itemClass);
        var rarity=Identity("rarity");
        if(unique!="" && rarity=="")rarity="Unique";
        var context=new ParsedItem(itemClass,rarity,unique,baseType,[],[],[],"");
        var choices=new List<TradeFilterChoice>();
        var extra=new List<SiteValue>();
        var details=new List<string>();
        var notes=new List<string>();
        string corruption="any";
        TabletCount? count=null;
        foreach(var term in terms)
        {
            var value=term.Value;
            switch(term.Key)
            {
                case "itemClass":
                    if(category==null)throw new InvalidDataException("No trade category for "+itemClass);
                    if(baseType=="" && unique=="")Option(TradeField.Category,"Category",category.Id);
                    break;
                case "baseType": Option(TradeField.BaseType,"Base",value.GetString()!);break;
                case "uniqueName": Option(TradeField.UniqueName,"Unique",value.GetString()!);break;
                case "rarity": Option(TradeField.Rarity,"Rarity",value.GetString()!.ToLowerInvariant());break;
                case "itemLevel": Number("ilvl","Item level",value,TradeField.ItemLevel);break;
                case "tabletUses": Number("pseudo:tablet-uses","Uses remaining",value,TradeField.PseudoStat);break;
                case "unrevealedModifiers": Number("unrevealed-count","Unrevealed modifiers",value,TradeField.PseudoStat);break;
                case "augmentableSockets":
                    extra.Add(new("rune_sockets",Text(value,"min"),Text(value,"max")));
                    details.Add("Sockets"+Range(value));break;
                case "state": State(value.GetString()!,true);break;
                case "not" when value.TryGetProperty("state",out var states):
                    foreach(var state in states.EnumerateArray())State(state.GetString()!,false);
                    break;
                case "tradeStat": choices.Add(CanonicalStat(value));break;
                case "count" when count==null && !value.TryGetProperty("max",out _):
                    if(!value.TryGetProperty("min",out var minimumNode) ||
                        !minimumNode.TryGetInt32(out int minimum) || minimum < 1)
                        throw new InvalidDataException("Trade count groups require a positive minimum.");
                    var filters=value.GetProperty("filters");
                    if(minimum>filters.GetArrayLength())
                        throw new InvalidDataException("Trade count minimum exceeds the number of modifiers.");
                    details.Add($"At least {minimum} of {filters.GetArrayLength()}");
                    var counted=filters.EnumerateArray().Select(e=>CanonicalStat(e.GetProperty("tradeStat"),"   • ")).ToArray();
                    var ranges=new Dictionary<string,TradeFilterChoice>();
                    foreach(var stat in counted)
                        if(!ranges.TryAdd(stat.TradeId,stat))
                            throw new InvalidDataException("Duplicate stat in count group.");
                    count=new(minimum,ranges.Keys.ToArray()){Ranges=ranges};
                    break;
                default:throw new InvalidDataException($"Cannot represent this {term.Key} condition on Trade. No search sent.");
            }
        }
        if(choices.Count==0 && extra.Count==0 && count==null)throw new InvalidDataException("Add an item or modifier before searching.");
        var draft=new TradeDraft(league,listing,corruption,choices){Extra=extra,CountGroup=count};
        notes.AddRange(TradeFilters.Build(draft).Warnings);
        return new(draft,details.ToArray(),notes.Distinct().ToArray());

        void Option(TradeField field,string label,string option)
        {
            choices.Add(new(new(field.ToString(),field,label,null,option,""),true,Option:option));
            details.Add(label+" · "+(field==TradeField.Category?category!.Label:option));
        }

        void Number(string key,string label,JsonElement bounds,TradeField field)
        {
            var row=new TradeFilterRow(key,field,label,0,null,"");
            string id=key=="unrevealed-count"?BaseItemSearch.UnrevealedStatId:
                field==TradeField.PseudoStat?CanonicalStatResolver.Resolve(catalog,row,null).Id??"":"";
            if(field==TradeField.PseudoStat && !catalog.ContainsId(id))throw new InvalidDataException("Missing trade stat for "+label);
            choices.Add(new(row,true,Text(bounds,"min"),Text(bounds,"max"),TradeId:id));
            details.Add(label+Range(bounds));
        }

        void State(string state,bool include)
        {
            if(state=="Unmodifiable" && !include){notes.Add("Trade cannot exclude unmodifiable items separately.");return;}
            string flag=include?"true":"false";
            if(state=="Corrupted")
            {
                if(corruption!="any" && corruption!=flag)throw new InvalidDataException("Conflicting corruption filters.");
                corruption=flag;
            }
            else
            {
                extra.Add(RuleTradeConverter.StateFilter(state,include));
            }
            details.Add((include?"":"Not ")+state);
        }

        TradeFilterChoice CanonicalStat(JsonElement stat, string prefix="")
        {
            var id=stat.GetProperty("id").GetString()!;
            if(!StatCapabilities.For(id,catalog,null).Trade)
                throw new InvalidDataException("Cannot search for this modifier: " + TradeStatCatalog.DisplayTextForId(catalog,id));
            var label=TradeStatCatalog.DisplayTextForId(catalog,id);
            if(stat.TryGetProperty("kind",out _) || stat.TryGetProperty("source",out _) ||
               stat.TryGetProperty("minTier",out _) || stat.TryGetProperty("maxTier",out _))
                notes.Add("Official trade search cannot enforce affix slot, source or tier; inspect matching listings.");
            var row=new TradeFilterRow("canonical:"+id,
                id.StartsWith("pseudo.",StringComparison.Ordinal)?TradeField.PseudoStat:TradeField.ExactStat,label,0,null,"");
            details.Add(prefix+label+Range(stat));
            return new(row,true,Text(stat,"min"),Text(stat,"max"),TradeId:id);
        }


    }

    private static string Text(JsonElement element,string key)=>element.TryGetProperty(key,out var v)?v.ToString():"";
    private static string Range(JsonElement e)=>
        (e.TryGetProperty("min",out var min)?" ≥ "+min:"")+(e.TryGetProperty("max",out var max)?" ≤ "+max:"");
}
