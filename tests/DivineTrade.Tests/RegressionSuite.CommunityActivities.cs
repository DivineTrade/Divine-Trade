// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void CommunityActivities()
    {
        Test("Warlord clipboard survives both entry fields, CRLF and trailing whitespace",()=>{
            var sample=string.Join(" \r\n",new[]{"Sell as is, or craft at your own risk:",
                "1. Greater Essence of Insulation.","2. Sinistral Necromancy + Ancient Rib.",
                "3. Reveal with Abyssal Echoes for flat Armour.",
                "4. Greater Exaltation + Greater Exalted Orb or Perfect Exalted Orb.",
                "5. Optional: Incurable Hide on a weak mod.","6. Raise quality with Armourer’s Scrap."})+"\r\n\r\n";
            var starter=CommunityPackText();
            var draft=new CommunityRuleEditorDraft(starter,starter);
            var id=draft.AddRule();
            var row=draft.Rules.Single(r=>(string?)r["id"]==id);
            row["category"]="crafting-base";
            foreach(var value in new[]{RuleText.CombineRecipe(sample,""),RuleText.CombineRecipe("",sample)})
            {
                row["reason"]=value;
                ParseRules(draft.ValidatedText());
                var (intro,steps)=RuleText.Recipe(value,"crafting-base");
                Equal("",intro);
                Equal(6,steps.Split('\n').Length);
                Equal(9,CraftGlossary.Recognize(steps).Count());
                Equal("Ancient Rib",CraftGlossary.Search("anc rib").First().Name);
            }
        });
        Test("Crafting text limits exclude separators and survive saving",()=>{
            var starter=CommunityPackText();
            var draft=new CommunityRuleEditorDraft(starter,starter);
            var id=draft.AddRule();
            var row=draft.Rules.Single(r=>(string?)r["id"]==id);
            row["category"]="crafting-base";
            var intro=new string('a',400);
            var steps=new string('x',299)+"\n"+new string('y',300);
            foreach(var text in new[]{intro,""})
            {
                var stored=RuleText.CombineRecipe(text,steps);
                row["reason"]=stored;
                ParseRules(draft.ValidatedText());
                Equal((text,steps),RuleText.Recipe(stored,"crafting-base"));
            }
            row["reason"]=RuleText.CombineRecipe(intro+"x",steps);
            Equal(true,draft.EditorError()?.Contains("400")==true);
            row["reason"]=RuleText.CombineRecipe(intro,steps+"x");
            Equal(true,draft.EditorError()?.Contains("600")==true);
        });
        Test("Crafting autocomplete, apostrophes, aliases and longest match",()=>{
            var split=RuleText.Recipe("Sell as is, or craft at your own risk: | 1. Ancient Rib | 2. Reveal.","crafting-base");
            Equal("",split.Intro);
            Equal("1. Ancient Rib\n2. Reveal.",split.Steps);
            Equal(("Reason","Step one\nStep two"),RuleText.Recipe(RuleText.CombineRecipe("Reason","Step one\nStep two"),"crafting-base"));
            Equal("Greater Iron Rune",CraftGlossary.Search("iron greater").First().Name);
            Equal("Ancient Rib|Omen of Abyssal Echoes|Xoph's Catalyst|Greater Iron Rune|Warlord Cuirass",
                string.Join("|",CraftGlossary.Recognize("Ancient Rib + Abyssal Echoes, Xoph’s Catalyst, Greater Iron Rune, Warlord Cuirass.").Select(x=>x.Term.Name)));
            Equal(0,CraftGlossary.Recognize("Ancient Ribbons").Count());
        });
        Test("Crafting steps survive editor save and pack validation",()=>{
            var starter=CommunityPackText();
            var draft=new CommunityRuleEditorDraft(starter,starter);
            var id=draft.AddRule();
            var reason=RuleText.StoreLines("Sell as is.\r\n1. Ancient Rib\r\n2. Reveal.");
            draft.Rules.Single(r=>(string?)r["id"]==id)["reason"]=reason;
            var saved=JsonNode.Parse(draft.ValidatedText())!["rules"]!.AsArray().Single(r=>(string?)r!["id"]==id)!;
            Equal("Sell as is.\n1. Ancient Rib\n2. Reveal.",RuleText.EditorLines((string)saved["reason"]!));
        });
        Test("Update feed rejects tampering, foreign keys, paths and bad packages",()=>{
            using var k=System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
            using var other=System.Security.Cryptography.ECDsa.Create();
            byte[] data=[1,2,3];
            var key=Convert.ToBase64String(k.ExportSubjectPublicKeyInfo());
            var sig=k.SignData(data,System.Security.Cryptography.HashAlgorithmName.SHA256);
            UpdateTrust.Verify(key,data,sig);
            Throws<InvalidDataException>(()=>UpdateTrust.Verify(key,[1,2,4],sig));
            Throws<InvalidDataException>(()=>UpdateTrust.Verify(Convert.ToBase64String(other.ExportSubjectPublicKeyInfo()),data,sig));
            var hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));
            UpdateTrust.CheckMetadata("DivineTrade","DivineTrade-0.6.4-full.nupkg",hash,3);
            Throws<InvalidDataException>(()=>UpdateTrust.CheckMetadata("DivineTrade","../bad.nupkg",hash,3));
            UpdateTrust.VerifyPackage(new MemoryStream(data),hash,3);
            Throws<InvalidDataException>(()=>UpdateTrust.VerifyPackage(new MemoryStream([1,2,4]),hash,3));
            Throws<InvalidDataException>(()=>UpdateTrust.VerifyPackage(new MemoryStream(data),hash,4));
        });
        Test("Update preferences are independent and survive saving",()=>{
            var fresh=new PriceCheckSettings("Standard");
            Equal(true,fresh.AutoUpdateApp && fresh.AutoUpdateRules);
            var saved=fresh with { AutoUpdateApp=false, SetupComplete=true };
            var read=JsonSerializer.Deserialize<PriceCheckSettings>(JsonSerializer.Serialize(saved))!;
            Equal(true,!read.AutoUpdateApp && read.AutoUpdateRules && read.SetupComplete);
        });
        Test("Quick setup preserves preferences and the profile across sessions",()=>{
            var initial=new PriceCheckSettings("Standard") {AutoSearchEndgame=true};
            Equal(false,initial.SetupComplete);
            Equal(false,initial.SaveSearchHistory);
            Equal(0,new ChatHotkeySettings().HideoutKey);
            var saved=initial with {SetupComplete=true,ContributorName="Exile",ContributorKey=Guid.NewGuid(),ManualMinimumPercent=85};
            var copy=JsonSerializer.Deserialize<PriceCheckSettings>(JsonSerializer.Serialize(saved))!;
            Equal(true,copy.IsValid() && copy.AutoSearchEndgame && copy.SetupComplete);
            var starter=CommunityPackText();
            var draft=new CommunityRuleEditorDraft(starter,starter){ContributorKey=copy.ContributorKey};
            var id=draft.AddRule();
            var anonymous=draft.Rules.Single(r=>(string?)r["id"]==id);
            Equal(false,anonymous.ContainsKey("creatorId"));
            Equal(false,draft.Creators.Any(c=>c.Name=="Exile"));
            Equal(false,draft.HasDefault(id));
            var shared=draft.ShareRule(id);
            var body=Uri.UnescapeDataString(RuleProposal.Create(shared)!.Url.Split("&body=")[1]);
            Equal(true,body.Contains("Contributor: Anonymous"));
            Equal(false,JsonNode.Parse(shared)!["rules"]![0]!.AsObject().ContainsKey("creatorId"));
            Throws<InvalidDataException>(()=>RuleProposal.ReadBody("no rule"));
        });
        Test("Proposal carries one disabled rule and explicitly chosen unverified credit",()=>{
            var starter=CommunityPackText();
            var draft=new CommunityRuleEditorDraft(starter,starter);
            var id=draft.AddRule();
            string author=draft.SaveCreator(null,"My Exile",new Dictionary<string,string>());
            draft.Rules.Single(r=>(string?)r["id"]==id)["creatorId"]=author;
            var other=draft.AddRule();
            Equal(false,draft.Rules.Single(r=>(string?)r["id"]==other).ContainsKey("creatorId"));
            Equal(1,draft.Creators.Count(c=>c.Name=="My Exile"));
            var json=draft.ShareRule(id);
            var link=RuleProposal.Create(json)!;
            Equal(true,link.Allowed());
            Equal(false,(link with {Url=link.Url+"&labels=approved"}).Allowed());
            var body=Uri.UnescapeDataString(link.Url.Split("&body=")[1]);
            Equal(true,body.Contains("Contributor: My Exile") && body.Contains("attribution is not authenticated"));
            Equal(true,System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(json),System.Text.Json.Nodes.JsonNode.Parse(RuleProposal.ReadBody(body))));
            var target=new CommunityRuleEditorDraft(starter,starter);
            var added=target.AddSharedRule(RuleProposal.ReadBody(body));
            var rule=target.Rules.Single(r=>(string?)r["id"]==added);
            Equal(false,(bool)rule["enabled"]!);
            Equal("My Exile",target.Creators.Single(c=>c.Id==(string?)rule["creatorId"]).Name);
            Equal(true,RuleProposal.Create(json.Replace("New rule",new string('x',7000)))==null);
        });
        Test("Widowhail separates corruption candidates from high rolls",()=>{
            var pack=ParseRules(DecemberStarter());
            foreach(var roll in new[]{224,226,238,240})
            {
                var item=UniqueRollItem("Bows","Widowhail","Crude Bow",$"{{ Unique Modifier }}\n{roll}(150-250)% increased bonuses gained from Equipped Quiver");
                var hits=pack.Evaluate(item).Matches;
                Equal(roll>=225,hits.Any(h=>h.Id=="gamba-widowhail"));
                Equal(roll>=240,hits.Any(h=>h.Id=="unique-roll-widowhail"));
            }
        });
        Test("README example: current Abyss rule needs ten uses, Depths and three supporting mods",()=>{
            var pack=ParseRules(CommunityPackText());
            var raw=Fixture("celestial-invocation.txt");
            bool Matches(string text) => pack.Evaluate(GameCatalogs.Default.Analyze(Parse(text)))
                .Matches.Any(hit=>hit.Id=="abyss-depths-three");
            Equal(true,Matches(raw));
            Equal(false,Matches(raw.Replace("10 uses","9 uses")));
            Equal(false,Matches(raw.Replace("increased Effectiveness","increased Accuracy")));
            Equal(false,Matches(raw.Replace("Abyssal Depths","Other Area")));
        });
        Test("Celestial Invocation has a single starter match and a reversible personal watchlist",()=>{
            var raw=Fixture("celestial-invocation.txt");
            var starter=DecemberStarter();
            var pack=ParseRules(starter);
            var hit=pack.Evaluate(Parse(raw)).Matches.Single();
            Equal("abyss-depths-three",hit.Id);
            Equal(true,hit.StrategyUrl is null);
            foreach(var variant in new[]{raw.Replace("10 uses","9 uses"),raw.Replace("increased Effectiveness","increased Accuracy"),raw.Replace("Abyssal Depths","Other Area")})
                Equal(false,pack.Evaluate(Parse(variant)).Matches.Any(h=>h.Id==hit.Id));
            var draft=new CommunityRuleEditorDraft(starter,starter);
            const string watch="personal-31b6ea9637634a5b80e854b53423a9c1";
            var rule=draft.Rules.Single(r=>(string?)r["id"]==watch);
            Equal(false,(bool)rule["enabled"]!);
            rule["enabled"]=true;
            Equal(true,ParseRules(draft.ValidatedText()).Evaluate(Parse(raw.Replace("10 uses","9 uses"))).Matches.Any(h=>h.Id==watch));
        });
        Test("226 Widowhail selects Vaal animation and supports silent replay after automatic suppression",()=>{
            var item=UniqueRollItem("Bows","Widowhail","Crude Bow","{ Unique Modifier }\n226(150-250)% increased bonuses gained from Equipped Quiver");
            var pack=ParseRules(CommunityPackText());
            var hits=pack.Evaluate(item);
            var animated=HighlightFeedbackGate.Animation(hits,true)!;
            Equal("gamba-widowhail",animated.Id);
            Equal("vaal",HighlightCategories.All[animated.Category].Icon);
            Equal(false,HighlightCategories.All[animated.Category].Glyph=="☻");
            var gate=new HighlightFeedbackGate();
            Equal(true,gate.TryTrigger(item.RawText,animated.Category,true,true));
            Equal(false,gate.TryTrigger(item.RawText,animated.Category,true,true));
            Equal(animated,HighlightFeedbackGate.Animation(hits,true));
            Equal(false,gate.TryTrigger(item.RawText,animated.Category,true,true));
            Equal(true,gate.TryTrigger(item.RawText,animated.Category,true,false));
            Equal(true,HighlightFeedbackGate.Animation(hits,false)==null);
            Equal(true,HighlightFeedbackGate.Animation(pack.Evaluate(item with { States=["Corrupted"] }),true)==null);
        });
        Test("corruption category excludes corrupted and unknown states without per-rule gates",()=>{
            var item=UniqueRollItem("Bows","Widowhail","Crude Bow","{ Unique Modifier }\n235(150-250)% increased bonuses gained from Equipped Quiver");
            var pack=ParseRules(PersonalCommunityPack("""{"uniqueName":["Widowhail"]}""").Replace("mod-combination","corruption-gamba"));
            Equal(true,pack.Evaluate(item).Matches.Single().RequiresUncorrupted);
            foreach(var state in new[]{"Corrupted","Twice Corrupted","Mirrored","Unmodifiable","Sanctified","Unidentified"})
                Equal(0,pack.Evaluate(item with { States=[state] }).Matches.Count);
            Equal(0,pack.Evaluate(item with {Properties=[]}).Matches.Count);
        });
        Test("global settings move once across leagues without moving versioned rules",()=>InTemp(root=>{
            var old=Path.Combine(root,"1.0");
            Directory.CreateDirectory(old);
            foreach(var name in new[]{"settings.json","chat-hotkeys.json","price-check-settings.json","community-rules.json",".migration-complete","community-rules.json.previous.json"})
                File.WriteAllText(Path.Combine(old,name),name);
            var shared=InspectorSettings.PrepareSettings(root);
            foreach(var name in new[]{"settings.json","chat-hotkeys.json","price-check-settings.json"})
            {
                Equal(name,File.ReadAllText(Path.Combine(shared,name)));
                Equal(false,File.Exists(Path.Combine(old,name)));
            }
            Equal(3,Directory.GetFiles(old).Length);
            File.WriteAllText(Path.Combine(old,"settings.json"),"older");
            InspectorSettings.PrepareSettings(root);
            Equal("settings.json",File.ReadAllText(Path.Combine(shared,"settings.json")));
            Equal("older",File.ReadAllText(Path.Combine(old,"settings.json")));
            var path=Path.Combine(shared,"price-check-settings.json");
            var first=new PriceCheckSettings("Standard"){HighlightVolumePercent=31};
            first.Save(path);
            (first with {League="Hardcore"}).Save(path);
            var loaded=PriceCheckSettings.Load(path,"Standard",out var warning);
            Equal<string?>(null,warning);
            Equal("Hardcore",loaded.League);
            Equal(31,loaded.HighlightVolumePercent);
        }));
        Test("personal settings migrate once, preserve existing preferences and isolate game versions",()=>InTemp(dir=>{
            var legacy=Path.Combine(dir,"appdata");
            Directory.CreateDirectory(legacy);
            var dest=Path.Combine(dir,"My Games","Path of Exile 2","Divine Trade","1.0");
            Directory.CreateDirectory(dest);
            File.WriteAllText(Path.Combine(dest,"settings.json"),"keep");
            foreach(var file in new[]{"settings.json","community-rules.json","pricing-budget.json"})File.WriteAllText(Path.Combine(legacy,file),"legacy");
            Equal(dest,InspectorSettings.PrepareDirectory(dir,legacy,"1.0"));
            Equal("keep",File.ReadAllText(Path.Combine(dest,"settings.json")));
            Equal(false,File.Exists(Path.Combine(dest,"pricing-budget.json")));
            Equal("legacy",File.ReadAllText(Path.Combine(dest,"community-rules.json")));
            File.Delete(Path.Combine(dest,"community-rules.json"));
            InspectorSettings.PrepareDirectory(dir,legacy,"1.0");
            Equal(false,File.Exists(Path.Combine(dest,"community-rules.json")));
            Equal(true,File.Exists(Path.Combine(legacy,"community-rules.json")));
            var next=InspectorSettings.PrepareDirectory(dir,legacy,"1.1");
            Equal(0,Directory.GetFiles(next).Length);
            Throws<InvalidDataException>(()=>InspectorSettings.PrepareDirectory(dir,legacy,"../foo"));
        }));
        Test("A B A and repeated searches count once per inspection",()=>InTemp(dir=>{
            var history=new SearchHistory(Path.Combine(dir,"history.json"));
            var first=new InspectionSearches(history);
            const string a="""{"a":1,"b":2}""";
            first.Complete("A",a);first.Complete("A",a);first.Complete("A","{}");
            first.Complete("A","""{"b":2,"a":1}""");
            Equal(false,history.Suggest("A",a));
            new InspectionSearches(history).Complete("A",a);
            Equal(true,history.Suggest("A",a));Equal(false,history.Suggest("A","{}"));
            history.Record("A",a,true);
            new InspectionSearches(history).Complete("A",a);Equal(false,history.Suggest("A",a));
        }));
        Test("Single-rule sharing excludes unrelated data and imports without replacing personal rules",()=>{
            var starter=CommunityPackText();
            var sender=new CommunityRuleEditorDraft(starter,starter);
            var author=sender.SaveCreator(null,"Example guide author",new Dictionary<string,string>());
            sender.SaveCreator(null,"Private profile",new Dictionary<string,string>());
            sender.AddGuide("abyss-depths-three","Example guide","https://www.youtube.com/watch?v=example",author);
            Throws<InvalidDataException>(()=>sender.AddGuide("abyss-depths-three","Invalid","https://bad.example/test",author));
            var shared=sender.ShareRule("abyss-depths-three");
            Equal(1,ParseRules(shared).Count);
            Equal(true,shared.Contains("Example guide author"));
            Equal(false,shared.Contains("Private profile") || shared.Contains("pilot-expedition") || shared.Contains("grand-expedition-full-juice"));
            var receiver=new CommunityRuleEditorDraft(starter,starter);
            var id=receiver.AddSharedRule(shared);
            Equal(false,id=="abyss-depths-three");
            Equal(StarterCount()+1,ParseRules(receiver.ValidatedText()).Count);
            Equal(false,(bool)receiver.Rules.Single(r=>(string?)r["id"]==id)["enabled"]!);
            var prior=receiver.ValidatedText();
            Throws<InvalidDataException>(()=>receiver.AddSharedRule(starter));
            Equal(prior,receiver.ValidatedText());
        });
        Test("Link and unlink guides without deleting shared definitions or changing other rules",()=>{
            var starter=CommunityPackText();
            var draft=new CommunityRuleEditorDraft(starter,starter);
            var id="rare-staff-spell-lightning-cast";
            var guide=draft.Guides.First();
            var before=draft.LinkedGuides(id).Select(g=>g.Id).ToArray();
            var all=draft.Guides.Length;
            draft.SetGuideLinked(id,guide.Id,true);
            Equal(true,draft.LinkedGuides(id).Any(g=>g.Id==guide.Id));
            var once=draft.ValidatedText();
            draft.SetGuideLinked(id,guide.Id,true);
            Equal(once,draft.ValidatedText());
            Equal(true,draft.ShareRule(id).Contains(guide.Id));
            draft.SetGuideLinked(id,guide.Id,false);
            Equal(all,draft.Guides.Length);
            Equal(false,draft.LinkedGuides(id).Any(g=>g.Id==guide.Id));
            Equal(string.Join(",",before.Where(x=>x!=guide.Id)),string.Join(",",draft.LinkedGuides(id).Select(g=>g.Id)));
            Throws<InvalidDataException>(()=>draft.SetGuideLinked(id,"missing",true));
            var legacy=draft.Rules.First(r=>r["strategyId"]!=null);
            var legacyId=(string)legacy["id"]!;
            var legacyGuide=(string)legacy["strategyId"]!;
            draft.SetGuideLinked(legacyId,legacyGuide,true);
            Equal(legacyGuide,(string)legacy["strategyId"]!);
            draft.SetGuideLinked(legacyId,legacyGuide,false);
            Equal(false,draft.LinkedGuides(legacyId).Any(g=>g.Id==legacyGuide));
            Equal(all,draft.Guides.Length);
            draft.ValidatedText();
        });
        Test("Bundled creator credit remains readable in a GitHub proposal",()=>{
            var starter=CommunityPackText();
            var draft=new CommunityRuleEditorDraft(starter,starter);
            var id="rare-staff-spell-lightning-cast";
            var rule=draft.Rules.Single(r=>(string?)r["id"]==id);
            rule["creatorId"]="poeacademy";
            var shared=draft.ShareRule(id);
            var link=RuleProposal.Create(shared)!;
            var body=Uri.UnescapeDataString(link.Url.Split("&body=")[1]);
            Equal(true,body.Contains("Contributor: PoEAcademy"));
            var target=new CommunityRuleEditorDraft(starter,starter);
            var added=target.AddSharedRule(RuleProposal.ReadBody(body));
            Equal(false,(bool)target.Rules.Single(r=>(string?)r["id"]==added)["enabled"]!);
        });
        Test("Rule and guide league windows have independent inclusive starts and exclusive ends",()=>{
            var item=Parse(Fixture("community-dagger-plate-piercer.txt"));
            var data=System.Text.Json.Nodes.JsonNode.Parse(CommunityPackText())!;
            var rule=data["rules"]![0]!;
            rule["strategyId"]="grand-expedition-full-juice";
            rule["validity"]=JsonSerializer.SerializeToNode(new {league="Test",startUtc="2026-01-01T18:00:00Z",days=14});
            data["strategies"]![0]!["validity"]=JsonSerializer.SerializeToNode(new {league="Test",startUtc="2026-01-01T18:00:00Z",days=7});
            var start=DateTimeOffset.Parse("2026-01-01T18:00:00Z");
            var rules=ParseRules(data.ToJsonString());
            Equal(0,rules.Evaluate(item,"Other",start).Matches.Count);
            Equal(0,rules.Evaluate(item,"Test",start.AddTicks(-1)).Matches.Count);
            Equal(1,rules.Evaluate(item,"Test",start).Matches.Single().Guides.Length);
            Equal(0,rules.Evaluate(item,"Test",start.AddDays(7)).Matches.Single().Guides.Length);
            Equal(0,rules.Evaluate(item,"Test",start.AddDays(14)).Matches.Count);
            rule["validity"]!.AsObject().Remove("startUtc");
            Throws<InvalidDataException>(()=>ParseRules(data.ToJsonString()));
            rule["validity"]!.AsObject().Remove("days");
            Equal(1,ParseRules(data.ToJsonString()).Evaluate(item,"Test",start.AddDays(90)).Matches.Count);
        });
        Test("One search serves multiple guides, sorted once, independently of rule credit",()=>{
            var pack=System.Text.Json.Nodes.JsonNode.Parse(CommunityPackText())!;
            var guides=pack["strategies"]!.AsArray();
            var extra=guides[0]!.DeepClone();
            extra["title"]="Abyss mapping";
            extra["id"]="abyss-example";
            extra["creatorId"]="poeacademy";
            guides.Add(extra);
            var rule=pack["rules"]![0]!;
            rule["strategyIds"]=new System.Text.Json.Nodes.JsonArray("grand-expedition-full-juice","abyss-example");
            rule["creatorId"]="fubgun";
            var hit=ParseRules(pack.ToJsonString()).Evaluate(Parse(Fixture("community-dagger-plate-piercer.txt"))).Matches.Single();
            Equal("Abyss mapping – PoEAcademy",hit.Guides.First().Label);
            Equal("Fubgun",hit.Creator!.Name);
            Equal(2,StrategyGuide.Sorted(hit.Guides.Concat(hit.Guides)).Length);
            rule["strategyIds"]!.AsArray().Add("abyss-example");
            Throws<InvalidDataException>(()=>ParseRules(pack.ToJsonString()));
            rule.AsObject().Remove("strategyIds");
            rule["strategyId"]="abyss-example";
            Equal(1,ParseRules(pack.ToJsonString()).Evaluate(Parse(Fixture("community-dagger-plate-piercer.txt"))).Matches.Single().Guides.Length);
            rule["strategyId"]="missing";
            Throws<InvalidDataException>(()=>ParseRules(pack.ToJsonString()));
        });
        Test("Independent community releases are staged, monotonic and recoverable",()=>InTemp(dir=>{
            string path=Path.Combine(dir,"defaults.json"),personal=Path.Combine(dir,"mine.json");
            File.WriteAllText(path,CommunityPackText());
            var store=new HighlightRuleStore(path,personal);
            var updates=new CommunityUpdates(store);
            var draft=new CommunityRuleEditorDraft(CommunityPackText(),CommunityPackText());
            draft.Rules.First()["enabled"]=false;
            var mine=draft.ValidatedText();
            File.WriteAllText(personal,mine);
            MemoryStream Blob(string version,string game="1.0"){
                var pack=System.Text.Json.Nodes.JsonNode.Parse(CommunityPackText())!;
                pack["packVersion"]=version;
                pack["gameVersion"]=game;
                var profiles=draft.Creators.Select(c=>new {id=c.Id,name=c.Name,links=c.Links});
                return new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new {format=1,profiles,pack}));
            }
            Throws<InvalidDataException>(()=>updates.Stage(Blob("2099.1.1.1","other")));
            Equal(true,updates.Stage(Blob("2099.1.1.1")));
            Equal(false,updates.Stage(Blob("2099.1.1.1")));
            Equal(true,updates.Stage(Blob("2099.1.1.2")));
            Equal(CommunityPackText(),store.DefaultText());
            updates.LoadInstalled();
            Equal("2099.1.1.2",ParseRules(store.DefaultText()).PackVersion);
            File.WriteAllText(personal+".update.json","{");
            var restart=new HighlightRuleStore(path,personal);
            var recovery=new CommunityUpdates(restart);
            recovery.LoadInstalled();
            Equal("2099.1.1.1",ParseRules(restart.DefaultText()).PackVersion);
            Equal(true,recovery.Warning!=null);
            Equal(true,restart.Load().IsPersonal);
            Equal(mine,File.ReadAllText(personal));
        }));
        Test("Wiki link preview separates articles from blocked targets",()=>{
            var parts=RuleText.ParseLinks("[Orb](https://poe2wiki.net/wiki/Orb_(currency)#Uses) and [Fake](https://poe2wiki.net.evil.org/wiki/X)").ToArray();
            Equal(3,parts.Length);
            Equal("https://poe2wiki.net/wiki/Orb_(currency)#Uses",parts[0].Url);
            Equal(true,parts[2].Blocked);
            Equal(true,parts[2].Url==null);
            Equal(true,RuleText.Allowed("https://www.poe2wiki.net/wiki/Atziri%27s_Disdain"));
            foreach(var url in new[]{"http://poe2wiki.net/wiki/X","https://poe2wiki.net:444/wiki/X",
                "https://user@poe2wiki.net/wiki/X","https://poe2wiki.net/wiki/","https://poe2wiki.net/login",
                "https://poe2wiki.net/wiki/Special:Redirect","https://poe2wiki.net/wiki/A?redirect=1",
                "https://poe2wiki.net/wiki/%2e%2e/wiki/X","https://poe2wiki.net/wiki/A%0A",
                "https://poe2wiki.net/wiki/%252fX","file:///tmp/test","javascript:alert(1)"})
                Equal(false,RuleText.Allowed(url));
        });
        Test("External links block before prompting and respect cancellation and browser errors",()=>{
            int prompts=0,opens=0;
            var link=new ExternalLink(LinkKind.Wiki,"https://www.poe2wiki.net/wiki/Orb_of_Chance");
            Equal(LinkResult.Blocked,(link with {Kind=LinkKind.Trade}).Open(_=>{prompts++;return true;},_=>opens++));
            Equal(0,prompts);
            Equal(LinkResult.Cancelled,link.Open(_=>{prompts++;return false;},_=>opens++));
            Equal(0,opens);
            Equal(LinkResult.Opened,link.Open(l=>{prompts++;return l==link;},url=>{Equal(link.Url,url);opens++;}));
            Equal(2,prompts);
            Equal(1,opens);
            Equal(LinkResult.Failed,link.Open(_=>true,_=>throw new InvalidOperationException()));
        });
        Test("Guide, contributor and GitHub destinations require confirmation and match their purpose",()=>{
            foreach(var link in new[]{
                new ExternalLink(LinkKind.Creator,"https://www.youtube.com/c/PoEAcademy","YouTube"),
                new ExternalLink(LinkKind.Guide,"https://www.youtube.com/watch?v=dhq32DLp5wM&t=106s"),
                new ExternalLink(LinkKind.Guide,"https://maxroll.gg/poe2/currency/abc"),
                new ExternalLink(LinkKind.Proposal,"https://github.com/org/repo/issues/new?template=community-rule.yml")})
                Equal(LinkResult.Cancelled,link.Open(_=>false,_=>throw new Exception()));
            Equal(false,new ExternalLink(LinkKind.Guide,"https://www.youtube.com/redirect?q=abc").Allowed());
            Equal(false,new ExternalLink(LinkKind.Proposal,"https://github.com/org/repo/issues/new?body=secret").Allowed());
        });
        Test("Trade and economy links open directly only on recognized paths",()=>{
            foreach(var link in new[]{
                new ExternalLink(LinkKind.Trade,"https://pathofexile2.com/trade/search/poe2/Conquerors%20of%20Wraeclast/H4sI-a_B"),
                new ExternalLink(LinkKind.Trade,"https://www.pathofexile.com/trade2/search/poe2/Standard/abc%3D"),
                new ExternalLink(LinkKind.Economy,"https://poe.ninja/poe2/economy/standard/omens"),
                new ExternalLink(LinkKind.Economy,"https://poe.ninja/poe2/economy/standard/omens/omen-of-abyssal-echoes")})
                Equal(LinkResult.Opened,link.Open(_=>throw new Exception(),url=>Equal(link.Url,url)));
            Equal(false,new ExternalLink(LinkKind.Economy,"https://poe.ninja/redirect").Allowed());
            Equal(false,new ExternalLink(LinkKind.Trade,"https://www.pathofexile.com/login").Allowed());
        });
    }
}
