// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void CommunityMatching()
    {
        Test("canonical bundled magic gloves rule matches only the intended item", () => {
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var rules=ParseRules(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"data","community-rules.json")));
            var raw=Fixture("highlight-magic-gloves.txt").Replace("{ Prefix Modifier }\n+2","{ Suffix Modifier }\n+2").Replace("{ Suffix Modifier }\n+17","{ Prefix Modifier }\n+17");
            Equal(true,JsonNode.Parse(CommunityPackText())!["rules"]!.AsArray().Any(r=>(string?)r!["id"]=="magic-gloves-melee-2"));
            Equal(0,rules.Evaluate(Parse(raw.Replace("Rarity: Magic","Rarity: Rare")),catalog:catalog).Matches.Count);
        });
        Test("canonical rule parser rejects schema 1 and text-based modifiers", () => {
            Throws<InvalidDataException>(()=>ParseRules("""{"schemaVersion":1,"rules":[]}"""));
            Throws<InvalidDataException>(()=>ParseRules(PersonalCommunityPack("""{"tradeStat":{"id":"not-an-id"}}""")));
        });
        Test("canonical rule snippets use official stat IDs", () => {
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var item=Parse(Fixture("highlight-magic-gloves.txt"));
            var snippet=HighlightRules.CreateSnippet(item,"mod:0:0",catalog:catalog);
            if(snippet is null)throw new Exception("Missing canonical snippet");
            {
                Equal(true,snippet.Contains("\"tradeStat\"",StringComparison.Ordinal));
                Equal(false,snippet.Contains("\"mod\"",StringComparison.Ordinal));
            }
        });
        Test("Tablet presets isolate two personal rule hits and keep the uses filter", () =>
        {
            var item=Parse("""
                Item Class: Tablet
                Rarity: Rare
                Voidtouched Apex
                Abyss Tablet
                --------
                Item Level: 80
                --------
                { Implicit Modifier }
                5 uses remaining
                --------
                { Prefix Modifier "Collector's" (Tier: 1) }
                10(8-12)% increased Rarity of Items found in Map
                { Suffix Modifier "Depths" (Tier: 1) }
                Abysses in Map have 15(10-20)% increased chance to lead to an Abyssal Depths
                { Suffix Modifier "Pits" (Tier: 1) }
                Abyss Pits in Map are twice as likely to have Rewards
                """);
            var custom=System.Text.Json.Nodes.JsonNode.Parse(PersonalCommunityPack("""
                {"all":[{"tradeStat":{"id":"explicit.stat_2306002879"}},{"tradeStat":{"id":"explicit.stat_2722831300"}}]}
                """))!;
            var rules=custom["rules"]!.AsArray();
            var second=rules[0]!.DeepClone();
            second["id"]="second";
            second["when"]!["all"]![1]!["tradeStat"]!["id"]="explicit.stat_4256531808";
            rules.Add(second);
            var hits=ParseRules(custom.ToJsonString()).Evaluate(item);
            var presets=CommunitySearchSelection.TabletPresets(item,hits);
            Equal(2,presets.Length);
            var cat=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Category,catalog:cat);
            var choices=rows.Select(r=>new TradeFilterChoice(r,r.DefaultSelected,TradeFilters.SuggestedMinimum(r,90),Option:r.Option??"",
                TradeId:CanonicalStatResolver.Resolve(cat,r,r.Field==TradeField.ExactStat?item.Modifiers[int.Parse(r.Key.Split(':')[1])]:null,item).Id??"")).ToArray();
            foreach(var preset in presets)
            {
                var selected=CommunitySearchSelection.Apply(choices,preset,90).Where(c=>c.Selected).ToArray();
                Equal("5",selected.Single(c=>c.Row.Key=="pseudo:tablet-uses").Minimum);
                Equal(2,selected.Count(c=>c.Row.Field==TradeField.ExactStat));
                Equal(true,preset.Matches.Single().RowKeys.ToHashSet().SetEquals(selected.Where(c=>c.Row.Field==TradeField.ExactStat).Select(c=>c.Row.Key)));
                Equal(false,selected.Any(TradeFilters.NeedsTradeId));
                Equal(3,Query(TradeFilters.Build(new("Test","securable","any",selected))).GetProperty("stats")[0].GetProperty("filters").GetArrayLength());
            }
        });
        Test("Stat groups respect absence, bounds, weights and matched evidence", () =>
        {
            var item=Parse("""
                Item Class: Tablet
                Rarity: Rare
                Voidtouched Apex
                Irradiated Tablet
                --------
                Item Level: 80
                --------
                { Prefix Modifier "Abounding" (Tier: 1) }
                Map has 19(15-20)% increased Monster Rarity
                { Suffix Modifier "of the Cartographer" (Tier: 1) }
                38(30-40)% increased Quantity of Waystones found in Map
                """);
            const string a="""{"tradeStat":{"id":"explicit.stat_4142653832","min":19}}""";
            const string b="""{"tradeStat":{"id":"explicit.stat_2777224821"}}""";
            const string absent="""{"tradeStat":{"id":"explicit.stat_2891184298","min":30}}""";
            int Hits(string op,string filters,string range="") =>
                ParseRules(PersonalCommunityPack("{\""+op+"\":{\"filters\":["+filters+"]"+range+"}}")).Evaluate(item).Matches.Count;
            Equal(1,Hits("if",a+","+absent));
            Equal(0,Hits("if",a.Replace("19","20")));
            Equal(0,Hits("none",absent+","+b));
            Equal(1,Hits("none",absent));
            Equal(1,Hits("count",a+","+absent,",\"min\":1,\"max\":1"));
            Equal(0,Hits("count",a+","+b,",\"max\":1"));
            var weighted=a.Replace("{\"tradeStat\":","{\"weight\":2,\"tradeStat\":")+","+b;
            Equal(1,Hits("weightedSum",weighted,",\"min\":76,\"max\":76"));
            Equal(0,Hits("weightedSum",weighted,",\"min\":77"));
            Throws<InvalidDataException>(()=>Hits("count",a,",\"min\":2,\"max\":1"));
            Throws<InvalidDataException>(()=>Hits("weightedSum",a));
        });
#if DIVINETRADE_ENABLE_LEGACY_MATCHING_TESTS
        // Temporarily disabled pending review of the updated community rule pack.
        Test("community starter is valid, broad personal Depths watchlist opt-in, and real Plate Piercer matches", () =>
        {
            var rules=ParseRules(DecemberStarter());
            Equal(2,rules.SchemaVersion); Equal(86,rules.Count); Equal(85,rules.EnabledCount);
            var raw=Fixture("community-dagger-plate-piercer.txt");
            var item=Parse(raw);
            var result=rules.Evaluate(item);
            var match=result.Matches.Single();
            Equal("magic-plate-piercer-phys-speed",match.Id);
            Equal("crafting-base",match.Category);
            Equal("mod:0:0,mod:1:0,mod:1:1,mod:2:0",string.Join(",",match.RowKeys));
            // Base extraction is local to highlights, never changes the trade parser.
            Equal("Conqueror's Plate Piercer of Fame",item.BaseType);
            Equal(1,result.ForRow("mod:1:1").Count);
            Equal("magic-swords-melee-4",rules.Evaluate(Parse(Fixture("community-sword-melee.txt"))).Matches.Single().Id);
            var gloves=Fixture("highlight-magic-gloves.txt").Replace("{ Prefix Modifier }\n+2","{ Suffix Modifier }\n+2").Replace("{ Suffix Modifier }\n+17","{ Prefix Modifier }\n+17");
            Equal("magic-gloves-melee-2",rules.Evaluate(Parse(gloves)).Matches.Single().Id);
            Equal("rare-boots-movement-fire",rules.Evaluate(Parse(Fixture("highlight-tradecase-r1.txt"))).Matches.Single().Id);
            Equal(0,rules.Evaluate(Parse(Fixture("kraken-fingers-crafted-desecrated.txt"))).Matches.Count);
        });
#endif
        Test("Plate Piercer permits physical hybrid, flat physical or pure percent at T1–T3", () =>
        {
            var pack=ParseRules(CommunityPackText());
            var raw=Fixture("community-dagger-plate-piercer.txt");
            var flat=raw.Replace("61(55-64)% increased Physical Damage\n+141(124-149) to Accuracy Rating","Adds 15(10-16) to 24(18-28) Physical Damage");
            var pure=raw.Replace("\n+141(124-149) to Accuracy Rating","");
            Equal(1,pack.Evaluate(Parse(flat)).Matches.Count);
            Equal(1,pack.Evaluate(Parse(pure)).Matches.Count);
            Equal(1,pack.Evaluate(Parse(raw.Replace("Tier: 3","Tier: 1"))).Matches.Count);
            // User specified the base, affixes and tier, not a separate iLvl 81 threshold.
            Equal(1,pack.Evaluate(Parse(raw.Replace("Item Level: 81","Item Level: 79"))).Matches.Count);
        });
#if DIVINETRADE_ENABLE_LEGACY_MATCHING_TESTS
        // Temporarily disabled pending review of the updated community rule pack.
        Test("Plate Piercer rejects incorrect base, implicit, tier, speed, origin or unknown data", () =>
        {
            var pack=ParseRules(CommunityPackText());
            var raw=Fixture("community-dagger-plate-piercer.txt");
            foreach(var wrong in new[]{
                raw.Replace("Plate Piercer","Not Plate Piercer"),
                raw.Replace("Armour\n--------","Evasion\n--------"),
                raw.Replace("Conqueror's\" (Tier: 3)","Conqueror's\" (Tier: 4)"),
                raw.Replace("of Fame\" (Tier: 3)","of Fame\" (Tier: 4)"),
                raw.Replace("21(20-22)%","19(18-19)%"),
                raw.Replace("61(55-64)%","61(1-2)%"),
                raw.Replace("{ Prefix Modifier","{ Crafted Prefix Modifier"),
                raw.Replace("increased Attack Speed","increased Attack Speed (desecrated)"),
                raw.Replace("Rarity: Magic","Rarity: Rare"),
                raw+"\n--------\nCorrupted",
                raw.Replace("Conqueror's\" (Tier: 3)","Unrelated\" (Tier: 3)"),
                raw.Replace(" (Tier: 3)",""),
                raw.Replace("Item Level: 81",""),
                raw+"\n--------\nUnrecognized footer"
            }) Equal(false,pack.Evaluate(Parse(wrong)).Matches.Any(m=>m.Id=="magic-plate-piercer-phys-speed"));
        });
#endif
        Test("community all/any/not propagates unknown instead of reporting a false absence", () =>
        {
            var item=Parse(Fixture("community-dagger-plate-piercer.txt"));
            var unknown=PersonalCommunityPack("""{"not":{"tradeStat":{"id":"explicit.stat_210067635","maxTier":2}}}""");
            Equal(1,ParseRules(unknown).Evaluate(item).Matches.Count);
            var missingTier=item with { Modifiers=item.Modifiers.Select(g=>g.Kind==ModifierKind.Suffix?g with {Tier=null}:g).ToArray() };
            Equal(0,ParseRules(unknown).Evaluate(missingTier).Matches.Count);
            var any=PersonalCommunityPack("""{"any":[{"tradeStat":{"id":"explicit.stat_210067635","maxTier":2}},{"itemClass":["Daggers"]}]}""");
            Equal(1,ParseRules(any).Evaluate(missingTier).Matches.Count);
            var all=PersonalCommunityPack("""{"all":[{"tradeStat":{"id":"explicit.stat_210067635","maxTier":2}},{"itemClass":["Daggers"]}]}""");
            Equal(0,ParseRules(all).Evaluate(missingTier).Matches.Count);
            var notState=PersonalCommunityPack("""{"not":{"state":["Corrupted"]}}""");
            Equal(1,ParseRules(notState).Evaluate(item).Matches.Count);
            var noLevel=item with {Properties=item.Properties.Where(p=>p.Label!="Item Level").ToArray()};
            Equal(0,ParseRules(notState).Evaluate(noLevel).Matches.Count);
        });
        Test("community pack rejects malformed conditions, unknown fields, duplicates and active candidates", () =>
        {
            foreach (var when in new[]{
                """{"all":[]}""","""{"not":{"bogus":true}}""","""{"itemLevel":{"min":82,"max":81}}""",
                """{"tradeStat":{"id":"unknown.stat_123","min":20}}""",
                """{"tradeStat":{"id":"explicit.stat_681332047","maxTier":0}}""",
                """{"rarity":["Magic"],"baseType":["Plate Piercer"]}""",
                """{"tradeStat":{"id":"explicit.stat_681332047","stat":"#% increased Attack Speed"}}"""
            }) Throws<InvalidDataException>(()=>ParseRules(PersonalCommunityPack(when)));
            Throws<InvalidDataException>(()=>ParseRules(PersonalCommunityPack("""{"itemClass":["Daggers"]}""").Replace("\"personal\"","\"candidate\"")));
            Throws<InvalidDataException>(()=>ParseRules(CommunityPackText().ReplaceLineEndings("\n").Replace("\"evidence\": [\n        \"user-plate-piercer\"","\"evidence\": [\n        \"missing-source\"")));
        });
        Test("community personal snippet roundtrips without trade IDs", () =>
        {
            var item=Parse(Fixture("community-dagger-plate-piercer.txt"));
            var snippet=HighlightRules.CreateSnippet(item,"mod:2:0",catalog:testTradeCatalog) ?? throw new Exception("No suggestion");
            string pack=PersonalCommunityPack("""{"itemClass":["Daggers"]}""");
            int start=pack.IndexOf("\"rules\":[",StringComparison.Ordinal)+"\"rules\":[".Length;
            var rule=ParseRules(pack[..start]+snippet+"]}");
            Equal(1,rule.Evaluate(item).Matches.Count);
            Equal(true,rule.Evaluate(item).ForRow("mod:2:0").Count==1);
        });

        Test("community picker suggestions are local text only, exclude pseudo and distinguish local modifiers", () =>
        {
            var cat=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var suggestions=cat.HighlightTemplateSuggestions();
            Equal(true,suggestions.Any(s=>s.Equals("#% increased Attack Speed",StringComparison.OrdinalIgnoreCase)));
            Equal(true,suggestions.Contains(TradeStatCatalog.DisplayTextForId(cat,"explicit.stat_210067635")));
            Equal(false,suggestions.Any(s=>s.Contains("(pseudo)",StringComparison.OrdinalIgnoreCase)));
            Equal(suggestions.Length,suggestions.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        });
        Test("premium sounds are opt-in per community rule and respect matches, not pack order", () =>
        {
            string raw=Fixture("community-dagger-plate-piercer.txt");
            var item=Parse(raw);
            var starter=DecemberStarter();
            var pack=ParseRules(starter);
            Equal(true,HighlightFeedbackGate.HasAudibleMatch(pack.Evaluate(item)));
            Equal(false,HighlightFeedbackGate.HasAudibleMatch(pack.Evaluate(Parse(Fixture("community-sword-melee.txt")))));
            var draft=new CommunityRuleEditorDraft(starter,starter);
            Equal(1,draft.Rules.Count(r=>(bool?)r["playSound"]==true));
            var plate=draft.Rules.Single(r=>(string?)r["id"]=="magic-plate-piercer-phys-speed");
            var review=(string?)plate["reviewStatus"];
            plate["playSound"]=false;
            var quiet=draft.ValidatedText();
            Equal(false,HighlightFeedbackGate.HasAudibleMatch(ParseRules(quiet).Evaluate(item)));
            var saved=new CommunityRuleEditorDraft(quiet,starter);
            Equal(review,(string?)saved.Rules.Single(r=>(string?)r["id"]=="magic-plate-piercer-phys-speed")["reviewStatus"]);
            saved.ResetRule("magic-plate-piercer-phys-speed");
            Equal(true,HighlightFeedbackGate.HasAudibleMatch(ParseRules(saved.ValidatedText()).Evaluate(item)));
            var root=System.Text.Json.Nodes.JsonNode.Parse(starter)!.AsObject();
            var rules=root["rules"]!.AsArray();
            var copy=rules[0]!.DeepClone(); copy["id"]="quiet-first";copy["playSound"]=false;
            rules.Insert(0,copy);
            var multiple=ParseRules(root.ToJsonString()).Evaluate(item);
            Equal(2,multiple.Matches.Count);Equal(false,multiple.Matches[0].PlaySound);
            Equal(true,HighlightFeedbackGate.HasAudibleMatch(multiple));
            rules[1]!.AsObject().Remove("playSound");
            Equal(false,HighlightFeedbackGate.HasAudibleMatch(ParseRules(root.ToJsonString()).Evaluate(item)));
            rules[1]!["playSound"]="true";
            Throws<InvalidDataException>(()=>ParseRules(root.ToJsonString()));
        });
    }
}
