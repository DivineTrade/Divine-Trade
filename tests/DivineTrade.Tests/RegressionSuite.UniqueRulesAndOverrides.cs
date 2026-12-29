// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void UniqueRulesAndOverrides()
    {
        Test("unique roll highlights: exact identity, inclusive threshold and implicit exclusion", () =>
        {
            var pack=ParseRules(DecemberStarter());
            var item=UniqueRollItem("Bows","Widowhail","Crude Bow","{ Unique Modifier }\n240(150-250)% increased bonuses gained from Equipped Quiver");
            var match=pack.Evaluate(item).Matches.Single(m=>m.Category=="unique-roll");
            Equal("unique-roll-widowhail",match.Id);Equal("unique-roll",match.Category);
            Equal(true,match.PlayAnimation);Equal(false,match.PlaySound);
            Equal(true,new HighlightFeedbackGate().TryTrigger(item.RawText,match.Category,true,true));
            Equal(0,pack.Evaluate(item with { Name="Other Bow" }).Matches.Count(m=>m.Category=="unique-roll"));
            Equal(0,pack.Evaluate(item with { Rarity="Rare" }).Matches.Count(m=>m.Category=="unique-roll"));
            Equal(0,pack.Evaluate(Parse(item.RawText.Replace("240(","239("))).Matches.Count(m=>m.Category=="unique-roll"));
            Equal(0,pack.Evaluate(Parse(item.RawText.Replace("Unique Modifier","Implicit Modifier"))).Matches.Count(m=>m.Category=="unique-roll"));
            var draft=new CommunityRuleEditorDraft(DecemberStarter(),DecemberStarter());
            var rule=draft.Rules.Single(r=>(string?)r["id"]==match.Id);
            var originalReview=(string?)rule["reviewStatus"];
            rule["playAnimation"]=false;rule["playSound"]=true;
            var edited=ParseRules(draft.ValidatedText()).Evaluate(item).Matches.Single(m=>m.Category=="unique-roll");
            Equal(false,edited.PlayAnimation);Equal(true,edited.PlaySound);
            Equal(originalReview,(string?)System.Text.Json.Nodes.JsonNode.Parse(draft.ValidatedText())!["rules"]!.AsArray().Single(r=>(string?)r?["id"]==match.Id)!["reviewStatus"]);
            rule["when"]!["all"]![1]!["tradeStat"]!["min"]=241;
            Equal(0,ParseRules(draft.ValidatedText()).Evaluate(item).Matches.Count(m=>m.Category=="unique-roll"));
            draft.ResetRule(match.Id);Equal(true,ParseRules(draft.ValidatedText()).Evaluate(item).Matches.Single(m=>m.Category=="unique-roll").PlayAnimation);
        });
        Test("unique rolls: multiline Adorned, signed Temporalis and real filter bounds", () =>
        {
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var pack=ParseRules(CommunityPackText());
            var adorned=UniqueRollItem("Jewels","The Adorned","Diamond","{ Unique Modifier }\n120(13-127)% increased Effect of Jewel Socket Passive Skills\ncontaining Corrupted Magic Jewels");
            var hit=pack.Evaluate(adorned).Matches.Single();
            Equal("unique-roll-adorned-magic",hit.Id);Equal(2,hit.RowKeys.Count);
            var temporalis=UniqueRollItem("Body Armours","Temporalis","Silk Robe","{ Unique Modifier }\nSkills have -1.90(-1--2) seconds to Cooldown");
            var hits=pack.Evaluate(temporalis);Equal("unique-roll-temporalis",hits.Matches.Single().Id);
            Equal(0,pack.Evaluate(Parse(temporalis.RawText.Replace("-1.90(","-1.89("))).Matches.Count);
            var rows=TradeFilters.Rows(temporalis,calculator.Calculate(temporalis),null,TradeMode.Category,catalog:catalog);
            var stat=rows.Single(r=>r.Field==TradeField.ExactStat);
            Equal<decimal?>(-1.90m,stat.Actual);
            var id=CanonicalStatResolver.Resolve(catalog,stat,temporalis.Modifiers[0],temporalis).Id;
            Equal("explicit.stat_396200591",id);
            var choices=rows.Select(r=>new TradeFilterChoice(r,r.DefaultSelected,Option:r.Option??"",TradeId:r==stat?id!:"")).ToArray();
            var apply=CommunitySearchSelection.Apply(choices,hits,90);
            var selected=apply.Single(c=>c.Row.Key==stat.Key);
            Equal(true,selected.Selected);Equal("",selected.Minimum);Equal(-1.90m,decimal.Parse(selected.Maximum,System.Globalization.CultureInfo.InvariantCulture));
            Equal("Temporalis",apply.Single(c=>c.Row.Field==TradeField.UniqueName).Option);
        });
        Test("unique catalog has fixed offline names and excludes normal items", () =>
        {
            var bundled=UniqueNameCatalog.LoadBundled(Path.Combine(AppContext.BaseDirectory,"data","unique-names.en.json"));
            Equal(503,bundled.Length);Equal(true,bundled.Contains("The Adorned"));
            Equal(false,bundled.Contains("Crude Bow"));
            Equal(bundled.Length,bundled.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        });


        Test("plural Charm Slots resolves to official implicit singular template", () =>
        {
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            foreach(var text in new[]{"Has 1 Charm Slot","Has 2 Charm Slots","Has 3 Charm Slots"})
                Equal("implicit.stat_1416292992",catalog.Candidates(text,ModifierKind.Implicit).Single().Id);
            Equal(0,catalog.Candidates("Has 2 Charm Slots while moving",ModifierKind.Implicit).Count);
            var item=Parse("Item Class: Belts\nRarity: Rare\nAmbush Thread\nMail Belt\n--------\nItem Level: 79\n--------\n{ Implicit Modifier — Charm }\nHas 2(1-2) Charm Slots");
            var row=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Exact,catalog:catalog).Single(r=>r.Label=="Has 2 Charm Slots");
            Equal<decimal?>(2,row.Actual);
            Equal("implicit.stat_1416292992",CanonicalStatResolver.Resolve(catalog,row,item.Modifiers[0],item).Id);
        });

        Test("reviewed override document validates official IDs, malformed and duplicate data", () =>
        {
            var path=Path.Combine(AppContext.BaseDirectory,"data","trade-stat-overrides.json");
            var text=File.ReadAllText(path);
            var data=TradeStatOverrides.Parse(text);
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            Equal(0,data.MissingIds(catalog).Length);
            Equal(19,data.Document.ContextRules.Length);
            Equal(17,data.Document.PseudoIds.Count);
            Equal(18,data.Document.AdditiveIds.Length);
            Throws<InvalidDataException>(()=>TradeStatOverrides.Parse(text.Replace("\"1.0\"","\"\"")));
            Throws<InvalidDataException>(()=>TradeStatOverrides.Parse(text.Replace("\"local-accuracy\"","\"local-attack-speed\"")));
            Throws<InvalidDataException>(()=>TradeStatOverrides.Parse(text.Insert(1,"\"schemaVersion\":1,")));
            var changed=TradeStatOverrides.Parse(text.Replace("pseudo.pseudo_total_fire_resistance","pseudo.pseudo_test_missing"));
            Equal("pseudo.pseudo_test_missing",changed.MissingIds(catalog).Single());
        });
        Test("reviewed local stat never falls back to global or new unreviewed local ID", () =>
        {
            var item=Parse(Fixture("victory-gutter-weapon-comparison.txt"));
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Exact);
            var row=rows.Single(r=>r.Label.Contains("increased Attack Speed",StringComparison.OrdinalIgnoreCase));
            var group=item.Modifiers.Single(g=>g.Lines.Any(l=>l.Raw.Contains("increased Attack Speed",StringComparison.OrdinalIgnoreCase)));
            // Keep contextual source ordinary for this synthetic catalog.
            group=group with {Source=null};
            TradeStatCatalog Synthetic(string template,string id)
            {
                using var stream=new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new {result=new[]{new {label="Explicit",entries=new[]{new {id,text=template}}}}}));
                return TradeStatCatalog.Load(stream);
            }
            Equal<string?>(null,CanonicalStatResolver.Resolve(Synthetic("#% increased Attack Speed","explicit.stat_123"),row,group,item).Id);
            Equal<string?>(null,CanonicalStatResolver.Resolve(Synthetic("#% increased Attack Speed (Local)","explicit.stat_123"),row,group,item).Id);
            Equal("explicit.stat_210067635",CanonicalStatResolver.Resolve(Synthetic("#% increased Attack Speed (Local)","explicit.stat_210067635"),row,group,item).Id);
        });

        Test("Instant Buyout defaults to securable and preserves explicit preferences",()=>InTemp(dir=>{
            var path=Path.Combine(dir,"settings.json");
            var defaults=PriceCheckSettings.Load(path,"Standard",out _);
            Equal("securable",defaults.Listing);
            Equal(false,defaults.SaveSearchHistory);
            (defaults with {Listing="available",SaveSearchHistory=true}).Save(path);
            var saved=PriceCheckSettings.Load(path,"Standard",out _);
            Equal("available",saved.Listing);Equal(true,saved.SaveSearchHistory);
        }));
        Test("rule suggestion is per league and query, opt-in and mutable",()=>InTemp(dir=>{
            var path=Path.Combine(dir,"queries.json");
            var history=new SearchHistory(path);
            history.Record("A","one");Equal(false,history.Suggest("A","one"));
            history.Record("A","one");Equal(true,history.Suggest("A","one"));
            Equal(false,File.Exists(path));Equal(false,history.Suggest("B","one"));
            Equal(false,history.Suggest("A","two"));
            history.Configure(true);Equal(false,history.Suggest("A","one"));history.Record("A","one");history.Record("A","one");history.Record("A","one",true);
            history.Record("A","two");history.Record("A","two");
            var reopened=new SearchHistory(path);reopened.Configure(true);
            Equal(false,reopened.Suggest("A","one"));Equal(true,reopened.Suggest("A","two"));
            var bytes=File.ReadAllText(path);
            reopened.Configure(false);reopened.Record("A","three");Equal(bytes,File.ReadAllText(path));
        }));
        Test("EE2 spell damage contexts and source namespaces",()=>{
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var item=Parse("Item Class: Staves\nRarity: Rare\nSample\nSample Staff\n--------\nItem Level: 80\n--------\n{ Prefix Modifier }\n75% more Spell Damage");
            var row=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Category,catalog:catalog).Single(r=>r.IsStat);
            foreach(var (cls,id) in new[]{("Staves","2886964002"),("Wands","586295982"),("Foci","3217704906")})
            {
                var copy=item with {ItemClass=cls};
                Equal("explicit.stat_"+id,CanonicalStatResolver.Resolve(catalog,row,item.Modifiers[0],copy).Id);
                Equal("fractured.stat_"+id,CanonicalStatResolver.Resolve(catalog,row,item.Modifiers[0] with {Source="Fractured"},copy,true).Id);
            }
            Equal<string?>(null,CanonicalStatResolver.Resolve(catalog,row,item.Modifiers[0],item with {ItemClass="Rings"}).Id);
        });
        Test("draft retains search bounds, warnings, timestamp and category",()=>{
            var item=Parse("Item Class: Staves\nRarity: Rare\nSample\nSample Staff\n--------\nItem Level: 80\n--------\n{ Prefix Modifier }\n75% more Spell Damage");
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Category);
            var draft=new TradeDraft("Standard","securable","false",[
                new(rows.Single(r=>r.Field==TradeField.Category),true,Option:"weapon.staff"),
                new(rows.Single(r=>r.Field==TradeField.ItemLevel),true,"79","82"),
                new(rows.Single(r=>r.IsStat),true,"70","78",TradeId:"explicit.stat_2886964002")])
                {Extra=[new("price","1")]};
            var starter=CommunityPackText();
            var editor=new CommunityRuleEditorDraft(starter,starter);
            var id=new SearchRuleSeed(item,draft).AddTo(editor,out var missing);
            Equal("Buyout Price",missing.Single());
            var rule=editor.Rules.Last();
            Equal("sniping-item",(string?)rule["category"]);Equal(false,(bool)rule["enabled"]!);
            Equal(true,DateTimeOffset.TryParse((string?)rule["createdAt"],out _));
            rule["enabled"]=true;
            var pack=ParseRules(editor.ValidatedText());
            Equal(draft.League,(string?)rule["validity"]?["league"]);
            Equal(false,pack.Evaluate(item,"Another league").Matches.Any(m=>m.Id==id));
            Equal(true,pack.Evaluate(item,draft.League).Matches.Any(m=>m.Id==id));
            Equal(false,pack.Evaluate(Parse(item.RawText.Replace("75%","79%")),draft.League).Matches.Any(m=>m.Id==id));
            Equal(false,pack.Evaluate(Parse(item.RawText.Replace("80","78")),draft.League).Matches.Any(m=>m.Id==id));
            Equal(true,HighlightFeedbackGate.IsCategory("corruption-gamba"));
        });
    }
}
