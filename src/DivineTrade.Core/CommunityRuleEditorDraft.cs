// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DivineTrade.Core;

// A local, isolated document draft. The production compiler remains the single
// authority on valid rules. No file writes or network operations happen here.
public sealed class CommunityRuleEditorDraft
{
    private readonly JsonObject _original, _starter;
    private JsonObject _pack;
    private JsonObject _baseline;
    private static readonly JsonSerializerOptions Indented = new(JsonSerializerOptions.Default) { WriteIndented = true };

    public CommunityRuleEditorDraft(string active, string starter)
    {
        _original = Read(active);
        _starter = Read(starter);
        if ((int?)_starter["schemaVersion"] != 2) throw new InvalidDataException("Starter pack must use schema 2.");
        _pack = Copy(_original);
        _baseline = Copy(_pack);
    }

    private static JsonObject Copy(JsonObject node) => (JsonObject)node.DeepClone();
    private static JsonObject Read(string text)
    {
        HighlightRules.Parse(text);
        return JsonNode.Parse(text)!.AsObject();
    }

    public bool CanEdit => true;
    public string Title => _pack["title"]!.GetValue<string>();
    public string? GameVersion => (string?)_pack["gameVersion"];
    public bool IsDirty => !JsonNode.DeepEquals(_original, _pack);
    public JsonObject[] Rules => _pack["rules"]!.AsArray().Select(r => r!.AsObject()).ToArray();
    private Dictionary<string,RuleCreator> ReadCreators()
    {
        using var doc=JsonDocument.Parse(new JsonObject {["creators"]=_pack["creators"]?.DeepClone() ?? new JsonArray()}.ToJsonString());
        return RuleCreator.Read(doc.RootElement);
    }
    public IEnumerable<RuleCreator> Creators => ReadCreators().Values.OrderBy(c=>c.Name,StringComparer.OrdinalIgnoreCase);
    public string SaveCreator(string? current,string name,IReadOnlyDictionary<string,string> links,string? credential=null,Guid? newKey=null)
    {
        if(current==null && Creators.Any(c=>(name.Trim().Length>0 && c.Name.Equals(name.Trim(),StringComparison.OrdinalIgnoreCase)) ||
            links.Values.Any(url=>c.Links.Values.Contains(url.TrimEnd('/')))))
            throw new InvalidDataException("This creator is already listed. Select the existing profile.");
        var id=current??"local-"+(newKey??Guid.NewGuid()).ToString("N");
        var list=_pack["creators"]?.DeepClone().AsArray()??new JsonArray();
        var entry=new JsonObject {["id"]=id,["name"]=name.Trim(),["links"]=JsonSerializer.SerializeToNode(links)};
        if(!string.IsNullOrWhiteSpace(credential))entry["credential"]=credential.Trim();
        if(current==null)list.Add(entry);
        else
        {
            var prior=list.FirstOrDefault(c=>(string?)c!["id"]==id)??throw new InvalidDataException("Cannot edit a bundled creator.");
            list[list.IndexOf(prior)]=entry;
        }
        using var doc=JsonDocument.Parse(new JsonObject {["creators"]=list.DeepClone()}.ToJsonString());
        RuleCreator.Read(doc.RootElement);
        _pack["creators"]=list;
        return id;
    }
    public StrategyGuide[] Guides
    {
        get
        {
            if(_pack["strategies"] is not JsonArray list)return [];
            var profiles=ReadCreators();
            return StrategyGuide.Sorted(list.Select(g=>new StrategyGuide((string)g!["id"]!,(string)g["title"]!,
                (string)g["url"]!,g["creatorId"] is {} author?profiles[(string)author!].AuthorName:null)));
        }
    }
    public int RuleCount => _pack["rules"]!.AsArray().Count;
    public int EnabledCount => Rules.Count(r => (bool?)r["enabled"] == true);
    // Tri-state reflects the rule flags, not any current item's matches.
    public bool? AllEnabled => !CanEdit || RuleCount == 0 || EnabledCount == 0 ? false :
        EnabledCount == RuleCount ? true : null;

    public void SetAllEnabled(bool enabled)
    {
        if (!CanEdit) throw new InvalidOperationException("Use a schema 2 pack.");
        foreach (var rule in Rules) rule["enabled"] = enabled;
    }

    // Compact read-only projection of a condition. Empty/invalid draft values
    // are kept visible; the runtime compiler still decides validity on Save.
    public static string DescribeCondition(JsonObject node, TradeStatCatalog? catalog=null)
    {
        string Text(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var text) ? text : n?.ToString() ?? "";
        string Range(JsonObject p, string min, string max, string prefix = "")
        {
            var a = Text(p[min]); var b = Text(p[max]);
            if (a.Length == 0 && b.Length == 0) return "";
            if (prefix == "T")
                return a.Length == 0 ? "T1–T" + b : b.Length == 0 ? "Tier ≥ " + a : "T" + a + "–T" + b;
            return a.Length == 0 ? "≤ " + b : b.Length == 0 ? "≥ " + a : a + "–" + b;
        }
        var definition=RuleOperators.Of(node);
        var op=definition.Key;
        if (definition.Shape==RuleShape.Conditions)
            return (op == "all" ? "All" : "Any") + " of " + node[op]!.AsArray().Count + " below";
        if (definition.Shape==RuleShape.StatGroup)
            return RuleOperators.ChildArray(node)!.Count+" stat filters";
        if (definition.Shape==RuleShape.Negation) return "Exclude the condition below";
        if(definition.Shape==RuleShape.IntegerBounds)
        {
            var range=Range(node[op]!.AsObject(),"min","max");
            return op=="itemLevel" ? (range.Length==0?"Set a level range":range) :
                (definition.Label+" "+range).TrimEnd();
        }
        if (definition.Shape==RuleShape.TradeStat)
        {
            var stat=node[op]!.AsObject();
            return string.Join(" · ", new[] { TradeStatCatalog.DisplayTextForId(catalog,Text(stat["id"])),
                Range(stat,"min","max"), Range(stat,"minTier","maxTier","T"),
                Text(stat["kind"]), Text(stat["source"]) }.Where(t=>t.Length>0));
        }
        var values = node[op]!.AsArray().Select(Text).Where(x => x.Length != 0);
        var summary = string.Join(", ",values);
        return summary.Length > 0 ? summary : "Choose value(s)";
    }

    private static string Id(JsonObject rule) => rule["id"]!.GetValue<string>();
    private static JsonObject? Find(JsonObject pack, string id) => pack["rules"]!.AsArray()
        .Select(r => r!.AsObject()).FirstOrDefault(r => Id(r) == id);

    public void Import(string json)
    {
        var next = Read(json); // validate first; invalid imports leave the draft alone
        _pack = next;
        _baseline = Copy(next);
    }

    public void ResetAll()
    {
        _pack = Copy(_starter);
        _baseline = Copy(_starter);
    }

    public int UniqueRuleCount => Rules.Count(r => (string?)r["category"] == "unique-roll");
    public bool HasDefault(string id) => CanEdit && Find(_starter, id) is not null;
    public void ResetRule(string id)
    {
        if (!CanEdit) throw new InvalidOperationException("Use a schema 2 pack.");
        var replacement = Find(_starter, id) ?? throw new InvalidDataException("This rule has no bundled default.");
        var current = Find(_pack, id) ?? throw new InvalidDataException("Rule not found.");
        // Preserve the imported pack's source catalogue. Never replace a
        // conflicting source ID, which could change unrelated rules' evidence.
        var copied = Copy(replacement);
        var sources = _pack["sources"]!.AsArray();
        var additions = new List<JsonObject>();
        foreach (var e in copied["evidence"]!.AsArray())
        {
            var key = e!.GetValue<string>();
            var source = _starter["sources"]!.AsArray().Select(x => x!.AsObject()).Single(x => Id(x) == key);
            var existing = sources.Select(x => x!.AsObject()).FirstOrDefault(x => Id(x) == key);
            if (existing is not null && !JsonNode.DeepEquals(existing, source))
                throw new InvalidDataException("Conflicting source '" + key + "'. Reset the entire pack instead.");
            if (existing is null) additions.Add(Copy(source));
        }
        foreach (var source in additions) sources.Add(source);
        var rules = _pack["rules"]!.AsArray();
        rules[rules.IndexOf(current)] = copied;
        // A reset is the shipped rule, not a local modification of it.
        if (CanEdit && (int?)_baseline["schemaVersion"] == 2)
        {
            var baseline = Find(_baseline, id);
            var list = _baseline["rules"]!.AsArray();
            if (baseline is null) list.Add(Copy(copied)); else list[list.IndexOf(baseline)] = Copy(copied);
        }
    }

    public Guid? ContributorKey { get; set; }

    public string AddRule(string? currentLeague=null)
    {
        if (!CanEdit) throw new InvalidOperationException("Use a schema 2 pack.");
        if (RuleCount >= 500) throw new InvalidDataException("Maximum 500 rules.");
        string id = "personal-" + Guid.NewGuid().ToString("N");
        var rule=new JsonObject
        {
            ["id"] = id, ["createdAt"]=DateTimeOffset.UtcNow.ToString("O"), ["title"] = "New rule", ["category"] = "crafting-base",
            ["enabled"] = false, ["playSound"] = false, ["reviewStatus"] = "personal", ["reason"] = "Review this item before crafting.",
            ["evidence"] = new JsonArray(), ["reviewNotes"] = "Personal rule.",
            ["when"] = new JsonObject { ["all"] = new JsonArray(new JsonObject { ["rarity"] = new JsonArray(JsonValue.Create("Magic")) }) }
        };
        // A new local draft has no claimed contributor. An optional
        // attribution must be chosen explicitly; a local nickname is not identity.
        if(!string.IsNullOrWhiteSpace(currentLeague))
            rule["validity"]=new JsonObject {["league"]=currentLeague.Trim()};
        _pack["rules"]!.AsArray().Add(rule);
        return id;
    }

    public void RemoveRule(string id)
    {
        if (!CanEdit) throw new InvalidOperationException("Use a schema 2 pack.");
        var rule = Find(_pack, id) ?? throw new InvalidDataException("Rule not found.");
        // Only bundled IDs can return when the store merges new defaults.
        if (HasDefault(id))
            (_pack["deletedRuleIds"] ??= new JsonArray()).AsArray().Add(id);
        _pack["rules"]!.AsArray().Remove(rule);
    }

    public StrategyGuide[] LinkedGuides(string ruleId)
    {
        var ids=GuideIds(Find(_pack,ruleId)??throw new InvalidDataException("Select a rule."));
        return Guides.Where(g=>ids.Contains(g.Id)).ToArray();
    }

    public void SetGuideLinked(string ruleId,string guideId,bool linked)
    {
        var rule=Find(_pack,ruleId)??throw new InvalidDataException("Select a rule.");
        if(!Guides.Any(g=>g.Id==guideId))throw new InvalidDataException("Unknown guide.");
        var ids=GuideIds(rule);
        if(linked)
        {
            if(ids.Contains(guideId))return;
            if(ids.Count>=16)throw new InvalidDataException("Select up to 16 guides.");
            ids.Add(guideId);
        }
        else if(!ids.Remove(guideId))return;
        rule.Remove("strategyId");
        if(ids.Count==0)rule.Remove("strategyIds");
        else rule["strategyIds"]=JsonSerializer.SerializeToNode(ids.Order(StringComparer.Ordinal));
    }

    public void AddGuide(string ruleId,string title,string url,string creatorId)
    {
        var next=Copy(_pack);
        var rule=Find(next,ruleId)??throw new InvalidDataException("Select a rule.");
        var ids=GuideIds(rule);
        if(ids.Count>=16)throw new InvalidDataException("Select up to 16 guides.");
        var guides=(next["strategies"]??=new JsonArray()).AsArray();
        if(guides.Any(g=>(string?)g!["url"]==url.Trim()))throw new InvalidDataException("This guide already exists. Select it from Guides.");
        var guideId="guide-"+Guid.NewGuid().ToString("N");
        var guide=new JsonObject {["id"]=guideId,["title"]=title.Trim(),["url"]=url.Trim()};
        if(creatorId.Length>0)guide["creatorId"]=creatorId;
        guides.Add(guide);
        ids.Add(guideId);
        rule.Remove("strategyId");
        rule["strategyIds"]=JsonSerializer.SerializeToNode(ids.Order(StringComparer.Ordinal));
        var candidate=new CommunityRuleEditorDraft(_starter.ToJsonString(),_starter.ToJsonString()){_pack=next,_baseline=_baseline};
        candidate.ValidatedText();
        _pack=next;
    }

    public string ShareRule(string id)
    {
        var source=Read(ValidatedText());
        var rule=Copy(Find(source,id)??throw new InvalidDataException("Select a rule."));
        var ids=GuideIds(rule);
        var evidence=rule["evidence"]!.AsArray().Select(x=>(string?)x).ToHashSet();
        source.Remove("deletedRuleIds");
        source["rules"]=new JsonArray(rule);
        source["packId"]="shared-rule";
        source["title"]="Shared rule";
        source["description"]="Single community rule for review";
        foreach(var key in new[]{"strategies","sources"})
        {
            if(source[key] is not JsonArray list)continue;
            for(int i=list.Count-1;i>=0;i--)
                if(key=="strategies"?!ids.Contains((string)list[i]!["id"]!):!evidence.Contains((string?)list[i]!["id"]))
                    list.RemoveAt(i);
        }
        // ExportText also prunes unreferenced local profiles.
        return new CommunityRuleEditorDraft(source.ToJsonString(),_starter.ToJsonString()).ExportText();
    }

    private static HashSet<string> GuideIds(JsonObject rule)
    {
        var ids=new HashSet<string>();
        if(rule["strategyId"] is {} single)ids.Add((string)single!);
        if(rule["strategyIds"] is JsonArray many)foreach(var entry in many)ids.Add((string)entry!);
        return ids;
    }

    public string AddSharedRule(string text)
    {
        var incoming=Read(text);
        if(!CanEdit || (int?)incoming["schemaVersion"]!=2 || (string?)incoming["gameVersion"]!=GameVersion ||
            incoming["rules"]!.AsArray().Count!=1 || (string?)incoming["packId"]!="shared-rule")
            throw new InvalidDataException("Expected a single shared rule for this game version.");
        var clean=Read(new CommunityRuleEditorDraft(text,_starter.ToJsonString()).ShareRule((string)incoming["rules"]![0]!["id"]!));
        var pack=Copy(_pack);
        foreach(var key in new[]{"sources","strategies","creators"})
        {
            if(clean[key] is not JsonArray rows)continue;
            var target=(pack[key]??=new JsonArray()).AsArray();
            foreach(var entry in rows)
            {
                var old=target.FirstOrDefault(x=>(string?)x!["id"]==(string?)entry!["id"]);
                if(old==null)target.Add(entry!.DeepClone());
                else if(!JsonNode.DeepEquals(old,entry))throw new InvalidDataException("Conflicting "+key+" ID. Existing entries kept.");
            }
        }
        var rule=Copy(clean["rules"]![0]!.AsObject());
        var id=Id(rule);
        if(Find(pack,id)!=null || pack["deletedRuleIds"] is JsonArray removed && removed.Any(node=>(string?)node==id))rule["id"]=id="personal-"+Guid.NewGuid().ToString("N");
        rule["enabled"]=false;
        rule["reviewStatus"]="personal";
        rule["playSound"]=false;
        pack["rules"]!.AsArray().Add(rule);
        HighlightRules.Parse(pack.ToJsonString(Indented));
        _pack=pack;
        return id;
    }

    public string ExportText()
    {
        var pack=Read(ValidatedText());
        if(pack["creators"] is JsonArray profiles)
        {
            var used=Rules.Select(r=>(string?)r["creatorId"]).ToHashSet();
            if(pack["strategies"] is JsonArray guides)
                foreach(var guide in guides)used.Add((string?)guide?["creatorId"]);
            for(int i=profiles.Count-1;i>=0;i--)
                if(!used.Contains((string?)profiles[i]!["id"]))profiles.RemoveAt(i);
            if(profiles.Count==0)pack.Remove("creators");
        }
        return pack.ToJsonString(Indented);
    }
    // Imported canonical rules may omit credit. Require it once that rule is edited.
    public string? EditorError()
    {
        if(!CanEdit)return null;
        var originals=(int?)_original["schemaVersion"]==2
            ?_original["rules"]!.AsArray().OfType<JsonObject>().ToDictionary(Id)
            :new Dictionary<string,JsonObject>();
        foreach(var rule in Rules)
        {
            if(originals.TryGetValue(Id(rule),out var previous) && JsonNode.DeepEquals(previous,rule))continue;
            var title=((string?)rule["title"])?.Trim();
            if(string.IsNullOrEmpty(title))return "Untitled rule · Enter a rule name.";
            if(title!=(string?)rule["title"])return title+" · Remove spaces around the name.";
            if(string.IsNullOrWhiteSpace((string?)rule["reason"]))return title+" · Add an explanation.";
            if(RuleText.LengthError((string)rule["reason"]!, (string?)rule["category"]??"") is {} problem)
                return title+" · "+problem;
            if(rule["when"] is not JsonObject when || when["all"] is JsonArray {Count:0})
                return title+" · Add at least one match condition.";
            try
            {
                CommunityRulePack.ValidateCondition(JsonSerializer.SerializeToElement(when));
                // No validity object represents the explicit Always option.
                LeagueWindow.Read(JsonSerializer.SerializeToElement(rule));
            }
            catch(InvalidDataException ex){return title+" · "+ex.Message;}
        }
        return null;
    }

    public string TestSnapshot(string id)
    {
        var rule=Find(_pack,id) ?? throw new InvalidDataException("Rule not found.");
        var copy=Copy(_pack);
        var test=Copy(rule);
        if(string.IsNullOrWhiteSpace((string?)test["reason"]))test["reason"]="Preview";
        test["reviewStatus"]="personal";
        test["enabled"]=true;
        copy["rules"]=new JsonArray(test);
        return copy.ToJsonString();
    }

    public string ValidatedText()
    {
        var copy = Copy(_pack);
        if (CanEdit)
        {
            foreach (var node in copy["rules"]!.AsArray())
            {
                var rule = node!.AsObject();
                // Normalize user-entered explanation whitespace before validating/saving.
                // Preserve the actual text while removing accidental edge whitespace.
                if (rule["reason"] is JsonValue reasonValue && reasonValue.TryGetValue<string>(out var reason))
                    rule["reason"] = reason.Trim();
                var baseline = Find(_baseline, Id(rule));
                // Sound is a local notification preference, not a change to reviewed matching criteria.
                var comparison=Copy(rule);
                comparison.Remove("playSound");
                comparison.Remove("playAnimation");
                comparison.Remove("creatorId");
                var original=baseline is null ? null : Copy(baseline);
                original?.Remove("playSound");
                original?.Remove("playAnimation");
                original?.Remove("creatorId");
                if (!JsonNode.DeepEquals(comparison, original))
                {
                    // Once the user changes reviewed content (including
                    // enabling a candidate), it is a personal rule, not a
                    // claim that its changed thresholds have been reviewed.
                    rule["reviewStatus"] = "personal";
                }
            }
        }
        var text = copy.ToJsonString(Indented);
        HighlightRules.Parse(text);
        return text;
    }

    public static JsonObject NewStatGroup(string op)
    {
        var definition=RuleOperators.Get(op);
        if(definition.Shape!=RuleShape.StatGroup) throw new ArgumentException("Expected a stat group.",nameof(op));
        var group=new JsonObject { ["filters"]=new JsonArray(NewCondition("tradeStat")) };
        if(definition.Bounds is not null)group["min"]=1;
        if(definition.Weighted)group["filters"]![0]!["weight"]=1;
        return new JsonObject { [op]=group };
    }

    public static JsonObject NewCondition(string op)
    {
        var definition=RuleOperators.Get(op);
        return definition.Shape switch
        {
            RuleShape.Conditions => new() { [op] = new JsonArray(NewCondition("tradeStat")) },
            RuleShape.StatGroup => NewStatGroup(op),
            RuleShape.Negation => new() { [op] = NewCondition("state") },
            RuleShape.Selectors => new() { [op] = new JsonArray(JsonValue.Create(definition.DefaultSelector)) },
            RuleShape.IntegerBounds => new() { [op] = new JsonObject { ["min"] = 1 } },
            RuleShape.TradeStat => new() { [op] = new JsonObject { ["id"] = "" } },
            _ => throw new ArgumentException("Unsupported condition type.", nameof(op))
        };
    }

    // Converting an imported group preserves its filter order and thresholds,
    // but weights belong only to weighted groups and group bounds are new defaults.
    public static JsonObject ChangeStatGroup(JsonObject node,string next)
    {
        if(!TradeGroupEditor.IsGroup(node))
            throw new ArgumentException("Expected a stat group.",nameof(node));
        var target=RuleOperators.Get(next);
        if(!target.GroupPicker) throw new ArgumentException("Unsupported group type.",nameof(next));
        var filters=RuleOperators.ChildArray(node)!.DeepClone().AsArray();
        foreach(var filter in filters)
        {
            if(target.Weighted)filter!["weight"]=1;
            else filter!.AsObject().Remove("weight");
        }
        var replacement=NewCondition(next);
        if(target.Shape==RuleShape.Conditions)replacement[next]=filters;
        else replacement[next]!["filters"]=filters;
        return replacement;
    }

    // A negated list excludes each state independently. A positive list is an OR
    // and must stay in the expression editor.
    public static void SetTradeFlag(JsonArray conditions, JsonObject? current, string key, string option)
    {
        var flag=RuleTradeConverter.State(key,"true") ?? throw new ArgumentException(nameof(key));
        var state=(flag["not"]??flag)["state"]![0]!.GetValue<string>();
        var next=option=="any"?null:RuleTradeConverter.State(key,option) ?? throw new ArgumentException(nameof(option));
        if(current!=null)
        {
            var states=(current["not"]??current)["state"]!.AsArray();
            var value=states.Single(v=>v!.GetValue<string>()==state);
            if(states.Count==1)
            {
                if(next==null)conditions.Remove(current);
                else conditions[conditions.IndexOf(current)]=next;
                return;
            }
            if(current["not"]==null)throw new InvalidOperationException("Keep alternatives grouped.");
            if(next?["not"]!=null)return;
            if(next!=null && conditions.Count>=RuleOperators.MaxChildren)throw new InvalidDataException("This group is full.");
            states.Remove(value);
        }
        if(next==null)return;
        if(conditions.Count>=RuleOperators.MaxChildren)throw new InvalidDataException("This group is full.");
        conditions.Add(next);
    }

    // Invalid intermediate input is retained as a string, so navigating away
    // cannot silently drop a bound. The existing compiler rejects it on Save.
    public static void SetBound(JsonObject bounds, string key, string text, bool integer)
    {
        text = text.Trim();
        if (text.Length == 0) { bounds.Remove(key); return; }
        if (integer && int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var i))
            bounds[key] = i;
        else if (!integer && decimal.TryParse(text.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var d)) bounds[key] = d;
        else bounds[key] = text;
    }
}
