// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DivineTrade.Core;

// One tracker per captured item. Switching filters, including A → B → A,
// cannot increment a query twice in the same inspection.
public sealed class InspectionSearches(SearchHistory history)
{
    private readonly HashSet<(string League,string Query)> _seen=new();
    public void Complete(string league,string json)
    {
        var query=TradePricingClient.CanonicalQuery(json);
        if(_seen.Add((league,query)))history.Record(league,query);
    }
}

public sealed class SearchHistory(string path)
{
    public sealed record Entry(string League,string Query,int Count,bool Muted,DateTimeOffset UpdatedAt)
    {
        public bool ByInspection {get;init;}
    }
    private List<Entry> _entries=[];
    private bool _persistent;
    public string? Warning {get; private set;}
    public void Configure(bool persistent)
    {
        if(persistent==_persistent)return;
        _persistent=persistent;
        _entries.Clear(); // Never write a previous opt-out session to disk.
        Warning=null;
        if(!persistent)return;
        try
        {
            if(!File.Exists(path))return;
            if(new FileInfo(path).Length>8_388_608)throw new InvalidDataException();
            var saved=JsonSerializer.Deserialize<Entry[]>(File.ReadAllText(path));
            if(saved is null || saved.Length>200 || saved.Any(e=>e==null || e.Count<1 || e.Query==null || e.League==null))
                throw new InvalidDataException();
            _entries=saved.Select(e=>e.ByInspection?e:e with {Count=1,ByInspection=true}).ToList();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        { Warning="Cannot read search history. Using this session only."; }
    }
    public bool Suggest(string league,string query)=>Find(league,query) is { Count:>=2,Muted:false };
    private Entry? Find(string league,string query)=>_entries.Find(x=>x.League==league && x.Query==query);
    public void Record(string league,string query,bool mute=false)
    {
        var old=Find(league,query);
        if(old!=null)_entries.Remove(old);
        int count=old?.Count??0;
        if(!mute && count<int.MaxValue)count++;
        if(count==0)return;
        _entries.Insert(0,new(league,query,count,mute || old?.Muted==true,DateTimeOffset.UtcNow){ByInspection=true});
        if(_entries.Count>200)_entries.RemoveAt(200);
        if(!_persistent || Warning!=null)return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            var data=JsonSerializer.SerializeToUtf8Bytes(_entries);
            while(data.Length>8_388_608 && _entries.Count>1)
            {
                _entries.RemoveAt(_entries.Count-1);
                data=JsonSerializer.SerializeToUtf8Bytes(_entries);
            }
            if(data.Length>8_388_608)throw new InvalidDataException();
            File.WriteAllBytes(path+".tmp",data);
            File.Move(path+".tmp",path,true);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException)
        { Warning="Cannot save search history. Using this session only."; }
    }
}

public sealed record SearchRuleSeed(ParsedItem Item, TradeDraft Draft)
{
    public bool BaseComparison { get; init; }
    public string AddTo(CommunityRuleEditorDraft editor,out string[] omitted) =>
        AddTo(editor,out omitted,GameCatalogs.Default.Trade,GameCatalogs.Default.Pseudo);

    public string AddTo(CommunityRuleEditorDraft editor,out string[] omitted,TradeStatCatalog? catalog,PseudoStats? pseudo)
    {
        var conditions=new List<JsonObject>();
        var missing=new List<string>();
        static JsonObject Selector(string key,params string[] values)=>new(){[key]=JsonSerializer.SerializeToNode(values)};
        static JsonObject Bounds(string min,string max,bool integer)
        {
            JsonObject bounds=new();
            CommunityRuleEditorDraft.SetBound(bounds,"min",min,integer);
            CommunityRuleEditorDraft.SetBound(bounds,"max",max,integer);
            return bounds;
        }
        // Use the identical query conversion as URL import for representable searches.
        // Partial drafts (e.g. price filters) still need per-field omission feedback.
        JsonObject? complete=null;
        if(catalog!=null)
        {
            try
            {
                using var query=JsonDocument.Parse(TradeFilters.Build(Draft).Json);
                complete=RuleSearchImport.FromQuery(query.RootElement,catalog,pseudo);
            }
            catch(InvalidDataException ex){if(Draft.Extra.Count==0)missing.Add(ex.Message);}
        }
        if(complete!=null)
            conditions.AddRange(complete["all"]!.AsArray().Select(n=>n!.DeepClone().AsObject()));
        else
        {
            foreach(var choice in Draft.Choices.Where(c=>c.Selected))
            {
                var row=choice.Row;
                var option=choice.Option.Trim();
                switch(row.Field)
                {
                    case TradeField.Category:
                        var classes=TradeCategories.ItemClasses.Where(c=>TradeCategories.ForItemClass(c)?.Id==option).ToArray();
                        if(classes.Length>0)conditions.Add(Selector("itemClass",classes));else missing.Add(row.Label);
                        break;
                    case TradeField.BaseType or TradeField.UniqueName when option.Length>0:
                        conditions.Add(Selector(row.Field==TradeField.BaseType?"baseType":"uniqueName",option));break;
                    case TradeField.Rarity when option=="nonunique":
                        conditions.Add(Selector("rarity","Normal","Magic","Rare"));break;
                    case TradeField.Rarity when option is "normal" or "magic" or "rare" or "unique":
                        conditions.Add(Selector("rarity",char.ToUpperInvariant(option[0])+option[1..]));break;
                    case TradeField.ItemLevel when choice.Minimum!="" || choice.Maximum!="":
                        conditions.Add(new(){["itemLevel"]=Bounds(choice.Minimum,choice.Maximum,true)});break;
                    case TradeField.PseudoStat:
                    case TradeField.ExactStat when !TradeFilters.HasRarityAggregate(row):
                        try { conditions.Add(RuleTradeConverter.FromChoice(choice,false,catalog,pseudo)); }
                        catch(InvalidDataException ex){missing.Add(row.Label+" ("+ex.Message+")");}
                        break;
                    default:missing.Add(row.Label);break;
                }
            }
            if(Draft.CountGroup is {} count)
            {
                try
                {
                    var filters=new JsonArray();
                    foreach(var stat in count.Ids)
                        filters.Add(count.Ranges.TryGetValue(stat,out var range)
                            ? RuleTradeConverter.FromChoice(range,true,catalog,pseudo)
                            : RuleTradeConverter.Condition(stat,new JsonObject(),true,catalog,pseudo));
                    conditions.Add(new(){["count"]=RuleTradeConverter.Count(filters,count.Minimum)});
                }
                catch(InvalidDataException ex){missing.Add("Entire COUNT group: "+ex.Message);}
            }
            foreach(var extra in Draft.Extra)
                if(extra.Key=="rune_sockets" && (extra.Min!="" || extra.Max!=""))
                    conditions.Add(new(){["augmentableSockets"]=Bounds(extra.Min,extra.Max,true)});
                else if(RuleTradeConverter.State(extra.Key,extra.Option) is {} condition)
                    conditions.Add(condition);
                else missing.Add(TradeOptions.Fields.FirstOrDefault(f=>f.Key==extra.Key)?.Label ?? extra.Key);
            if(Draft.Corrupted is "true" or "false")
            {
                var state=Selector("state","Corrupted","Twice Corrupted");
                conditions.Add(Draft.Corrupted=="true"?state:new(){["not"]=state});
            }
        }
        if(conditions.Count==0)
        {
            missing.Add("No transferable conditions. Item class added for review.");
            conditions.Add(Selector("itemClass",Item.ItemClass));
        }
        var id=editor.AddRule(Draft.League);
        var rule=editor.Rules.Single(r=>(string?)r["id"]==id);

        rule["category"]=BaseComparison && InspectionLayout.Kind(Item)==InspectionKind.Equipment
            ? "crafting-base"
            : conditions.Any(x=>x.ContainsKey("tradeStat") || x.ContainsKey("uniqueName"))?"sniping-item":"crafting-base";
        rule["reason"]="Personal search criteria. Check similar listings.";
        static JsonObject All(IEnumerable<JsonObject> nodes)=>new(){["all"]=new JsonArray(nodes.ToArray())};
        rule["when"]=conditions.Count<=16?All(conditions):All(conditions.Chunk(16).Select(group=>All(group)));
        rule["title"]=RuleText.Name(rule,catalog);
        omitted=missing.Distinct().ToArray();
        return id;
    }
}
