// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void RuleConversionAndEditors()
    {
        Test("Bhatair's Vengeance without a Lineage tag matches the exact exchange item",()=>{
            var gem=Parse("Item Class: Support Gems\nRarity: Gem\nBhatair's Vengeance\n--------\nSupport, Attack, Warcry, Cold, Duration\nCategory: Ice Bite\nCost Multiplier: 110%\n--------\nRequires: Level 65\nSupport Requirements: +5 Int");
            var target=EconomyTargets.For(gem)!;
            Equal("LineageSupportGems",target.Category);
            Equal(true,target.Exchange);
            const string json="""{"core":{"primary":"divine","rates":{"exalted":298.3}},"items":[{"id":"other","name":"Ice Bite"},{"id":"bhatairs-vengeance","name":"Bhatair's Vengeance"}],"lines":[{"id":"other","primaryValue":1},{"id":"bhatairs-vengeance","primaryValue":0.01035}]}""";
            var quote=PoeNinjaReferenceClient.Match(json,target,"divine",DateTimeOffset.UtcNow)!.Quote(0.01035m,"Auto");
            Equal((3.09m,"exalted"),(decimal.Round(quote.Amount,2),quote.Id));
            Equal(true,PoeNinjaReferenceClient.Match(json.Replace("Bhatair's Vengeance","Another gem"),target,"exalted",DateTimeOffset.UtcNow)==null);
        });
        Test("Khanda reduced Attribute Requirements uses the inverted increased stat",()=>{
            var item=Parse("Item Class: Two Hand Swords\nRarity: Magic\nDevastating Khanda of the Proficient\n--------\nPhysical Damage: 72-133\nCritical Hit Chance: 5.00%\nAttacks per Second: 1.20\n--------\nRequires: Level 77, 90 (augmented) Str, 63 (augmented) Dex\n--------\nItem Level: 81\n--------\n{ Implicit Modifier }\nBreaks 137(100-150) Armour on Hit\n--------\n{ Prefix Modifier \"Devastating\" (Tier: 1) — Damage, Elemental, Fire, Cold, Lightning }\n138(120-139)% increased Elemental Damage with Attacks\n{ Suffix Modifier \"of the Proficient\" (Tier: 1) }\n35% reduced Attribute Requirements");
            var cat=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var row=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Exact,catalog:cat).Single(r=>r.Label.Contains("reduced Attribute Requirements"));
            var id=CanonicalStatResolver.Resolve(cat,row,item.Modifiers.Last(),item).Id;
            Equal("explicit.stat_3639275092",id);
            Equal("31",TradeFilters.SuggestedMinimum(row,90));
            var bounds=Query(Link(new TradeFilterChoice(row,true,"31",TradeId:id!))).GetProperty("stats")[0].GetProperty("filters")[0].GetProperty("value");
            Equal(-31,bounds.GetProperty("max").GetInt32());
            Equal(false,bounds.TryGetProperty("min",out _));
            var positive=row with {Label="35% increased Attribute Requirements"};
            Equal(31,Query(Link(new TradeFilterChoice(positive,true,"31",TradeId:id!))).GetProperty("stats")[0].GetProperty("filters")[0].GetProperty("value").GetProperty("min").GetInt32());
        });
        Test("Sacred Flame editor resolves explicit Spirit without an item class and preserves negative minimum",()=>{
            var cat=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            foreach(var kind in new[]{"","Unique"})
            {
                using var conditions=JsonDocument.Parse("""{"all":[{"uniqueName":["Sacred Flame"]},{"tradeStat":{"id":"explicit.stat_3015669065","kind":"Unique","min":57}},{"tradeStat":{"id":"explicit.stat_3984865854","min":-50}}]}""");
                var node=System.Text.Json.Nodes.JsonNode.Parse(conditions.RootElement.GetRawText())!;
                if(kind!="")node["all"]![2]!["tradeStat"]!["kind"]=kind;
                var draft=RuleTradeSearch.Create(JsonSerializer.SerializeToElement(node),cat,"Conquerors of Wraeclast","securable").Single().Draft;
                var link=TradeFilters.Build(draft);
                Equal(0,link.Warnings.Count);
                var query=Query(link);
                Equal("Sacred Flame",query.GetProperty("name").GetString());
                Equal("securable",query.GetProperty("status").GetProperty("option").GetString());
                var filters=query.GetProperty("stats")[0].GetProperty("filters");
                Equal(2,filters.GetArrayLength());
                foreach(var (id,min) in new[]{("explicit.stat_3015669065",57),("explicit.stat_3984865854",-50)})
                {
                    var f=filters.EnumerateArray().Single(x=>x.GetProperty("id").GetString()==id);
                    Equal(min,f.GetProperty("value").GetProperty("min").GetInt32());
                    Equal(false,f.GetProperty("value").TryGetProperty("max",out _));
                }
                node["all"]![2]!["tradeStat"]!["id"]="explicit.stat_999999999999";
                Throws<InvalidDataException>(()=>RuleTradeSearch.Create(JsonSerializer.SerializeToElement(node),cat,"Standard","securable"));
            }
        });
        Test("Rule URL import preserves Sacred Flame thresholds and rejects short IDs",()=>{
            var cat=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            const string prefix="https://pathofexile2.com/trade/search/poe2/Conquerors%20of%20Wraeclast/";
            var when=RuleSearchImport.Parse(prefix+"H4sIAAAAAAAACm3OQQrCMBQE0KvIrKNUbGL7D-AFXEqR2PxCII2lSUUp_-4SXepyGB4zK1K2eUmgFfcp-3sEIXG_zPYWGKIQ7cggnG0_s9ucQonqoxLosiK_ptLb6KAw-JB5_hbegcDPKfje510B10O118a0ldFQeNiwcNkdfQTpo4j6j9qmboxudP2DtroSBedTOetAgw2JpZNO3pelB2XYAAAA",cat);
            Equal("Sacred Flame",(string?)when["all"]![0]!["uniqueName"]![0]);
            Equal("explicit.stat_3015669065",(string?)when["all"]![1]!["tradeStat"]!["id"]);
            Equal(57,(int)when["all"]![1]!["tradeStat"]!["min"]!);
            Equal("explicit.stat_3984865854",(string?)when["all"]![2]!["tradeStat"]!["id"]);
            Equal(-50,(int)when["all"]![2]!["tradeStat"]!["min"]!);
            var replay=RuleTradeSearch.Create(JsonSerializer.SerializeToElement(when),cat,"Standard","securable").Single();
            var roundtrip=Query(TradeFilters.Build(replay.Draft)).GetProperty("stats")[0].GetProperty("filters");
            Equal(-50,roundtrip.EnumerateArray().Single(x=>x.GetProperty("id").GetString()=="explicit.stat_3984865854").GetProperty("value").GetProperty("min").GetInt32());
            Throws<InvalidDataException>(()=>RuleSearchImport.Parse(prefix+"abc123",cat));
        });
        Test("Canonical stat conversion is reversible for negative trade units",()=>{
            var row=new TradeFilterRow("canonical:explicit.stat_2267564181",TradeField.ExactStat,
                "Require # additional enemies to be Surrounded",-4m,null,"");
            var bounds=new Dictionary<string,decimal>{{"min",-4m},{"max",-2m}};
            var canonical=CanonicalStatResolver.ToCanonicalBounds(row,"explicit.stat_2267564181",bounds);
            Equal(-4m,canonical["min"]);
            Equal(-2m,canonical["max"]);
            var restored=CanonicalStatResolver.FromCanonicalBounds(row,"explicit.stat_2267564181",canonical);
            Equal(-4m,restored["min"]);
            Equal(-2m,restored["max"]);
        });
        Test("Trade search generation rejects unsupported count maxima",()=>{
            var cat=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            using var conditions=JsonDocument.Parse("""{"count":{"max":1,"filters":[{"tradeStat":{"id":"explicit.stat_2267564181"}}]}}""");
            Throws<InvalidDataException>(()=>RuleTradeSearch.Create(conditions.RootElement,cat,"Standard","securable"));
        });
        Test("Canonical observation matches the Constricting Command official signed stat",()=>{
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var item=Parse("Item Class: Helmets\nRarity: Unique\nConstricting Command\nViper Cap\n--------\nItem Level: 82\n--------\n{ Unique Modifier }\nRequire 4(4-2) fewer enemies to be Surrounded");
            var stats=CanonicalStatResolver.Observe(item,catalog);
            Equal(true,stats.Any(s=>s.Id=="explicit.stat_2267564181" && s.Value==-4m));
        });
        Test("Count-only canonical trade rules produce a valid official search",()=>{
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            using var condition=JsonDocument.Parse("""{"count":{"min":1,"filters":[{"tradeStat":{"id":"explicit.stat_2267564181","max":-4}}]}}""");
            var draft=RuleTradeSearch.Create(condition.RootElement,catalog,"Standard","securable").Single().Draft;
            var query=Query(TradeFilters.Build(draft));
            var group=query.GetProperty("stats").EnumerateArray().Single(g=>g.GetProperty("type").GetString()=="count");
            Equal(1,group.GetProperty("value").GetProperty("min").GetInt32());
            var filter=group.GetProperty("filters")[0];
            Equal("explicit.stat_2267564181",filter.GetProperty("id").GetString());
            Equal(-4,filter.GetProperty("value").GetProperty("max").GetInt32());
        });
        Test("New rules remember the selected league without changing existing validity",()=>{
            var pack=CommunityPackText();
            var editor=new CommunityRuleEditorDraft(pack,pack);
            var original=editor.Rules.First().ToJsonString();
            var id=editor.AddRule("Conquerors of Wraeclast");
            var saved=new CommunityRuleEditorDraft(editor.ValidatedText(),pack);
            var created=saved.Rules.Single(r=>(string?)r["id"]==id);
            Equal("Conquerors of Wraeclast",(string?)created["validity"]?["league"]);
            Equal(true,created["validity"]?["days"]==null);
            Equal(original,editor.Rules.First().ToJsonString());
        });
        Test("Rule editor accepts anonymous rules and checks explanation, conditions and active dates",()=>{
            var pack=CommunityPackText();
            var editor=new CommunityRuleEditorDraft(pack,pack);
            var id=editor.AddRule();
            var rule=editor.Rules.Single(r=>(string?)r["id"]==id);
            Equal(true,editor.EditorError()==null);
            Equal(false,rule.ContainsKey("creatorId"));
            ParseRules(editor.ValidatedText());
            rule["creatorId"]="poeacademy";
            Equal(true,editor.EditorError()==null);
            rule["validity"]=System.Text.Json.Nodes.JsonNode.Parse("""{"league":"Standard","days":1}""");
            Equal(true,editor.EditorError()!=null);
            rule.Remove("validity");
            rule["reason"]=" ";
            Equal(true,editor.EditorError()!=null);
            rule["reason"]="Compare prices";
            rule["when"]=System.Text.Json.Nodes.JsonNode.Parse("""{"all":[]}""");
            Equal(true,editor.EditorError()!=null);
        });
        Test("Rule activity deduplicates per rule and retains anonymous checks across restart",()=>InTemp(dir=>{
            var file=Path.Combine(dir,"activity.jsonl");
            var history=new RuleActivity(file);
            history.Observe("private item\r\nline",["a","a","b"]);
            history.Observe("private item\nline",["a"]);
            history.Observe("different item",["a"]);
            var query=new TradeDraft("Test","securable","any",[]);
            var listing=new PricingListing("secret-id","item","base",3,"divine","private-seller",null,[],[],"");
            var stamp=DateTimeOffset.UtcNow;
            history.Searched("a","conditions",query,"Variant 2",new PricingResult(PricingStatus.Success,"",42,[listing],ObservedAt:stamp,Cached:true));
            history.FlushAsync().GetAwaiter().GetResult();
            var saved=File.ReadAllText(file);
            Equal(false,saved.Contains("private")||saved.Contains("secret-id"));
            var again=new RuleActivity(file);
            again.Observe("private item\nline",["a"]);
            Equal(2,again.Hits("a"));Equal(1,again.Hits("b"));
            Equal(1,again.Searches("a"));Equal(0,again.Searches("b"));
            var last=again.Latest("a")!;
            Equal(true,last.Cached && last.Result.Contains("3 divine"));
            Equal(stamp,last.Time);Equal("Variant 2",last.Variant);
            again.Searched("a","conditions",query,"",new PricingResult(PricingStatus.NoResults,"",0,[]));
            again.FlushAsync().GetAwaiter().GetResult();
            Equal("No listings",new RuleActivity(file).Latest("a")!.Result);
            Equal(2,again.Recent("a").Length);
            Equal(true,again.Recent("a")[1].Offers!.Single().Contains("3 divine"));
            for(int i=0;i<6;i++)again.Searched("a","conditions",query,i.ToString(),
                new PricingResult(PricingStatus.Success,"",14,Enumerable.Repeat(listing,14).ToArray()));
            again.FlushAsync().GetAwaiter().GetResult();
            var recent=new RuleActivity(file).Recent("a");
            Equal(5,recent.Length);Equal("5",recent[0].Variant);Equal(10,recent[0].Offers!.Length);
            again.Clear();
            Equal(0,again.Recent("a").Length);
            Equal(0,again.Hits("a"));
            Equal(0,new RuleActivity(file).Searches("a"));
        }));
        Test("Rule preview uses the exact Abyss query, bounded Expedition counts and local attack speed",()=>{
            var cat=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            using var pack=JsonDocument.Parse(CommunityPackText());
            RuleTradeSearch[] Preview(string id)=>RuleTradeSearch.Create(pack.RootElement.GetProperty("rules").EnumerateArray()
                .Single(x=>x.GetProperty("id").GetString()==id).GetProperty("when"),cat,"Standard","securable");
            var abyss=TradeFilters.Build(Preview("abyss-depths-three").Single().Draft);
            using var samples=JsonDocument.Parse(Fixture("normalized/tablet-strategies.json"));
            var query=samples.RootElement.EnumerateArray().Single(x=>x.GetProperty("name").GetString()=="depths").GetProperty("query");
            Equal(true,System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(query.GetRawText()),System.Text.Json.Nodes.JsonNode.Parse(abyss.Json)));
            var expedition=Query(TradeFilters.Build(Preview("pilot-expedition").Single().Draft)).GetProperty("stats")[1];
            Equal(2,expedition.GetProperty("value").GetProperty("min").GetInt32());
            Equal(1,expedition.GetProperty("filters")[0].GetProperty("value").GetProperty("min").GetInt32());
            var dagger=Preview("magic-plate-piercer-phys-speed");
            Equal(true,dagger.Length>1 && dagger.All(d=>d.Draft.Choices.Any(c=>c.TradeId=="explicit.stat_210067635") && d.Notes.Any(n=>n.Contains("tier"))));
            var widow=Preview("gamba-widowhail").Single();
            Equal("false",widow.Draft.Corrupted);
            Equal("225",widow.Draft.Choices.Single(c=>c.Row.IsStat).Minimum);
            Equal(true,widow.Notes.Any(n=>n.Contains("unmodifiable")));
        });
        Test("Rule preview rejects unsupported groups and unmapped modifiers before searching",()=>{
            var cat=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            foreach(var json in new[]{"""{"all":[{"rarity":["Rare"]},{"tradeStat":{"id":"unknown.stat_123"}}]}""",
                """{"none":{"filters":[{"tradeStat":{"id":"explicit.stat_3299347043"}}]}}"""})
            {
                using var doc=JsonDocument.Parse(json);
                Throws<InvalidDataException>(()=>RuleTradeSearch.Create(doc.RootElement,cat,"Standard","securable"));
            }
        });
        Test("Each bundled rule produces a bounded trade preview",()=>{
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            using var pack=JsonDocument.Parse(CommunityPackText());
            var failures=new List<string>();
            foreach(var rule in pack.RootElement.GetProperty("rules").EnumerateArray())
            {
                try {
                    var options=RuleTradeSearch.Create(rule.GetProperty("when"),catalog,"Standard","securable");
                    Equal(true,options.Length>0);
                    foreach(var option in options)
                    {
                        var link=TradeFilters.Build(option.Draft);
                        Equal(true,new ExternalLink(LinkKind.Trade,link.Url).Allowed());
                    }
                }
                catch(Exception ex){failures.Add(rule.GetProperty("id")+" "+ex.Message);}
            }
            if(failures.Count>0)throw new Exception(string.Join("\n",failures.Distinct()));
        });
        Test("Creator links allow only official HTTPS hosts and supported profile paths",()=>{
            foreach(var (platform,url) in new[]{
                ("YouTube","https://www.youtube.com/c/PoEAcademy"),
                ("YouTube","https://youtube.com/@PoEAcademy"),
                ("YouTube","https://m.youtube.com/channel/UC123abc"),
                ("YouTube","https://youtu.be/dQw4w9WgXcQ"),
                ("Twitch","https://www.twitch.tv/creator_test"),
                ("Twitch","https://m.twitch.tv/creator_test"),
                ("X","https://x.com/creator_test"),
                ("Patreon","https://www.patreon.com/c/creator_test")})
                Equal(true,RuleCreator.Allowed(platform,url));
            foreach(var (platform,url) in new[]{
                ("YouTube","https://www.youtube.com.evil.org/@creator"),
                ("YouTube","https://www.youtube.com@evil.org/@creator"),
                ("YouTube","http://www.youtube.com/@creator"),
                ("YouTube","https://www.youtube.com:444/@creator"),
                ("YouTube","https://youtube.com/watch?v=abc"),
                ("YouTube","https://youtu.be.evil.org/dQw4w9WgXcQ"),
                ("YouTube","https://www.youtube.com/@creator?redirect=evil"),
                ("Twitch","https://twitch.tv.evil.org/creator"),
                ("Twitch","https://clips.twitch.tv/creator"),
                ("X","https://x.com.evil.org/creator"),
                ("Patreon","https://patreon.com.evil.org/creator")})
                Equal(false,RuleCreator.Allowed(platform,url));
        });
        Test("Sidebar shows actual rolls, bounds and tiers only for matched conditions",()=>{
            var item=Parse(Fixture("community-dagger-plate-piercer.txt"));
            var hit=ParseRules(CommunityPackText()).Evaluate(item).Matches.Single();
            Equal(true,hit.Details.Contains(new MatchDetail("#% increased Attack Speed (Local)","21%","≥ 20%")));
            Equal(true,hit.Details.Any(row=>row.Actual=="T3" && row.Required=="T3 or better"));
            Equal(false,hit.Details.Any(row=>row.Label.Contains("Accuracy") || row.Label.Contains("Adds ")));
            Equal("≥ -50%",MatchDetail.Number("Spirit",-45,-50,null,"%").Required);
            Equal("1.5–2",MatchDetail.Number("Range",1.6m,1.5m,2).Required);
            using var conditions=JsonDocument.Parse(hit.ConditionsJson!);
            Equal(true,conditions.RootElement.TryGetProperty("all",out _));
        });
        Test("Sidebar groups strategy URLs once across multiple matches",()=>{
            var guide=new StrategyGuide("a","One","https://www.youtube.com/watch?v=idAEk-eOlEQ",null);
            var a=new HighlightMatch("a","A","#FFFFFF",[]){Guides=[guide]};
            var b=a with {Id="b",Guides=[guide with {Id="b"}]};
            Equal(1,StrategyGuide.ForDisplay([a,b]).Length);
            Equal(0,StrategyGuide.ForDisplay([]).Length);
        });
        Test("Optional profile fields and credentials survive sharing",()=>{
            var text=CommunityPackText();
            var draft=new CommunityRuleEditorDraft(text,text);
            var rule=draft.Rules.First();
            var empty=new Dictionary<string,string>();
            var id=draft.SaveCreator(null,"",empty,"Tablet farming guides");
            rule["creatorId"]=id;
            var shared=draft.ShareRule((string)rule["id"]!);
            var profile=new CommunityRuleEditorDraft(shared,text).Creators.Single(c=>c.Id==id);
            Equal("Tablet farming guides",profile.Credential);
            Equal(true,profile.AuthorName==null);
            Equal(0,profile.Links.Count);
            Throws<InvalidDataException>(()=>draft.SaveCreator(id,"",empty,new string('X',101)));
            draft.SaveCreator(id,"",empty,"");
            Equal(true,draft.Creators.Single(c=>c.Id==id).Credential==null);
        });
        Test("Creator assignment survives personal config, editing and export",()=>{
            string starter=DecemberStarter();
            var draft=new CommunityRuleEditorDraft(starter,starter);
            var rule=draft.Rules.First();
            var item=Parse(Fixture("community-dagger-plate-piercer.txt"));
            Equal(true,draft.Rules.All(r=>(string?)r["creatorId"]=="poeacademy"));
            rule.Remove("creatorId");
            Equal(false,rule.ContainsKey("creatorId"));
            rule["creatorId"]="poeacademy";
            var saved=draft.ValidatedText();
            var academy=ParseRules(saved).Evaluate(item).Matches.Single();
            Equal("Attributed to PoEAcademy",RuleText.HighlightCopy(academy).Credit);
            Equal("https://www.youtube.com/c/PoEAcademy",academy.Creator!.Links["YouTube"]);
            var personal=new CommunityRuleEditorDraft(saved,starter);
            var links=new Dictionary<string,string>{{"Twitch","https://www.twitch.tv/creator_test"}};
            var id=personal.SaveCreator(null,"Test creator",links);
            personal.Rules.First()["creatorId"]=id;
            var reload=new CommunityRuleEditorDraft(personal.ExportText(),starter);
            Equal(draft.Creators.Count()+1,reload.Creators.Count());
            Equal(true,reload.Creators.Any(c=>c.Id=="poeacademy"));
            Throws<InvalidDataException>(()=>reload.SaveCreator(null,"PoEAcademy",new Dictionary<string,string>()));
            var collision=personal.ExportText().Replace("Test creator","PoEAcademy");
            var afterUpdate=new CommunityRuleEditorDraft(collision,starter);
            Equal(2,afterUpdate.Creators.Count(c=>c.Name=="PoEAcademy"));
            Equal(id,ParseRules(collision).Evaluate(item).Matches.Single().Creator!.Id);
            reload.SaveCreator(id,"Renamed",links);
            Equal("Renamed",ParseRules(reload.ValidatedText()).Evaluate(item).Matches.Single().Creator!.Name);
            Throws<InvalidDataException>(()=>reload.SaveCreator(null,"Duplicate",links));
            Throws<InvalidDataException>(()=>reload.SaveCreator(null,"Invalid",new Dictionary<string,string>{{"YouTube","https://youtube.com.example.org/c/Fake"}}));
            Throws<InvalidDataException>(()=>reload.SaveCreator("poeacademy","Hijack",links));
            reload.Rules.First()["creatorId"]="unknown";
            Throws<InvalidDataException>(()=>reload.ValidatedText());
            reload.Rules.First().Remove("creatorId");
            Equal(false,reload.ExportText().Contains("Renamed"));
            Equal(true,ParseRules(reload.ValidatedText()).Evaluate(item).Matches.Single().Creator==null);
        });
        Test("Highlight copy separates the reason, category and pack without inventing credits",()=>{
            var hit=new HighlightMatch("demo","Example","#FFFFFF",[]){Category="corruption-gamba",
                Reason="High quiver bonus.",Pack="DivineTrade · Community rules · 0.6.3.71",StrategyTitle="Guide author"};
            var copy=RuleText.HighlightCopy(hit);
            Equal("High quiver bonus.",copy.Reason);
            Equal(true,copy.Context.StartsWith("Corruption gamba · "));
            Equal("Rule pack · DivineTrade · Community rules",copy.Credit);
            Equal("",RuleText.HighlightCopy(hit with {Pack=""}).Credit);
            Equal("Example",RuleText.HighlightCopy(hit with {Reason=""}).Reason);
            var chance=RuleText.HighlightCopy(hit with {Category="chancing-base",Reason="Chance base for Astramentis"});
            Equal(true,chance.Reason.StartsWith(RuleText.Chance("Astramentis")+"\nCompare the price"));
            Equal(chance.Reason,RuleText.ChanceDescription(chance.Reason));
            var custom=RuleText.Chance("Mageblood")+". Compare normal Utility Belts.";
            Equal("Mageblood",RuleText.Target(custom));
            Equal(custom,RuleText.ChanceDescription(custom));
            Equal(true,chance.Reason.Contains("selling the base"));
            Equal("https://www.poe2wiki.net/wiki/Astramentis",RuleText.Parts(chance.Reason).Single(p=>p.Url!=null).Url);
        });
        Test("PoEAcademy starter includes seven linked chance bases",()=>{
            var draft=new CommunityRuleEditorDraft(DecemberStarter(),DecemberStarter());
            Equal(7,draft.Rules.Count(r=>(string?)r["category"]=="chancing-base"));
            foreach(var r in draft.Rules.Where(r=>(string?)r["category"]=="chancing-base"))
            {
                var reason=(string)r["reason"]!;
                Equal(reason,RuleText.Chance(RuleText.Target(reason)));
                Equal(true,RuleText.Parts(reason).Last().Url!=null);
            }
            Equal("https://www.poe2wiki.net/wiki/Astramentis",RuleText.Parts(RuleText.Chance("Astramentis")).Last().Url);
            Equal(false,RuleText.Allowed("https://www.poe2wiki.net.example.org/wiki/Test"));
            Equal(false,RuleText.Allowed("https://www.poe2wiki.net@other.org/wiki/Test"));
        });
    }
}
