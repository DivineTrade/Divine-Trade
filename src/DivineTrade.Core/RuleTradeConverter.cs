using System.Text.Json.Nodes;

namespace DivineTrade.Core;

public readonly record struct StatCapabilities(bool Trade, bool Local, bool Pseudo)
{
    internal static string? DerivedKey(string id) =>
        id.StartsWith("pseudo.",StringComparison.Ordinal) ? DerivedIds.GetValueOrDefault(id) : null;

    private static readonly IReadOnlyDictionary<string,string> DerivedIds =
        TradeStatOverrides.Default.Document.PseudoIds.Where(p=>DerivedTradeStats.Supports(p.Key)).ToDictionary(p=>p.Value,p=>p.Key);

    public static StatCapabilities For(string id,TradeStatCatalog? catalog,PseudoStats? calculator)
    {
        bool pseudo=id.StartsWith("pseudo.",StringComparison.Ordinal);
        bool trade=TradeFilters.IsSupportedStatId(id,pseudo) && catalog?.ContainsId(id)==true;
        return new(trade,trade && (!pseudo || calculator?.SupportsTradeId(id)==true || DerivedKey(id)!=null),pseudo);
    }
}

internal static class RuleTradeConverter
{
    private static readonly Dictionary<string,string> States=new()
    {
        ["corrupted"]="Corrupted",["twice_corrupted"]="Twice Corrupted",["identified"]="Unidentified",
        ["mirrored"]="Mirrored",["sanctified"]="Sanctified",["fractured_item"]="Fractured"
    };
    internal static JsonObject? State(string key,string? option)
    {
        if(!States.TryGetValue(key,out var state) || option is not ("true" or "false"))return null;
        var selector=new JsonObject {["state"]=new JsonArray(JsonValue.Create(state))};
        return (option=="true")!=(key=="identified") ? selector : new JsonObject{["not"]=selector};
    }
    internal static SiteValue StateFilter(string state,bool include)
    {
        var key=States.FirstOrDefault(pair=>pair.Value==state).Key ?? throw new InvalidDataException("Unsupported state: "+state);
        return new(key,Option:include!=(key=="identified")?"true":"false");
    }

    internal static JsonObject Condition(string id,JsonObject bounds,bool grouped,TradeStatCatalog? catalog,PseudoStats? pseudo)
    {
        if(!grouped && id is ("pseudo.pseudo_number_of_uses_remaining" or BaseItemSearch.UnrevealedStatId))
        {
            if(bounds.Count==0)throw new InvalidDataException("A bound is required for this property.");
            return new(){[id==BaseItemSearch.UnrevealedStatId?"unrevealedModifiers":"tabletUses"]=bounds};
        }
        if(!StatCapabilities.For(id,catalog,pseudo).Local)
            throw new InvalidDataException("Cannot evaluate locally: "+TradeStatCatalog.DisplayTextForId(catalog,id));
        bounds["id"]=id;
        return new(){["tradeStat"]=bounds};
    }

    internal static JsonObject Count(JsonArray filters,int minimum)
    {
        if(minimum<1 || minimum>filters.Count || filters.Count>12)
            throw new InvalidDataException("Invalid COUNT group size.");
        return new(){["min"]=minimum,["filters"]=filters};
    }

    internal static JsonObject FromChoice(TradeFilterChoice choice,bool grouped,TradeStatCatalog? catalog,PseudoStats? pseudo)
    {
        var values=new Dictionary<string,decimal>();
        foreach(var (name,text) in new[]{("min",choice.Minimum),("max",choice.Maximum)})
        {
            if(string.IsNullOrWhiteSpace(text))continue;
            var parsed=new JsonObject();
            CommunityRuleEditorDraft.SetBound(parsed,name,text,false);
            if(parsed[name] is not JsonValue v || !decimal.TryParse(v.ToJsonString(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var number))
                throw new InvalidDataException("Invalid bound for "+choice.Row.Label);
            values[name]=number;
        }
        var bounds=new JsonObject();
        foreach(var pair in CanonicalStatResolver.ToCanonicalBounds(choice.Row,choice.TradeId,values))bounds[pair.Key]=pair.Value;
        return Condition(choice.TradeId,bounds,grouped,catalog,pseudo);
    }
}
