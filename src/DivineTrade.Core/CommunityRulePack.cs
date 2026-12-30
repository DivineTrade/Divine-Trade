// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DivineTrade.Core;

// A bounded, declarative rule tree. No API, executable condition, or price inference.
internal sealed class CommunityRulePack
{
    private enum Truth { False, Unknown, True }
    private sealed record Result(Truth Value, string[] Keys)
    {
        public static Result Of(Truth value) => new(value, []);
        public IReadOnlyList<MatchDetail> Details {get;init;}=[];
        public static Result Measure(string label,int? value,int? min,int? max)
        {
            var truth=Bounds(value,min,max);
            return truth==Truth.True && value is int n
                ? new Result(truth,[]){Details=[MatchDetail.Number(label,n,min,max)]} : Of(truth);
        }
        public string[] CountedKeys { get; init; } = [];
        public decimal Total { get; init; }
        public string? Base { get; init; }
        public int? MinLevel { get; init; }
        public int? MaxLevel { get; init; }
        public bool? Fractured { get; init; }
        public string? RequiredRarity { get; init; }
        public bool Uncorrupted { get; init; }
        public bool Unrevealed { get; init; }
        public IReadOnlyList<HighlightSearchBound> Bounds { get; init; } = [];
    }
    private sealed record ObservedLine(string Key);
    private sealed record Observation(ParsedItem Item, string? Base, int? Level, bool Complete, ObservedLine[] Lines, TradeStatCatalog? Catalog, PseudoStats? Pseudo, ItemAnalysis? Analysis)
    {
        public IReadOnlyList<CanonicalStatResolver.CanonicalObservedStat> Canonical =>
            _canonical ??= Analysis?.Canonical ?? CanonicalStatResolver.Observe(Item, Catalog, Pseudo);
        private IReadOnlyList<CanonicalStatResolver.CanonicalObservedStat>? _canonical;
    }
    private delegate Result Condition(Observation item);
    private sealed record Rule(string Id, string Title, string Category, string Reason, bool Enabled, bool PlaySound, bool PlayAnimation, string? Hint, StrategyGuide[] Guides, Condition When, string ConditionsJson, TabletComparison? Comparison,RuleCreator? Creator,LeagueWindow? Validity);
    private readonly Rule[] _rules;
    public string Title { get; }
    public string Version { get; }
    public string GameVersion { get; }
    public int Count => _rules.Length;
    public int EnabledCount => _rules.Count(r => r.Enabled);
    private CommunityRulePack(string title, string version, string gameVersion, Rule[] rules)
    { Title = title; Version = version; GameVersion = gameVersion; _rules = rules; }

    internal static void RejectDuplicateKeys(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in element.EnumerateObject())
            {
                if (!keys.Add(p.Name)) throw new InvalidDataException("Duplicate JSON key: " + p.Name);
                RejectDuplicateKeys(p.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var child in element.EnumerateArray()) RejectDuplicateKeys(child);
    }
    internal static CommunityRulePack Parse(JsonElement root,Dictionary<string,RuleCreator>? catalog=null)
    {
        CheckFields(root, "pack", ["schemaVersion","packId","packVersion","title","gameVersion","reviewedAt","description","sources","rules"], ["strategies","creators","deletedRuleIds"]);
        var creators=RuleCreator.Read(root,catalog);
        Id(root.GetProperty("packId"), "packId");
        var title = Text(root.GetProperty("title"),120,"title");
        var version = Text(root.GetProperty("packVersion"),50,"packVersion");
        var gameVersion = Text(root.GetProperty("gameVersion"),60,"gameVersion");
        if (!DateOnly.TryParseExact(Text(root.GetProperty("reviewedAt"),10,"reviewedAt"),"yyyy-MM-dd",
            CultureInfo.InvariantCulture,DateTimeStyles.None,out _)) throw Error("reviewedAt","expected YYYY-MM-DD.");
        Text(root.GetProperty("description"),1000,"description");
        var sourceIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in Array(root.GetProperty("sources"),0,500,"sources"))
        {
            CheckFields(source,"source",["id","url","kind","note"]);
            var id = Id(source.GetProperty("id"),"source id");
            if (!sourceIds.Add(id)) throw Error(id,"duplicate source id.");
            var url = source.GetProperty("url");
            if (url.ValueKind != JsonValueKind.Null &&
                !Text(url,500,id+" url").StartsWith("https://",StringComparison.Ordinal))
                throw Error(id,"source URL must be HTTPS or null.");
            Choice(source.GetProperty("kind"),"source kind",["official","database","guide","community","wiki","video-metadata","user-item","user-fixtures"]);
            Text(source.GetProperty("note"),1000,id+" note");
        }
        var strategies = new Dictionary<string,StrategyGuide>(StringComparer.Ordinal);
        if (root.TryGetProperty("strategies",out var strategyList))
        foreach (var strategy in Array(strategyList,0,100,"strategies"))
        {
            CheckFields(strategy,"strategy",["id","title","url"],["creatorId","validity"]);
            var sid=Id(strategy.GetProperty("id"),"strategy id");
            var stitle=Text(strategy.GetProperty("title"),120,"strategy title");
            var url=Text(strategy.GetProperty("url"),500,"strategy url");
            if(!new ExternalLink(LinkKind.Guide,url).Allowed())
                throw Error(sid,"Use a valid HTTPS YouTube video or Maxroll PoE2 guide URL.");
            RuleCreator? author=null;
            if(strategy.TryGetProperty("creatorId",out var authorId) && !creators.TryGetValue(Id(authorId,"guide creator"),out author))
                throw Error(sid,"unknown guide creator.");
            if (!strategies.TryAdd(sid,new(sid,stitle,url,author?.AuthorName){Validity=LeagueWindow.Read(strategy)})) throw Error(sid,"duplicate strategy id.");
        }
        var ruleIds = new HashSet<string>(StringComparer.Ordinal);
        if (root.TryGetProperty("deletedRuleIds",out var deleted))
            foreach (var entry in Array(deleted,0,500,"deletedRuleIds"))
                if (!ruleIds.Add(Id(entry,"deleted rule id")))
                    throw Error("deletedRuleIds","duplicate deleted rule id.");
        var rules = new List<Rule>();
        foreach (var r in Array(root.GetProperty("rules"),0,500,"rules"))
        {
            CheckFields(r,"rule",["id","title","category","enabled","reviewStatus","reason","evidence","when","reviewNotes"],["playSound","playAnimation","hint","strategyId","strategyIds","createdAt","creatorId","validity"]);
            if(r.TryGetProperty("createdAt",out var stamp) && (stamp.ValueKind!=JsonValueKind.String || !stamp.TryGetDateTimeOffset(out _)))
                throw Error("createdAt","expected ISO timestamp.");
            var id = Id(r.GetProperty("id"),"rule id");
            if (!ruleIds.Add(id)) throw Error(id,"duplicate rule id.");
            var label = Text(r.GetProperty("title"),120,id+" title");
            var category = Choice(r.GetProperty("category"),id+" category",HighlightCategories.All.Keys.ToArray());
            var review = Choice(r.GetProperty("reviewStatus"),id+" reviewStatus",["user-confirmed","research-reviewed","candidate","personal"]);
            var enabled = r.GetProperty("enabled");
            if (enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw Error(id,"enabled must be boolean.");
            bool on = enabled.GetBoolean();
            bool playSound = false;
            if (r.TryGetProperty("playSound",out var sound))
            {
                if (sound.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw Error(id,"playSound must be boolean.");
                playSound = sound.GetBoolean();
            }
            bool playAnimation = true;
            if (r.TryGetProperty("playAnimation",out var animation))
            {
                if (animation.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw Error(id,"playAnimation must be boolean.");
                playAnimation = animation.GetBoolean();
            }
            if (on && review == "candidate") throw Error(id,"candidate must be disabled.");
            var reason = Text(r.GetProperty("reason"),RuleText.StoredReasonLimit,id+" reason");
            if(RuleText.LengthError(reason,category) is {} problem)throw Error(id,problem);
            string? hint = r.TryGetProperty("hint",out var hintValue) ? Text(hintValue,800,id+" hint") : null;
            Text(r.GetProperty("reviewNotes"),1000,id+" reviewNotes");
            var evidence = Array(r.GetProperty("evidence"),review=="personal"?0:1,16,id+" evidence")
                .Select(x => Id(x,id+" evidence")).ToArray();
            if (evidence.Distinct(StringComparer.Ordinal).Count()!=evidence.Length || evidence.Any(e=>!sourceIds.Contains(e)))
                throw Error(id,"duplicate or unknown evidence id.");
            int nodes = 0;
            var condition = Compile(r.GetProperty("when"),id+" when",1,ref nodes);
            var guides=new List<StrategyGuide>();
            void AddGuide(JsonElement reference)
            {
                string key=Id(reference,id+" strategy");
                if(!strategies.TryGetValue(key,out var guide) || guides.Contains(guide))
                    throw Error(id,"unknown or duplicate strategy reference.");
                guides.Add(guide);
            }
            if(r.TryGetProperty("strategyId",out var single))AddGuide(single);
            if(r.TryGetProperty("strategyIds",out var multiple))
            {
                if(guides.Count>0)throw Error(id,"use only strategyIds.");
                foreach(var reference in Array(multiple,1,16,id+" strategyIds"))AddGuide(reference);
            }
            RuleCreator? creator=null;
            if(r.TryGetProperty("creatorId",out var creatorId) && !creators.TryGetValue(Id(creatorId,id+" creatorId"),out creator))
                throw Error(id,"unknown creatorId.");
            rules.Add(new(id,label,category,reason,on,playSound,playAnimation,hint,StrategyGuide.Sorted(guides),condition,JsonSerializer.Serialize(r.GetProperty("when")),
                category=="s-tier-tablet" ? TabletComparison.FromRule(r.GetProperty("when")) : null,creator,LeagueWindow.Read(r)));
        }
        return new(title,version,gameVersion,rules.ToArray());
    }
    internal static void ValidateCondition(JsonElement when)
    {
        int nodes=0;
        Compile(when,"Rule",1,ref nodes);
    }

    private static Condition Compile(JsonElement node, string path, int depth, ref int nodes)
    {
        if (++nodes > RuleOperators.MaxNodes || depth > RuleOperators.MaxDepth) throw Error(path,$"condition tree exceeds {RuleOperators.MaxNodes} nodes or depth {RuleOperators.MaxDepth}.");
        if (node.ValueKind != JsonValueKind.Object) throw Error(path,"expected condition object.");
        var props = node.EnumerateObject().ToArray();
        if (props.Length != 1) throw Error(path,"expected exactly one condition operator.");
        var property = props[0]; var value = property.Value; string op=property.Name; path += "."+op;
        var definition=RuleOperators.Find(op) ?? throw Error(path,"unknown condition operator.");
        switch (definition.Shape)
        {
            case RuleShape.Conditions:
            {
                bool all = op=="all";
                var children = new List<Condition>();
                foreach (var child in Array(value,1,RuleOperators.MaxChildren,path))
                    children.Add(Compile(child,path,depth+1,ref nodes));
                return item =>
                {
                    bool unknown = false, yes = false;
                    var keys = new List<string>();
                    var positives=new List<Result>();
                    foreach (var child in children)
                    {
                        var result = child(item);
                        if (all && result.Value==Truth.False) return Result.Of(Truth.False);
                        if (result.Value==Truth.Unknown) unknown=true;
                        if (result.Value==Truth.True) { yes=true; keys.AddRange(result.Keys); positives.Add(result); }
                    }
                    var truth=all ? (unknown?Truth.Unknown:Truth.True) :
                        (yes?Truth.True:unknown?Truth.Unknown:Truth.False);
                    return truth==Truth.True ? new Result(truth,keys.Distinct(StringComparer.Ordinal).ToArray())
                    {
                        CountedKeys=positives.SelectMany(r=>r.CountedKeys).ToArray(),
                        Base=positives.Select(r=>r.Base).FirstOrDefault(b=>b is not null),
                        MinLevel=positives.Max(r=>r.MinLevel), MaxLevel=positives.Min(r=>r.MaxLevel),
                        Unrevealed=positives.Any(r=>r.Unrevealed),
                        Uncorrupted=positives.Any(r=>r.Uncorrupted),
                        Fractured=positives.FirstOrDefault(r=>r.Fractured.HasValue)?.Fractured,
                        RequiredRarity=positives.FirstOrDefault(r=>r.RequiredRarity!=null)?.RequiredRarity,
                        Details=positives.SelectMany(r=>r.Details).ToArray(),
                        Bounds=positives.SelectMany(r=>r.Bounds).ToArray()
                    } : Result.Of(truth);
                };
            }
            case RuleShape.StatGroup:
            {
                bool weighted=definition.Weighted, counted=op=="count";
                CheckFields(value,path,["filters"],definition.Bounds is not null ? ["min","max"] : []);
                decimal? lower=null,upper=null;
                if(definition.Bounds is {} bounds)
                {
                    lower=Bound(value,"min",bounds,path); upper=Bound(value,"max",bounds,path);
                    Range(lower,upper,path);
                    if(lower is null && upper is null) throw Error(path,"set a minimum or maximum.");
                }
                var filters=new List<(Condition Match,decimal Weight)>();
                foreach(var entry in Array(value.GetProperty("filters"),1,RuleOperators.MaxChildren,path))
                {
                    if(++nodes>RuleOperators.MaxNodes || depth>=RuleOperators.MaxDepth) throw Error(path,$"condition tree exceeds {RuleOperators.MaxNodes} nodes or depth {RuleOperators.MaxDepth}.");
                    CheckFields(entry,path,[],weighted ? ["tradeStat","weight"] : ["tradeStat"]);
                    if (!entry.TryGetProperty("tradeStat",out var mod)) throw Error(path,"expected a canonical tradeStat condition.");
                    var test=CompileTradeStat(mod,path,definition.OptionalStats);
                    filters.Add((test,Number(entry,"weight",path)??1));
                }
                return item=>
                {
                    var results=filters.Select(f=>(Hit:f.Match(item),f.Weight)).ToArray();
                    var hits=results.Where(r=>r.Hit.Value==Truth.True).ToArray();
                    int unknown=results.Count(r=>r.Hit.Value==Truth.Unknown);
                    if(op=="none")return Result.Of(hits.Length>0?Truth.False:unknown>0?Truth.Unknown:Truth.True);
                    if(op=="if" && results.Any(r=>r.Hit.Value==Truth.False))return Result.Of(Truth.False);
                    if(counted)
                    {
                        if(hits.Length+unknown<lower || hits.Length>upper)return Result.Of(Truth.False);
                        if(hits.Length<lower || hits.Length+unknown>upper)return Result.Of(Truth.Unknown);
                    }
                    else if(unknown>0)return Result.Of(Truth.Unknown);
                    if(weighted)
                    {
                        decimal sum=hits.Sum(r=>r.Hit.Total*r.Weight);
                        if(sum<lower || sum>upper)return Result.Of(Truth.False);
                    }
                    var hitKeys=hits.SelectMany(r=>r.Hit.Keys).Distinct().ToArray();
                    return new Result(Truth.True,hitKeys)
                        {CountedKeys=counted?hitKeys:[],Details=hits.SelectMany(r=>r.Hit.Details).ToArray(),Bounds=hits.SelectMany(r=>r.Hit.Bounds).ToArray()};
                };
            }
            case RuleShape.Negation:
            {
                var child=Compile(value,path,depth+1,ref nodes);
                bool excludesCorruption=value.TryGetProperty("state",out var states) &&
                    states.ValueKind==JsonValueKind.Array && states.EnumerateArray().Any(v=>v.GetString()=="Corrupted");
                bool excludesFractured=states.ValueKind==JsonValueKind.Array && states.EnumerateArray().Any(v=>v.GetString()=="Fractured");
                return item=>Result.Of(child(item).Value switch { Truth.True=>Truth.False,Truth.False=>Truth.True,_=>Truth.Unknown })
                    with { Uncorrupted=excludesCorruption,
                        Fractured=excludesFractured ? false : null };
            }
            case RuleShape.Selectors:
            {
                var selectors=Array(value,1,RuleOperators.MaxChildren,path).Select(x=>Text(x,RuleOperators.MaxSelectorLength,path)).ToArray();
                if (selectors.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=selectors.Length) throw Error(path,"duplicate selector.");
                if(definition.Choices.Count>0 && selectors.Any(s=>!definition.Choices.Contains(s,StringComparer.Ordinal))) throw Error(path,"unknown "+op+".");
                var normalized=new HashSet<string>(selectors.Select(Clean),StringComparer.OrdinalIgnoreCase);
                return item =>
                {
                    if (op=="state")
                    {
                        bool found=item.Item.States.Any(normalized.Contains) || normalized.Contains("Fractured") && BaseItemSearch.IsFracturedItem(item.Item);
                        return Result.Of(found?Truth.True:item.Complete?Truth.False:Truth.Unknown)
                            with { Fractured=normalized.SetEquals(["Fractured"]) ? true : null };
                    }
                    if (op=="uniqueName" && !UniqueInspectionSearch.IsEligible(item.Item)) return Result.Of(Truth.False);
                    string? actual=op switch {"itemClass"=>item.Item.ItemClass,"rarity"=>item.Item.Rarity,"uniqueName"=>item.Item.Name,_=>item.Base};
                    return Result.Of(string.IsNullOrWhiteSpace(actual)?Truth.Unknown:normalized.Contains(Clean(actual))?Truth.True:Truth.False)
                        with { Base=op=="baseType"?actual:null,
                            RequiredRarity=op=="rarity" && selectors.Length==1 ? item.Item.Rarity.ToLowerInvariant() : null };
                };
            }
            case RuleShape.IntegerBounds:
            {
                CheckFields(value,path,[],["min","max"]);
                var bounds=definition.Bounds!;
                int? min=Int(value,"min",(int)bounds.Minimum,(int)bounds.Maximum,path);
                int? max=Int(value,"max",(int)bounds.Minimum,(int)bounds.Maximum,path);
                Range(min,max,path);
                if(min is null && max is null)throw Error(path,"at least one bound required.");
                return op switch
                {
                    "tabletUses"=>item=>Result.Measure("Tablet uses",item.Item.TabletUses,min,max),
                    "itemLevel"=>item=>Result.Measure("Item level",item.Level,min,max) with { MinLevel=min,MaxLevel=max },
                    "unrevealedModifiers"=>item=>Result.Measure("Unrevealed modifiers",BaseItemSearch.UnrevealedCount(item.Item),min,max) with { Unrevealed=true },
                    "augmentableSockets"=>item=>
                    {
                        var sockets=TradeOptions.Detect(item.Item,null!);
                        return sockets.TryGetValue("rune_sockets",out var raw) &&
                            int.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out var count)
                            ? Result.Measure("Augmentable sockets",count,min,max) : Result.Of(Truth.Unknown);
                    },
                    _=>throw Error(path,"unsupported measurement operator.")
                };
            }
            case RuleShape.TradeStat: return CompileTradeStat(value,path);
            default: throw Error(path,"unknown condition operator.");
        }
    }

    // Official trade stat IDs and values are already in canonical trade units.
    // Never reverse-map them to clipboard text when compiling imported rules.
    private static Condition CompileTradeStat(JsonElement value,string path,bool optional=false)
    {
        CheckFields(value,path,["id"],["min","max","kind","source","minTier","maxTier"]);
        var id=Text(value.GetProperty("id"),128,path+" id");
        if(!TradeFilters.IsSupportedStatId(id,id.StartsWith("pseudo.",StringComparison.Ordinal)))throw Error(path,"unsupported trade stat ID.");
        if(id.StartsWith("pseudo.",StringComparison.Ordinal) &&
            (value.TryGetProperty("kind",out _) || value.TryGetProperty("source",out _) ||
             value.TryGetProperty("minTier",out _) || value.TryGetProperty("maxTier",out _)))
            throw Error(path,"pseudo stats do not have affix kind, source or tier.");
        var min=Number(value,"min",path);
        var max=Number(value,"max",path);
        Range(min,max,path);
        ModifierKind? kind=value.TryGetProperty("kind",out var kindValue)
            ? Enum.Parse<ModifierKind>(Choice(kindValue,path+" kind",RuleOperators.AffixKinds)) : null;
        string? source=value.TryGetProperty("source",out var sourceValue)
            ? Choice(sourceValue,path+" source",RuleOperators.StatSources) : null;
        var minTier=Int(value,"minTier",(int)RuleOperators.TierBounds.Minimum,(int)RuleOperators.TierBounds.Maximum,path);
        var maxTier=Int(value,"maxTier",(int)RuleOperators.TierBounds.Minimum,(int)RuleOperators.TierBounds.Maximum,path);
        Range(minTier,maxTier,path);
        return item=>
        {
            if(!StatCapabilities.For(id,item.Catalog,item.Pseudo).Local)return Result.Of(Truth.Unknown);
            if(StatCapabilities.DerivedKey(id) is not null && (!item.Complete || !item.Canonical.Any(s=>s.Id==id)))
                return Result.Of(Truth.Unknown);
            bool uncertain=!item.Complete;
            foreach(var observed in item.Canonical.Where(s=>s.Id==id))
            {
                var truth=Bounds(observed.Value,min,max);
                if(kind is not null && observed.Kind!=kind && observed.Kind!=ModifierKind.Unknown)
                    continue;
                if(kind is not null && observed.Kind==ModifierKind.Unknown)
                    truth=Truth.Unknown;
                if(source is not null)
                {
                    // An absent source is not proof of an ordinary affix. Only
                    // kinds with an intrinsic source can be classified safely.
                    var actual=observed.Source ?? (observed.Kind switch
                    {
                        ModifierKind.Implicit=>"implicit", ModifierKind.Unique=>"unique",
                        ModifierKind.Rune=>"rune", ModifierKind.Enchant=>"enchant",
                        ModifierKind.Crafted=>"crafted", _=>null
                    });
                    if(actual is null)
                    {
                        uncertain=true;
                        continue;
                    }
                    if(!string.Equals(actual,source,StringComparison.OrdinalIgnoreCase))continue;
                }
                var tier=Bounds(observed.Tier,minTier,maxTier);
                if(optional && (tier==Truth.False || truth==Truth.False))return Result.Of(Truth.False);
                if(tier==Truth.False)continue;
                if(tier==Truth.Unknown)truth=Truth.Unknown;
                if(truth==Truth.True)
                {
                    var label=TradeStatCatalog.DisplayTextForId(item.Catalog,id);
                    var details=new List<MatchDetail>();
                    if(observed.Value is decimal n)
                        details.Add(MatchDetail.Number(label,n,min,max,label.Contains("#%")?"%":""));
                    else details.Add(new(label,"Present","Present"));
                    if(observed.Tier is int t && (minTier!=null || maxTier!=null))
                        details.Add(MatchDetail.Number(label+" · Tier",t,minTier,maxTier,prefix:"T"));
                    var bounds=new List<HighlightSearchBound>();
                    bool exactOrigin=id.StartsWith("fractured.",StringComparison.Ordinal) ||
                        id.StartsWith("crafted.",StringComparison.Ordinal) || id.StartsWith("desecrated.",StringComparison.Ordinal);
                    if(min!=null || max!=null || exactOrigin)
                    {
                        var values=new Dictionary<string,decimal>();
                        if(min.HasValue)values["min"]=min.Value;
                        if(max.HasValue)values["max"]=max.Value;
                        if(observed.Row is {} row)values=CanonicalStatResolver.FromCanonicalBounds(row,id,values);
                        bounds.Add(new(observed.Key,values.TryGetValue("min",out var lo)?lo:null,
                            values.TryGetValue("max",out var hi)?hi:null) { ExactTradeId=exactOrigin?id:null });
                    }
                    return new Result(Truth.True,observed.Keys){Details=details,Total=observed.Value??0,Bounds=bounds};
                }
                if(truth==Truth.Unknown)uncertain=true;
            }
            return Result.Of(uncertain?Truth.Unknown:optional?Truth.True:Truth.False);
        };
    }

    internal HighlightEvaluation Evaluate(ParsedItem item,string? league,DateTimeOffset now,TradeStatCatalog? catalog,PseudoStats? pseudo = null,ItemAnalysis? analysis=null)
    {
        if (EnabledCount==0) return HighlightEvaluation.Empty;
        var observed=Observe(item,catalog,pseudo,analysis);
        var matches=new List<HighlightMatch>();
        foreach (var rule in _rules)
        {
            if(!rule.Enabled || rule.Validity?.Applies(league,now)==false)continue;
            var category=HighlightCategories.All[rule.Category];
            if(category.IdentifiedUniqueOnly && !UniqueInspectionSearch.IsEligible(item))continue;
            if(category.ExcludedStates.Length>0 && (!observed.Complete || item.States.Any(s=>
                category.ExcludedStates.Contains(s=="Fractured Item"?"Fractured":s,StringComparer.OrdinalIgnoreCase))))continue;
            var result=rule.When(observed);
            if (result.Value!=Truth.True) continue;
            var activeGuides=rule.Guides.Where(g=>g.Validity?.Applies(league,now)!=false).ToArray();
            string color=category.Color;
            var keys=new HashSet<string>(result.Keys,StringComparer.Ordinal);
            matches.Add(new(rule.Id,rule.Title,color,observed.Lines.Where(l=>keys.Contains(l.Key)).Select(l=>l.Key).Concat(keys.Where(k=>k.StartsWith("pseudo:",StringComparison.Ordinal))).ToArray())
                {Details=result.Details.Distinct().ToArray(),ConditionsJson=rule.ConditionsJson,
                    Creator=rule.Creator,Comparison=rule.Comparison is {} comparison ? comparison with {CountedKeys=result.CountedKeys} : null,Category=rule.Category,Reason=rule.Reason,Hint=rule.Hint,Guides=activeGuides,StrategyTitle=activeGuides.FirstOrDefault()?.Label,StrategyUrl=activeGuides.FirstOrDefault()?.Url,PlaySound=rule.PlaySound,PlayAnimation=rule.PlayAnimation,Pack=Title+" · "+Version,
                    Fractured=result.Fractured,RequiredRarity=result.RequiredRarity,
                    CompareUnrevealed=result.Unrevealed,ExactBase=result.Base,MinimumItemLevel=result.MinLevel,MaximumItemLevel=result.MaxLevel,
                    RequiresUncorrupted=result.Uncorrupted || category.ExcludedStates.Contains("Corrupted"),SearchBounds=result.Bounds});
        }
        return new(matches.ToArray());
    }
    private static Observation Observe(ParsedItem item,TradeStatCatalog? catalog,PseudoStats? pseudo,ItemAnalysis? analysis)
    {
        var levels=item.Properties.Where(p=>p.Label.Equals("Item Level",StringComparison.OrdinalIgnoreCase)).ToArray();
        int? level=levels.Length==1 && int.TryParse(levels[0].Value,NumberStyles.None,CultureInfo.InvariantCulture,out var n) && n>0?n:null;
        bool complete=level.HasValue && !item.States.Contains("Unidentified",StringComparer.OrdinalIgnoreCase) &&
            item.Modifiers.All(g=>g.Kind!=ModifierKind.Unknown && g.Lines.Count>0 && g.Lines.All(l=>
                !l.Rolls.Any(r=>!r.IsWithinRange) && !HighlightRules.StatText(l).Contains('(') && !HighlightRules.StatText(l).Contains(')')));
        var lines=item.Modifiers.SelectMany((g,gi)=>g.Lines.Select((_,li)=>
            new ObservedLine($"mod:{gi}:{li}"))).ToArray();
        return new(item,ExactBase(item,complete),level,complete,lines,catalog,pseudo,analysis);
    }
    // Magic clipboard names contain affix names. Only remove exact, anchored names
    // supplied by advanced headers; otherwise leave the base unknown. Never change trade parsing.
    private static string? ExactBase(ParsedItem item,bool complete)
    {
        if (!item.Rarity.Equals("Magic",StringComparison.OrdinalIgnoreCase))
            return string.IsNullOrWhiteSpace(item.BaseType) ||
                (item.Rarity is "Rare" or "Unique") && item.Name.Equals(item.BaseType,StringComparison.OrdinalIgnoreCase)
                ? null:Clean(item.BaseType);
        if (!complete) return null;
        var prefixes=item.Modifiers.Where(g=>g.Kind==ModifierKind.Prefix).ToArray();
        var suffixes=item.Modifiers.Where(g=>g.Kind==ModifierKind.Suffix).ToArray();
        if (prefixes.Length>1 || suffixes.Length>1 || prefixes.Length+suffixes.Length==0 ||
            item.Modifiers.Any(g=>g.Kind is ModifierKind.Explicit or ModifierKind.Crafted)) return null;
        string name=Clean(item.Name);
        foreach (var p in prefixes)
        {
            if (!p.IsAdvanced || string.IsNullOrWhiteSpace(p.Name)) return null;
            var prefix=Clean(p.Name)+" ";
            if (!name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) return null;
            name=name[prefix.Length..];
        }
        foreach (var s in suffixes)
        {
            if (!s.IsAdvanced || string.IsNullOrWhiteSpace(s.Name)) return null;
            var suffix=" "+Clean(s.Name);
            if (!name.EndsWith(suffix,StringComparison.OrdinalIgnoreCase)) return null;
            name=name[..^suffix.Length];
        }
        return string.IsNullOrWhiteSpace(name)?null:name;
    }
    internal static string? Source(ModifierGroup group)
    {
        string? qualifier=group.Source?.Trim().ToLowerInvariant();
        // The parser preserves explicit header origins; some clients use a
        // trailing line annotation instead. Never classify such a line as ordinary.
        var annotations=group.Lines.Select(l=>Regex.Match(l.Raw,@"\((crafted|desecrated|fractured|sanctified|socketed|bonded|rune|implicit|enchant)\)\s*$",
                RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
            .Where(m=>m.Success).Select(m=>m.Groups[1].Value.ToLowerInvariant()).Distinct().ToArray();
        if (annotations.Length>1) return null;
        if (annotations.Length==1)
        {
            if (qualifier is not null && qualifier!=annotations[0] && !(qualifier=="master crafted"&&annotations[0]=="crafted")) return null;
            qualifier=annotations[0];
        }
        if (qualifier is "crafted" or "master crafted" || group.Kind==ModifierKind.Crafted || group.CraftedRank.HasValue) return "crafted";
        if (qualifier=="desecrated") return "desecrated";
        if (qualifier is "fractured" or "sanctified" or "socketed" or "bonded") return "special";
        if (qualifier is not null && qualifier is not ("implicit" or "explicit" or "rune" or "enchant")) return null;
        return group.Kind switch
        {
            ModifierKind.Prefix or ModifierKind.Suffix when group.IsAdvanced && qualifier is null =>"ordinary",
            ModifierKind.Implicit=>"implicit",ModifierKind.Rune=>"rune",ModifierKind.Unique=>"unique",
            ModifierKind.Enchant=>"enchant",ModifierKind.Special=>"special",_=>null
        };
    }
    private static Truth Bounds(decimal? actual,decimal? min,decimal? max) =>
        min is null && max is null?Truth.True:actual is null?Truth.Unknown:
        (min.HasValue&&actual.Value<min.Value||max.HasValue&&actual.Value>max.Value)?Truth.False:Truth.True;
    private static string Clean(string s)=>Regex.Replace(s.Trim(),@"\s+"," ",RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);
    private static InvalidDataException Error(string path,string message)=>new(path+": "+message);
    private static void CheckFields(JsonElement e,string path,string[] required,string[]? optional=null)
    {
        if (e.ValueKind!=JsonValueKind.Object) throw Error(path,"expected object.");
        foreach (var property in e.EnumerateObject())
            if (!required.Contains(property.Name,StringComparer.Ordinal) && !(optional??[]).Contains(property.Name,StringComparer.Ordinal))
                throw Error(path,"unknown field "+property.Name+".");
        foreach (var key in required)
            if (!e.TryGetProperty(key,out _)) throw Error(path,"missing "+key+".");
    }
    private static JsonElement[] Array(JsonElement e,int min,int max,string path)
    {
        if (e.ValueKind!=JsonValueKind.Array || e.GetArrayLength()<min || e.GetArrayLength()>max)
            throw Error(path,$"expected {min}–{max} array entries.");
        return e.EnumerateArray().ToArray();
    }
    private static string Text(JsonElement e,int max,string path)
    {
        if (e.ValueKind!=JsonValueKind.String || e.GetString() is not string s ||
            string.IsNullOrWhiteSpace(s) || s.Length>max || s!=s.Trim() || s.Any(char.IsControl))
            throw Error(path,"invalid text.");
        return s;
    }
    private static string Id(JsonElement e,string path)
    {
        var text=Text(e,80,path);
        if (!Regex.IsMatch(text,@"\A[a-z0-9][a-z0-9.-]{0,79}\z",RegexOptions.CultureInvariant)) throw Error(path,"invalid id.");
        return text;
    }
    private static string Choice(JsonElement e,string path,IReadOnlyList<string> values)
    {
        var text=Text(e,100,path);
        if (!values.Contains(text,StringComparer.Ordinal)) throw Error(path,"unsupported value.");
        return text;
    }
    private static int? Int(JsonElement e,string key,int min,int max,string path)
    {
        if (!e.TryGetProperty(key,out var v)) return null;
        if (v.ValueKind!=JsonValueKind.Number || !v.TryGetInt32(out int n) || n<min || n>max)
            throw Error(path+"."+key,"invalid integer bound.");
        return n;
    }
    private static decimal? Number(JsonElement e,string key,string path,RuleBounds? bounds=null)
    {
        if (!e.TryGetProperty(key,out var v)) return null;
        bounds ??= RuleOperators.NumericBounds;
        if (v.ValueKind!=JsonValueKind.Number || !v.TryGetDecimal(out var n) || n<bounds.Minimum || n>bounds.Maximum)
            throw Error(path+"."+key,"invalid numeric bound.");
        return n;
    }
    private static decimal? Bound(JsonElement e,string key,RuleBounds bounds,string path) =>
        bounds.Integer ? Int(e,key,(int)bounds.Minimum,(int)bounds.Maximum,path) : Number(e,key,path,bounds);
    private static void Range(decimal? min,decimal? max,string path)
    { if (min.HasValue && max.HasValue && min.Value>max.Value) throw Error(path,"minimum exceeds maximum."); }
}
