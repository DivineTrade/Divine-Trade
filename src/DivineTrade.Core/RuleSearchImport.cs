// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DivineTrade.Core;

// Only replace conditions after validating the complete query and its reverse mapping.
public static class RuleSearchImport
{
    private static InvalidDataException Unsupported(string key)=>new($"Cannot transfer {key} to a rule. Remove it from the search and try again.");
    private static void Keys(JsonObject obj,params string[] allowed)
    {
        foreach(var pair in obj)if(!allowed.Contains(pair.Key))throw Unsupported(pair.Key);
    }
    private static JsonObject Object(JsonNode? n)=>n as JsonObject??throw Unsupported("invalid filter");
    private static JsonObject Range(JsonNode? n)
    {
        var value=n==null?new JsonObject():Object(n.DeepClone());
        Keys(value,"min","max");
        foreach(var kv in value)if(kv.Value?.GetValueKind()!=JsonValueKind.Number)throw Unsupported(kv.Key);
        return value;
    }
    public static JsonObject Parse(string link,TradeStatCatalog catalog) => Parse(link,catalog,GameCatalogs.Default.Pseudo);
    public static JsonObject Parse(string link,TradeStatCatalog catalog,PseudoStats? pseudo)
        => FromQuery(TradeFilters.ReadLinkQuery(link),catalog,pseudo);

    internal static JsonObject FromQuery(JsonElement decoded,TradeStatCatalog catalog,PseudoStats? pseudo)
    {
        CommunityRulePack.RejectDuplicateKeys(decoded);
        var query=Object(JsonNode.Parse(decoded.GetRawText()));
        Keys(query,"name","type","status","stats","filters");
        var all=new JsonArray();
        void Add(string key,JsonNode value)=>all.Add(new JsonObject{[key]=value});
        void Select(string key,params string[] values)=>Add(key,JsonSerializer.SerializeToNode(values)!);
        if(query["name"] is {} name)Select("uniqueName",name.GetValue<string>());
        if(query["type"] is {} type)Select("baseType",type.GetValue<string>());
        bool unique=query["name"]!=null;
        foreach(var section in Object(query["filters"]??new JsonObject()))
        {
            var block=Object(section.Value);
            if((bool?)block["disabled"]==true)continue;
            Keys(block,"filters","disabled");
            foreach(var pair in Object(block["filters"]))
            {
                var field=Object(pair.Value);
                var key=pair.Key;
                if(key is "ilvl" or "rune_sockets")
                {
                    Add(key=="ilvl"?"itemLevel":"augmentableSockets",Range(field));
                    continue;
                }
                Keys(field,"option");
                var option=(string?)field["option"];
                if(option=="any")continue;
                if(key=="category")
                {
                    var classes=TradeCategories.ItemClasses.Where(c=>TradeCategories.ForItemClass(c)?.Id==option).ToArray();
                    if(classes.Length==0)throw Unsupported("category "+option);
                    Select("itemClass",classes);
                }
                else if(key=="rarity")
                {
                    if(option=="nonunique")Select("rarity","Normal","Magic","Rare");
                    else if(option is "normal" or "magic" or "rare" or "unique")
                    {
                        Select("rarity",char.ToUpperInvariant(option[0])+option[1..]);
                        unique|=option=="unique";
                    }
                    else throw Unsupported("rarity "+option);
                }
                else
                {
                    all.Add(RuleTradeConverter.State(key,option) ?? throw Unsupported(key));
                }
            }
        }
        var expected=new List<string>();
        foreach(var entry in (query["stats"]??new JsonArray()).AsArray())
        {
            var group=Object(entry);
            if((bool?)group["disabled"]==true)continue;
            var kind=(string?)group["type"];
            if(kind is not ("and" or "count"))throw Unsupported("group "+kind);
            Keys(group,"type","filters","value","disabled");
            var bounds=Range(group["value"]);
            if(kind=="and" && bounds.Count>0)throw Unsupported("group bounds");
            // Trade search generation currently supports only minimum-count groups.
            // Reject other forms rather than silently dropping their semantics.
            if(kind=="count")
            {
                if(bounds["max"] is not null)throw Unsupported("maximum-count groups");
                if(bounds["min"] is null ||
                    !int.TryParse(bounds["min"]!.ToJsonString(),out var minimum) || minimum < 1)
                    throw Unsupported("count group minimum");
            }
            var items=kind=="and"?all:new JsonArray();
            foreach(var node in (group["filters"]??throw Unsupported("missing stats")).AsArray())
            {
                var filter=Object(node);
                if((bool?)filter["disabled"]==true)continue;
                Keys(filter,"id","value","disabled");
                var id=(string?)filter["id"]??throw Unsupported("missing stat ID");
                if(expected.Count>=12)throw Unsupported("more than 12 modifiers");
                expected.Add(id);
                var mod=Range(filter["value"]);
                items.Add(RuleTradeConverter.Condition(id,mod,kind=="count",catalog,pseudo));
            }
            if(kind=="count")
            {
                Add("count",RuleTradeConverter.Count(items,(int)bounds["min"]!));
            }
        }
        if(all.Count==0)throw Unsupported("an empty search");
        var result=new JsonObject {["all"]=all};
        var searches=RuleTradeSearch.Create(JsonSerializer.SerializeToElement(result),catalog,"Standard","securable");
        foreach(var search in searches)
        {
            var actual=search.Draft.Choices.Select(c=>c.TradeId).Where(id=>id.Length!=0)
                .Concat(search.Draft.CountGroup?.Ids??[]);
            if(!actual.Order().SequenceEqual(expected.Order()))throw Unsupported("ambiguous trade stats");
        }
        return result;
    }
}
