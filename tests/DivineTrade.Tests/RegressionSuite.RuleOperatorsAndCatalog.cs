// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void RuleOperatorsAndCatalog()
    {
        Test("Stat picker separates cold resistance sources and Sanctum stats by official ID",()=>{
            var catalog=testTradeCatalog;
            bool Include(string id)=>StatCapabilities.For(id,catalog,GameCatalogs.Default.Pseudo).Local;
            const string order="Pseudo,Explicit,Implicit,Fractured,Crafted,Enchant,Augment,Desecrated";
            foreach(var query in new[]{"","cold resistance","~resistance cold"})
            {
                var groups=catalog.EditorGroups(query,Include).ToArray();
                Equal(query==""?order+",Sanctum":order,string.Join(",",groups.Select(g=>g.Key)));
                foreach(var group in groups)
                {
                    Equal(true,group.All(stat=>Include(stat.Id) && catalog.EditorGroup(stat.Id)==group.Key));
                    Equal(false,catalog.EditorText(group.First().Id).EndsWith(" ["+group.Key+"]"));
                }
            }
            Equal("Augment",catalog.EditorGroup("rune.stat_4220027924"));
            Equal(catalog.EditorText("explicit.stat_4220027924"),catalog.EditorText("implicit.stat_4220027924"));
        });
        Test("Staff alternatives display as COUNT without changing the saved rule or trade branches",()=>{
            var pack=JsonNode.Parse(CommunityPackText())!;
            var rule=pack["rules"]!.AsArray().Single(r=>r!["title"]!.GetValue<string>().StartsWith("Rare staff ·"))!;
            var when=rule["when"]!;
            var root=when["all"]!.AsArray();
            var initial=when.ToJsonString();
            var editor=new TradeGroupEditor(root);
            Equal("all,count,count",string.Join(",",editor.Groups.Select(g=>TradeGroupEditor.DisplayType(g).Key)));
            var alternatives=editor.Groups[1];
            editor.SetGroupBound(alternatives,"min","1");
            Equal(initial,when.ToJsonString());
            Equal(3,RuleTradeSearch.Create(JsonSerializer.SerializeToElement(when),testTradeCatalog,"Standard","securable").Length);
            var filters=editor.Filters(alternatives);
            foreach(var filter in filters.Skip(1))editor.RemoveFilter(alternatives,filter);
            Equal(1,editor.Filters(alternatives).Length);
            Equal(1,RuleTradeSearch.Create(JsonSerializer.SerializeToElement(when),testTradeCatalog,"Standard","securable").Length);
            Equal(6,editor.Filters(editor.Groups[2]).Length);
        });
        Test("Stat-only ORs support edits while mixed item alternatives stay intact",()=>{
            var root=JsonNode.Parse("""[{"any":[{"any":[{"tradeStat":{"id":"a","min":7}}]},{"tradeStat":{"id":"b"}}]},{"any":[{"itemLevel":{"min":80}},{"tradeStat":{"id":"c"}}]}]""")!.AsArray();
            var editor=new TradeGroupEditor(root);
            Equal(1,editor.Groups.Count);
            var group=editor.Groups[0];
            var first=editor.Filters(group)[0];
            editor.SetGroupBound(group,"min","2");
            Equal(2,(int)group["count"]!["min"]!);
            Equal(true,editor.Filters(group)[0]==first);
            Equal(7,(int)first["tradeStat"]!["min"]!);
            Equal(false,TradeGroupEditor.IsGroup(root[1]!.AsObject()));
        });
        Test("First X clears direct stats only, later X removes the group",()=>{
            var root=JsonNode.Parse("""[{"rarity":["Rare"]},{"tradeStat":{"id":"a"}},{"tradeStat":{"id":"b"}},{"count":{"min":1,"filters":[{"tradeStat":{"id":"c"}}]}}]""")!.AsArray();
            var editor=new TradeGroupEditor(root);
            var first=editor.Groups[0];
            var other=editor.Groups[1];
            var saved=other.ToJsonString();
            editor.ClearFirstGroup();
            editor.ClearFirstGroup();
            Equal(2,editor.Groups.Count);
            Equal(true,editor.Groups[0]==first);
            Equal(0,editor.Filters(first).Length);
            Equal(2,root.Count);
            Equal("Rare",(string?)root[0]!["rarity"]![0]);
            Equal(saved,root[1]!.ToJsonString());
            editor.RemoveGroup(other);
            Equal(1,root.Count);
            Equal(1,editor.Groups.Count);
            editor.AddFilter(first,"d");
            Equal(1,editor.Filters(first).Length);
        });
        Test("Clear preserves first group type and limits when refilled",()=>{
            var root=JsonNode.Parse("""[{"weightedSum":{"min":7,"max":20,"filters":[{"tradeStat":{"id":"a"},"weight":2}]}},{"none":{"filters":[{"tradeStat":{"id":"b"}}]}}]""")!.AsArray();
            var editor=new TradeGroupEditor(root);
            var first=editor.Groups[0];
            editor.ClearFirstGroup();
            Equal(1,root.Count);
            editor.AddFilter(first,"c");
            Equal(7,(int)root[0]!["weightedSum"]!["min"]!);
            Equal(20,(int)root[0]!["weightedSum"]!["max"]!);
            Equal(1,(int)editor.Filters(first)[0]["weight"]!);
            Equal(true,root[1]!["none"]!=null);
        });
        Test("Trade groups keep item conditions separate and protect the first group",()=>{
            var root=JsonNode.Parse("""[{"rarity":["Rare"]},{"tradeStat":{"id":"a","min":8}},{"itemLevel":{"min":80}},{"tradeStat":{"id":"b"}}]""")!.AsArray();
            var original=root.ToJsonString();
            var editor=new TradeGroupEditor(root);
            Equal(original,root.ToJsonString());
            Throws<InvalidOperationException>(()=>editor.RemoveGroup(editor.Groups[0]));
            editor.ChangeType(editor.Groups[0],"weightedSum");
            var first=editor.Groups[0];
            Equal(2,editor.Filters(first).Length);
            Equal(1,(int)editor.Filters(first)[0]["weight"]!);
            Equal(8,(int)editor.Filters(first)[0]["tradeStat"]!["min"]!);
            Equal("Rare",(string?)root[0]!["rarity"]![0]);
            Equal(80,(int)root[2]!["itemLevel"]!["min"]!);
            editor.ChangeType(first,"all");
            Equal(false,editor.Filters(editor.Groups[0])[0].ContainsKey("weight"));
        });
        Test("Trade groups attach on selection, detach on last deletion and retain order",()=>{
            var root=new JsonArray();
            var editor=new TradeGroupEditor(root);
            editor.AddGroup("all");
            editor.AddGroup("count");
            Equal(0,root.Count);
            var count=editor.Groups[2];
            editor.AddFilter(count,"b");
            editor.AddFilter(editor.Groups[1],"a");
            Equal(true,root[1]==count);
            editor.RemoveFilter(count,editor.Filters(count).Single());
            Equal(1,root.Count);
            editor.ChangeType(count,"if");
            editor.AddFilter(editor.Groups[2],"c");
            Equal(true,root[1]!["if"]!=null);
            editor.RemoveGroup(editor.Groups[2]);
            editor.RemoveGroup(editor.Groups[1]);
            Equal(0,root.Count);
            Equal(1,editor.Groups.Count);
        });
        // P1: the external schema remains data-only, while C# owns executable semantics.
        Test("P1: operator registry and published schema agree on all shapes, choices and bounds",()=>{
            using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"data","community-rules.schema.json")));
            var defs=doc.RootElement.GetProperty("$defs");
            var schemaOps=defs.GetProperty("condition").GetProperty("oneOf").EnumerateArray()
                .Select(x=>x.GetProperty("properties").EnumerateObject().Single()).ToDictionary(p=>p.Name,p=>p.Value);
            var limits=doc.RootElement.GetProperty("x-divineTrade");
            Equal(RuleOperators.MaxDepth,limits.GetProperty("maxConditionDepth").GetInt32());
            Equal(RuleOperators.MaxNodes,limits.GetProperty("maxConditionNodes").GetInt32());
            Equal(RuleOperators.All.Count,schemaOps.Count);
            void Collection(JsonElement array)
            {
                Equal(1,array.GetProperty("minItems").GetInt32());
                Equal(RuleOperators.MaxChildren,array.GetProperty("maxItems").GetInt32());
            }
            void Bounds(JsonElement fields,string key,RuleBounds bounds)
            {
                var field=fields.GetProperty(key);
                Equal(bounds.Integer?"integer":"number",field.GetProperty("type").GetString());
                Equal(bounds.Minimum,field.GetProperty("minimum").GetDecimal());
                Equal(bounds.Maximum,field.GetProperty("maximum").GetDecimal());
            }
            void Choices(IReadOnlyList<string> runtime,JsonElement json)=>
                Equal(string.Join("|",runtime),string.Join("|",json.GetProperty("enum").EnumerateArray().Select(x=>x.GetString())));
            foreach(var op in RuleOperators.All)
            {
                var node=schemaOps[op.Key];
                switch(op.Shape)
                {
                    case RuleShape.Conditions:
                        Collection(node);
                        Equal("#/$defs/condition",node.GetProperty("items").GetProperty("$ref").GetString());break;
                    case RuleShape.Negation:
                        Equal("#/$defs/condition",node.GetProperty("$ref").GetString());break;
                    case RuleShape.Selectors:
                        Collection(node);
                        var items=node.GetProperty("items");
                        if(op.Choices.Count>0)Choices(op.Choices,items);
                        else Equal(RuleOperators.MaxSelectorLength,items.GetProperty("maxLength").GetInt32());
                        break;
                    case RuleShape.IntegerBounds:
                    case RuleShape.StatGroup:
                        var props=node.GetProperty("properties");
                        if(op.Shape==RuleShape.StatGroup)
                        {
                            var filters=props.GetProperty("filters");Collection(filters);
                            Equal(op.Weighted?"#/$defs/weightedFilter":"#/$defs/statFilter",filters.GetProperty("items").GetProperty("$ref").GetString());
                        }
                        if(op.Bounds is {} bounds) { Bounds(props,"min",bounds); Bounds(props,"max",bounds); }
                        else Equal(false,props.TryGetProperty("min",out _));
                        break;
                    case RuleShape.TradeStat:
                        Equal("#/$defs/tradeStat",node.GetProperty("$ref").GetString());
                        foreach(var group in new[]{"statFilter","weightedFilter"})
                            Equal("#/$defs/tradeStat",defs.GetProperty(group).GetProperty("properties").GetProperty("tradeStat").GetProperty("$ref").GetString());
                        var stat=defs.GetProperty("tradeStat").GetProperty("properties");
                        Bounds(stat,"min",op.Bounds!);Bounds(stat,"max",op.Bounds!);
                        Bounds(stat,"minTier",RuleOperators.TierBounds);Bounds(stat,"maxTier",RuleOperators.TierBounds);
                        Choices(RuleOperators.AffixKinds,stat.GetProperty("kind"));
                        Choices(RuleOperators.StatSources,stat.GetProperty("source"));
                        Bounds(defs.GetProperty("weightedFilter").GetProperty("properties"),"weight",RuleOperators.NumericBounds);
                        break;
                }
            }
        });
        Test("P1: every editor operator produces the runtime shape",()=>{
            foreach(var definition in RuleOperators.All)
            {
                var draft=CommunityRuleEditorDraft.NewCondition(definition.Key);
                Equal(definition,RuleOperators.Of(draft));
                foreach(var n in RuleOperators.Descendants(draft))
                {
                    var op=RuleOperators.Of(n);
                    if(op.Shape==RuleShape.TradeStat)n["tradeStat"]!["id"]="explicit.stat_2267564181";
                    if(op.Shape==RuleShape.Selectors && op.DefaultSelector=="")n[op.Key]![0]="Example";
                }
                _=CommunityRuleEditorDraft.DescribeCondition(draft,testTradeCatalog);
                _=ParseRules(P1Pack(draft));
            }
        });
        Test("P1: weighted group conversion preserves canonical stat and bounds",()=>{
            var weighted=JsonNode.Parse("""{"weightedSum":{"min":100,"filters":[{"tradeStat":{"id":"explicit.stat_2267564181","max":-4},"weight":5}]}}""")!.AsObject();
            var child=RuleOperators.ChildArray(weighted)![0]!.AsObject();
            Equal(true,RuleOperators.ParentStatGroup(child)!.Weighted);
            Equal(2,RuleOperators.Height(weighted));
            var countGroup=CommunityRuleEditorDraft.ChangeStatGroup(weighted,"count");
            var converted=RuleOperators.ChildArray(countGroup)![0]!.AsObject();
            Equal("explicit.stat_2267564181",(string?)converted["tradeStat"]!["id"]);
            Equal(-4,(int)converted["tradeStat"]!["max"]!);
            Equal(false,converted.ContainsKey("weight"));
            Equal(1,(int)countGroup["count"]!["min"]!);
            var reweighted=CommunityRuleEditorDraft.ChangeStatGroup(countGroup,"weightedSum");
            Equal(1,(int)RuleOperators.ChildArray(reweighted)![0]!["weight"]!);
            var conjunction=CommunityRuleEditorDraft.ChangeStatGroup(weighted,"all");
            Equal(1,RuleOperators.ChildArray(conjunction)!.Count);
            Equal(null,RuleOperators.ParentStatGroup(RuleOperators.ChildArray(conjunction)![0]!.AsObject()));
            foreach(var n in new[]{countGroup,reweighted,conjunction})_=ParseRules(P1Pack(n));
            Equal(5,(int)child["weight"]!); // original untouched
        });
        Test("P1: positive condition names skip negations and none but include optional and weighted filters",()=>{
            var tree=JsonNode.Parse("""{"all":[{"none":{"filters":[{"tradeStat":{"id":"explicit.stat_1"}}]}},{"not":{"state":["Corrupted"]}},{"if":{"filters":[{"tradeStat":{"id":"explicit.stat_2"}}]}},{"weightedSum":{"min":1,"filters":[{"tradeStat":{"id":"explicit.stat_3"},"weight":2}]}}]}""")!.AsObject();
            var ids=RuleOperators.Descendants(tree,true).Where(n=>n.ContainsKey("tradeStat")).Select(n=>(string?)n["tradeStat"]!["id"]);
            Equal("explicit.stat_2,explicit.stat_3",string.Join(",",ids));
        });
        Test("P1: depth limit is identical for editor, pack validator and trade preview",()=>{
            JsonObject Wrap(JsonObject condition)=>new(){["all"]=new JsonArray(condition)};
            JsonObject tree=new(){["itemLevel"]=new JsonObject{["min"]=1}};
            while(RuleOperators.Height(tree)<RuleOperators.MaxDepth)tree=Wrap(tree);
            var valid=tree.DeepClone().AsObject();
            var editor=new CommunityRuleEditorDraft(CommunityPackText(),CommunityPackText());
            var first=editor.Rules.First();
            first["when"]=valid.DeepClone();
            Equal<string?>(null,editor.EditorError());
            _=ParseRules(P1Pack(valid));
            _=RuleTradeSearch.Create(JsonSerializer.SerializeToElement(valid),testTradeCatalog,"Standard","securable");
            // A negation adds one JSON level so the invalid condition reaches the
            // compiler before the independent JSON reader depth guard.
            var invalid=new JsonObject { ["not"]=tree };
            first["when"]=invalid.DeepClone();
            Equal(true,editor.EditorError()!.Contains("depth"));
            Throws<InvalidDataException>(()=>ParseRules(P1Pack(invalid)));
            Throws<InvalidDataException>(()=>RuleTradeSearch.Create(JsonSerializer.SerializeToElement(invalid),testTradeCatalog,"Standard","securable"));
        });
        Test("P1: group and node limits are enforced at the exact boundary",()=>{
            JsonObject Group(int n)=>new(){["all"]=new JsonArray(Enumerable.Range(1,n)
                .Select(i=>(JsonNode)new JsonObject{["itemLevel"]=new JsonObject{["min"]=i}}).ToArray())};
            _=ParseRules(P1Pack(Group(RuleOperators.MaxChildren)));
            Throws<InvalidDataException>(()=>ParseRules(P1Pack(Group(RuleOperators.MaxChildren+1))));
            var root=new JsonObject{["all"]=new JsonArray(Group(16),Group(16),Group(16),Group(11))};
            Equal(RuleOperators.MaxNodes,RuleOperators.Descendants(root).Count());
            _=ParseRules(P1Pack(root));
            RuleOperators.ChildArray(root)!.Add(new JsonObject{["itemLevel"]=new JsonObject{["min"]=100}});
            Throws<InvalidDataException>(()=>ParseRules(P1Pack(root)));
        });
        Test("P1: catalog snapshot shares parser, calculator, canonical IDs and pseudo data",()=>{
            var game=GameCatalogs.Default;
            Equal(true,ReferenceEquals(game.Parser,game.Parser));
            Equal(true,ReferenceEquals(game.Calculator,game.Calculator));
            Equal(true,ReferenceEquals(game.Trade,game.Trade));
            Equal(true,ReferenceEquals(game.Pseudo,game.Pseudo));
            Equal(true,game.BundledUniqueNames.Count>=400);
            Equal(true,game.TradeStatus.Contains("(file)"));
            Equal(true,game.Parser.TryParse(Fixture("celestial-invocation.txt"),out var item));
            var one=game.Analyze(item!);
            var two=game.Analyze(item!);
            Equal(true,ReferenceEquals(game.Trade,one.Catalog)&&ReferenceEquals(one.Catalog,two.Catalog));
            Equal(true,ReferenceEquals(game.Pseudo,one.Calculator)&&ReferenceEquals(one.Calculator,two.Calculator));
            Equal(string.Join(",",ParseRules(CommunityPackText()).Evaluate(one).Matches.Select(m=>m.Id)),
                  string.Join(",",ParseRules(CommunityPackText()).Evaluate(two).Matches.Select(m=>m.Id)));
        });
        Test("P1: missing and corrupt data use the same embedded catalog and safe optional fallback",()=>{
            var directory=Path.Combine(Path.GetTempPath(),"dt-catalog-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var file=Path.Combine(directory,"trade-stats.en.json");
                var missing=new GameCatalogs(directory);
                Equal(testTradeCatalog.Count,missing.Trade!.Count);
                Equal(true,missing.TradeStatus.Contains("embedded fallback"));
                Equal(null,missing.Pseudo);
                Equal(true,missing.PseudoWarning!=null);
                Equal(true,ReferenceEquals(CommunityBaseCatalog.Empty,missing.Bases));
                Equal(0,missing.BundledUniqueNames.Count);
                File.WriteAllText(file,"{}");
                File.WriteAllText(Path.Combine(directory,"community-bases.en.json"),"{}");
                File.WriteAllText(Path.Combine(directory,"pseudo-stats.en.json"),"{}");
                File.WriteAllText(Path.Combine(directory,"unique-names.en.json"),"{}");
                File.Copy(Path.Combine(AppContext.BaseDirectory,"data","clipboard.en.json"),Path.Combine(directory,"clipboard.en.json"));
                var corrupt=new GameCatalogs(directory);
                Equal(testTradeCatalog.Count,corrupt.Trade!.Count);
                Equal(true,corrupt.TradeStatus.Contains("embedded fallback"));
                Equal(null,corrupt.Pseudo);
                Equal(true,corrupt.BaseWarning!=null && corrupt.UniqueWarning!=null && corrupt.PseudoWarning!=null);
                var text="Item Class: Daggers\nRarity: Magic\nConqueror's Plate Piercer of Fame\n--------\n{ Prefix Modifier \"Conqueror's\" (Tier: 3) }\n61% increased Physical Damage\n+141 to Accuracy Rating\n{ Suffix Modifier \"of Fame\" (Tier: 3) }\n21% increased Attack Speed";
                Equal(true,corrupt.Parser.TryParse(text,out var parsed));
                Equal("Plate Piercer",parsed!.CanonicalBaseType); // no base catalog still permits exact advanced affix decomposition
                Equal(true,ReferenceEquals(corrupt.Trade,corrupt.Analyze(parsed).Catalog));
                // A valid loose snapshot takes precedence over the embedded one.
                File.WriteAllText(file,"""{"result":[{"label":"Explicit","entries":[{"id":"explicit.stat_1","text":"Example"}]}]}""");
                var local=new GameCatalogs(directory);
                Equal(1,local.Trade!.Count);
                Equal(true,local.TradeStatus.Contains("(file)"));
                Equal(testTradeCatalog.Count,corrupt.Trade!.Count); // existing consumers never see a different snapshot mid-session
            }
            finally { Directory.Delete(directory,true); }
        });
    }
}
