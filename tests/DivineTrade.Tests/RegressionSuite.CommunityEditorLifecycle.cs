// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void CommunityEditorLifecycle()
    {
        Test("community editor master selection toggles every draft rule without changing conditions", () =>
        {
            string starter=CommunityPackText();
            var draft=new CommunityRuleEditorDraft(starter,starter);
            Equal<bool?>(null,draft.AllEnabled);
            var conditions=draft.Rules.Select(r=>r["when"]!.DeepClone()).ToArray();
            draft.SetAllEnabled(true);
            Equal<bool?>(true,draft.AllEnabled);
            Equal(StarterCount(),ParseRules(draft.ValidatedText()).EnabledCount);
            Equal(EnabledStarterCount(),ParseRules(starter).EnabledCount);
            foreach(var (rule,index) in draft.Rules.Select((r,i)=>(r,i)))
                Equal(true,System.Text.Json.Nodes.JsonNode.DeepEquals(conditions[index],rule["when"]));
            draft.Rules[0]["enabled"]=false;
            Equal<bool?>(null,draft.AllEnabled);
            draft.SetAllEnabled(false);
            Equal<bool?>(false,draft.AllEnabled);
            Equal(0,ParseRules(draft.ValidatedText()).EnabledCount);
            draft.ResetAll();
            Equal<bool?>(null,draft.AllEnabled);
            Equal(false,draft.IsDirty);
        });
        Test("community editor summaries include actual bounds, tier, kind, source and group semantics", () =>
        {
            var mod=System.Text.Json.Nodes.JsonNode.Parse("""{"tradeStat":{"id":"explicit.stat_681332047","min":20,"maxTier":3,"kind":"Suffix","source":"ordinary"}}""")!.AsObject();
            var summary=CommunityRuleEditorDraft.DescribeCondition(mod,testTradeCatalog);
            foreach(var text in new[]{"#% increased Attack Speed","≥ 20","T1–T3","Suffix","ordinary"}) Equal(true,summary.Contains(text));
            var all=System.Text.Json.Nodes.JsonNode.Parse("""{"all":[{"rarity":["Magic"]},{"itemLevel":{"min":78}}]}""")!.AsObject();
            Equal("All of 2 below",CommunityRuleEditorDraft.DescribeCondition(all));
            Equal("≥ 78",CommunityRuleEditorDraft.DescribeCondition(all["all"]![1]!.AsObject()));
            var not=CommunityRuleEditorDraft.NewCondition("not");
            Equal("Exclude the condition below",CommunityRuleEditorDraft.DescribeCondition(not));
        });
        Test("community editor draft changes exact threshold without changing the saved starter", () =>
        {
            string starter=CommunityPackText();
            var draft=new CommunityRuleEditorDraft(starter,starter);
            Equal(false,draft.IsDirty); Equal(EnabledStarterCount(),draft.EnabledCount);
            var dagger=draft.Rules.Single(r=>(string?)r["id"]=="magic-plate-piercer-phys-speed");
            var speed=dagger["when"]!["all"]!.AsArray()
                .Select(n=>n!.AsObject()).Where(n=>n.ContainsKey("tradeStat")).Select(n=>n["tradeStat"]!.AsObject())
                .Single(n=>(string?)n["id"]=="explicit.stat_210067635");
            CommunityRuleEditorDraft.SetBound(speed,"min","22",false);
            Equal(true,draft.IsDirty);
            var item=Parse(Fixture("community-dagger-plate-piercer.txt"));
            Equal(1,ParseRules(starter).Evaluate(item).Matches.Count);
            var edited=draft.ValidatedText();
            Equal(0,ParseRules(edited).Evaluate(item).Matches.Count);
            Equal("personal",(string?)System.Text.Json.Nodes.JsonNode.Parse(edited)!["rules"]![0]!["reviewStatus"]);
            draft.ResetRule("magic-plate-piercer-phys-speed");
            Equal(false,draft.IsDirty);
            Equal(1,ParseRules(draft.ValidatedText()).Evaluate(item).Matches.Count);
        });
        Test("community editor invalid input is not silently discarded and candidate enables personally", () =>
        {
            var starter=CommunityPackText();
            var draft=new CommunityRuleEditorDraft(starter,starter);
            var candidate=draft.Rules.First(); candidate["reviewStatus"]="candidate"; candidate["enabled"]=false; candidate["reason"]="Test personal candidate";
            candidate["enabled"]=true;
            Equal(EnabledStarterCount(),ParseRules(draft.ValidatedText()).EnabledCount);
            var parsed=System.Text.Json.Nodes.JsonNode.Parse(draft.ValidatedText())!;
            Equal("personal",(string?)parsed["rules"]!.AsArray().Single(r=>(string?)r!["id"]==(string?)candidate["id"])!["reviewStatus"]);
            string id=draft.AddRule(); var rule=draft.Rules.Single(r=>(string?)r["id"]==id);
            var node=CommunityRuleEditorDraft.NewCondition("itemLevel");
            rule["when"]=node;
            CommunityRuleEditorDraft.SetBound(node["itemLevel"]!.AsObject(),"min","seventy",true);
            Throws<InvalidDataException>(()=>draft.ValidatedText());
            CommunityRuleEditorDraft.SetBound(node["itemLevel"]!.AsObject(),"min","72",true);
            Equal(StarterCount()+1,ParseRules(draft.ValidatedText()).Count);
            CommunityRuleEditorDraft.SetBound(node["itemLevel"]!.AsObject(),"min","",true);
            Throws<InvalidDataException>(()=>draft.ValidatedText());
            draft.RemoveRule(id); draft.ResetAll(); Equal(false,draft.IsDirty);
        });
        Test("community editor supports new gates, German decimal input, import validation and legacy preservation", () =>
        {
            var starter=CommunityPackText();
            var draft=new CommunityRuleEditorDraft(starter,starter);
            var id=draft.AddRule(); var rule=draft.Rules.Single(r=>(string?)r["id"]==id);
            var mod=CommunityRuleEditorDraft.NewCondition("tradeStat");
            mod["tradeStat"]!["id"]="explicit.stat_210067635";
            CommunityRuleEditorDraft.SetBound(mod["tradeStat"]!.AsObject(),"min","20,5",false);
            rule["when"]=new System.Text.Json.Nodes.JsonObject { ["all"]=new System.Text.Json.Nodes.JsonArray(mod,CommunityRuleEditorDraft.NewCondition("not")) };
            rule["enabled"]=true;
            var copy=ParseRules(draft.ValidatedText());
            Equal(2,copy.Evaluate(Parse(Fixture("community-dagger-plate-piercer.txt"))).Matches.Count);
            var before=draft.ValidatedText();
            Throws<JsonException>(()=>draft.Import("{invalid")); Equal(before,draft.ValidatedText());
            var unsupported="""{"schemaVersion":1,"rules":[]}""";
            Throws<InvalidDataException>(()=>draft.Import(unsupported));
            Equal(before,draft.ValidatedText());
            draft.ResetAll();Equal(true,draft.CanEdit);Equal(false,draft.IsDirty);
        });
        Test("local deletion survives new defaults, stays out of shares and resets",()=>InTemp(dir=>{
            var starter=CommunityPackText();
            var bundled=Path.Combine(dir,"starter.json");
            var local=Path.Combine(dir,"local.json");
            File.WriteAllText(bundled,starter);
            var draft=new CommunityRuleEditorDraft(starter,starter);
            var personalId=draft.AddRule();
            draft.RemoveRule(personalId);
            Equal(false,draft.IsDirty);
            draft.RemoveRule("abyss-depths-three");
            Equal(false,File.Exists(local));
            Equal(false,draft.ShareRule("pilot-pits").Contains("deletedRuleIds"));
            new HighlightRuleStore(bundled,local).Activate(draft.ValidatedText());
            var updated=System.Text.Json.Nodes.JsonNode.Parse(starter)!.AsObject();
            var rows=updated["rules"]!.AsArray();
            var extra=rows[0]!.DeepClone();
            extra["id"]="new-after-delete";
            rows.Add(extra);
            File.WriteAllText(bundled,updated.ToJsonString());
            var store=new HighlightRuleStore(bundled,local);
            var loaded=store.Load();
            Equal(true,loaded.IsPersonal);
            Equal(false,loaded.Rules.Evaluate(Parse(Fixture("celestial-invocation.txt"))).Matches.Any(m=>m.Id=="abyss-depths-three"));
            var reopened=new CommunityRuleEditorDraft(store.EditorText(),store.DefaultText());
            Equal(false,reopened.Rules.Any(r=>(string?)r["id"]=="abyss-depths-three"));
            Equal(true,reopened.Rules.Any(r=>(string?)r["id"]=="new-after-delete"));
            reopened.ResetAll();
            Equal(false,store.Activate(reopened.ValidatedText()).IsPersonal);
            Equal(true,reopened.Rules.Any(r=>(string?)r["id"]=="abyss-depths-three"));
        }));
        Test("community config selects compatible personal first, merges additions only in memory, and resets safely", () => InTemp(dir=>
        {
            var starter=CommunityPackText();
            string bundled=Path.Combine(dir,"starter.json"), active=Path.Combine(dir,"active.json");
            File.WriteAllText(bundled,starter);
            var store=new HighlightRuleStore(bundled,active);
            Equal(false,store.Load().IsPersonal);
            Equal(StarterCount(),store.Load().Rules.Count);
            Equal(false,File.Exists(active));
            store.Activate(starter);
            Equal(false,File.Exists(active));
            var draft=new CommunityRuleEditorDraft(store.ExportText(),starter);
            draft.Rules[0]["enabled"]=false;
            // Simulate an older pack missing these rules without an explicit user deletion.
            foreach(var rule in draft.Rules.Where(r=>(string?)r["category"]=="unique-roll"))
                rule.Parent!.AsArray().Remove(rule);
            Equal(false,File.Exists(active));
            var personal=draft.ValidatedText();
            Equal(true,store.Activate(personal).IsPersonal);
            Equal(personal,File.ReadAllText(active));
            var updated=starter.Replace(ParseRules(starter).PackVersion,"2098.1.1.1");
            File.WriteAllText(bundled,updated);
            var restart=new HighlightRuleStore(bundled,active);
            Equal(true,restart.Load().IsPersonal);
            Equal(StarterCount(),restart.Load().Rules.Count);
            // Bundled rule additions are visible even when an older personal pack is active.
            var newerNode=System.Text.Json.Nodes.JsonNode.Parse(updated)!.AsObject();
            var copiedRule=newerNode["rules"]!.AsArray()[0]!.DeepClone();
            copiedRule["id"]="bundled-new-crafting-rule";
            newerNode["rules"]!.AsArray().Add(copiedRule);
            File.WriteAllText(bundled,newerNode.ToJsonString());
            var addedStore=new HighlightRuleStore(bundled,active);
            Equal(StarterCount()+1,addedStore.Load().Rules.Count);
            var merged = addedStore.Load().Rules;
            Equal(true,ReferenceEquals(merged,addedStore.Load().Rules));
            var lastWrite = File.GetLastWriteTimeUtc(active);
            File.WriteAllText(active,personal.Replace("community-starter","community-updated"));
            File.SetLastWriteTimeUtc(active,lastWrite);
            Equal(false,ReferenceEquals(merged,addedStore.Load().Rules));
            File.WriteAllText(active,personal);
            Equal(StarterCount()+1,addedStore.Load().Rules.Count);
            Equal(personal,File.ReadAllText(active));
            File.WriteAllText(bundled,updated);

            Equal(StarterCount(),addedStore.Load().Rules.Count);
            // Existing personal rule IDs remain authoritative; new bundled IDs are additive.
            Equal(personal,restart.ExportText());
            Equal(false,File.Exists(active+".previous.json"));
            // A different game version falls back without discarding the personal file.
            var nextGame=updated.Replace("\"gameVersion\": \"1.0\"","\"gameVersion\": \"1.1\"");
            File.WriteAllText(bundled,nextGame);
            Equal(false,restart.Load().IsPersonal);
            Equal("1.1",restart.Load().Rules.GameVersion);
            Equal(true,restart.Load().Warning is not null);
            Equal(StarterCount(),restart.Load().Rules.Count);
            Equal(personal,File.ReadAllText(active));
            Throws<InvalidDataException>(()=>restart.Activate(personal));
            Equal(personal,File.ReadAllText(active));
            File.WriteAllText(bundled,updated);
            Equal(true,restart.Load().IsPersonal);
            var reopened=new CommunityRuleEditorDraft(restart.ExportText(),updated); reopened.ResetAll();
            Equal(false,restart.Activate(reopened.ValidatedText()).IsPersonal);
            Equal(false,File.Exists(active));
            Equal(personal,File.ReadAllText(active+".previous.json"));
            Equal(StarterCount(),restart.Load().Rules.Count);
            Equal(updated,File.ReadAllText(bundled));
        }));
        Test("community invalid personal falls back to default and exact old seed follows updated defaults", () => InTemp(dir=>
        {
            var starter=CommunityPackText();
            var bundled=Path.Combine(dir,"starter.json"); var active=Path.Combine(dir,"active.json");
            var updated=starter.Replace(ParseRules(starter).PackVersion,"2098.1.1.1");
            var oldSeed=Fixture("normalized/starter-2026.12.21.1.json");
            File.WriteAllText(bundled,updated); File.WriteAllText(active,oldSeed);
            var store=new HighlightRuleStore(bundled,active);
            Equal(false,store.Load().IsPersonal);
            Equal(updated,store.ExportText());
            Equal(oldSeed,File.ReadAllText(active));
            File.WriteAllText(active,"{invalid");
            Equal(false,store.Load().IsPersonal);
            Equal(true,store.Load().Warning is not null);
            Equal(updated,store.ExportText());
            Equal("{invalid",File.ReadAllText(active));
            var legacy="""{"schemaVersion":1,"rules":[]}""";
            File.WriteAllText(active,legacy);
            Equal(false,store.Load().IsPersonal);
            Equal(legacy,File.ReadAllText(active));
            Throws<InvalidDataException>(()=>store.Activate(legacy));
            Equal(legacy,File.ReadAllText(active));
        }));

        Test("chancing defaults are exact, quiet and reject corrupted or non-normal items", () =>
        {
            var pack=ParseRules(CommunityPackText());
            foreach(var (category,baseType,id) in new[]{
                ("Belts","Heavy Belt","chance-heavy-belt"),
                ("Belts","Utility Belt","chance-utility-belt"),
                ("Amulets","Stellar Amulet","chance-stellar"),
                ("Helmets","Fierce Greathelm","chance-fierce-greathelm"),
                ("Helmets","Tribal Mask","chance-tribal-mask"),
                ("Crossbows","Trarthan Cannon","chance-trarthan-cannon"),
                ("Charms","Silver Charm","chance-silver-charm")})
            {
                var item=Parse($"Item Class: {category}\nRarity: Normal\n{baseType}\n--------\nItem Level: 80");
                var hits=pack.Evaluate(item);
                Equal(id,hits.Matches.Single().Id);
                Equal(baseType,hits.Matches.Single().ExactBase);
                Equal<int?>(null,hits.Matches.Single().MinimumItemLevel);
                Equal(false,HighlightFeedbackGate.HasAudibleMatch(hits));
                Equal(0,pack.Evaluate(item with { Rarity="Magic" }).Matches.Count);
                Equal(0,pack.Evaluate(item with { States=["Corrupted"] }).Matches.Count);
                Equal(0,pack.Evaluate(item with { States=["Mirrored"] }).Matches.Count);
            }
            var draft=new CommunityRuleEditorDraft(CommunityPackText(),CommunityPackText());
            Equal(true,draft.Rules.Where(r=>(string?)r["category"]=="chancing-base").All(r=>(bool?)r["playSound"]==false));
            Equal(true,draft.Rules.Where(r=>(string?)r["category"]=="chancing-base").All(r=>(bool?)r["enabled"]==true));
        });
        Test("Fierce Greathelm chance rule respects exact normal base and item state, without invented level threshold", () =>
        {
            var item=Parse(Fixture("community-fierce-greathelm.txt"));
            var pack=ParseRules(CommunityPackText());
            var match=pack.Evaluate(item).Matches.Single();
            Equal("chance-fierce-greathelm",match.Id);Equal("Fierce Greathelm",match.ExactBase);
            Equal(true,match.RequiresUncorrupted);Equal<int?>(null,match.MinimumItemLevel);
            Equal(0,pack.Evaluate(item with { Rarity="Magic" }).Matches.Count);
            Equal(0,pack.Evaluate(item with { BaseType="Runemastered Fierce Greathelm" }).Matches.Count);
            Equal(0,pack.Evaluate(item with { States=["Corrupted"] }).Matches.Count);
            Equal(1,pack.Evaluate(Parse(item.RawText.Replace("Item Level: 78","Item Level: 51"))).Matches.Count);
        });
        Test("Fierce Greathelm hit preselects exact normal base and schedules one safe search", () =>
        {
            var item=Parse(Fixture("community-fierce-greathelm.txt"));
            var hits=ParseRules(CommunityPackText()).Evaluate(item);
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Category).ToList();
            rows.Insert(1,new("base",TradeField.BaseType,"Base / type",null,item.BaseType,""));
            var applied=CommunitySearchSelection.Apply(rows.Select(r=>new TradeFilterChoice(r,r.DefaultSelected,Option:r.Option??"")).ToArray(),hits,90);
            Equal(true,applied.Single(c=>c.Row.Field==TradeField.BaseType).Selected);
            Equal("Fierce Greathelm",applied.Single(c=>c.Row.Field==TradeField.BaseType).Option);
            Equal(false,applied.Single(c=>c.Row.Field==TradeField.ItemLevel).Selected);
            Equal(true,CommunitySearchSelection.RequiresUncorrupted(hits));
            var draft=new TradeDraft("Example League","available","false",applied);
            var query=Query(TradeFilters.Build(draft));
            Equal("Fierce Greathelm",query.GetProperty("type").GetString());
            Equal("normal",PropertyFilter(query,"type_filters","rarity").GetProperty("option").GetString());
            Equal("false",PropertyFilter(query,"misc_filters","corrupted").GetProperty("option").GetString());
            var gate=new CommunityInspectionSearch();
            Equal(true,gate.TrySchedule(hits,draft,true));
            Equal(true,gate.TryConsume(draft,true));
            Equal(false,gate.TrySchedule(hits,draft,true));
        });
    }
}
