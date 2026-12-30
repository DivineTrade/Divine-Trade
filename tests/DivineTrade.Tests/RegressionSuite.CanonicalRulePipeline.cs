// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void CanonicalRulePipeline()
    {



        Test("Trade flags preserve grouped exclusions and invert identified",()=>{
            var root=JsonNode.Parse("""[{"not":{"state":["Unidentified","Corrupted","Mirrored"]}}]""")!.AsArray();
            var group=root[0]!.AsObject();
            CommunityRuleEditorDraft.SetTradeFlag(root,group,"identified","false");
            Equal("Unidentified",root[1]!["state"]![0]!.GetValue<string>());
            CommunityRuleEditorDraft.SetTradeFlag(root,group,"corrupted","any");
            Equal("Mirrored",group["not"]!["state"]![0]!.GetValue<string>());
            CommunityRuleEditorDraft.SetTradeFlag(root,root[1]!.AsObject(),"identified","true");
            Equal("Unidentified",root[1]!["not"]!["state"]![0]!.GetValue<string>());
            CommunityRuleEditorDraft.SetTradeFlag(root,group,"mirrored","any");
            Equal(1,root.Count);
        });

        Test("canonical-only highlights reject v1 documents", () => {
            Throws<InvalidDataException>(() => ParseRules("""{"schemaVersion":1,"rules":[]}"""));
            Equal(2, ParseRules(CommunityPackText()).SchemaVersion);
        });

        Test("Rule editor generates bounded names and can test before writing the explanation",()=>{
            var draft=new CommunityRuleEditorDraft(CommunityPackText(),CommunityPackText());
            foreach(var r in draft.Rules)
            {
                var name=RuleText.Name(r,testTradeCatalog);
                Equal(true,name.Length is >0 and <=120);
                Equal(false,name.Contains(".stat_"));
            }
            var rule=draft.Rules.First(r=>r["title"]!.ToString()=="Chernobog's Gamba");
            Equal("Chernobog's Pillar",RuleText.Name(rule,testTradeCatalog));
            rule["reason"]="";rule["enabled"]=false;
            HighlightRules.Parse(draft.TestSnapshot(rule["id"]!.ToString()));
            Equal(false,(bool)rule["enabled"]!);
            Equal("",rule["reason"]!.ToString());
        });

        Test("Current bundle starts without update warnings and recognizes clipboard fixtures",()=>InTemp(dir=>{
            string path=Path.Combine(dir,"starter.json"), personal=Path.Combine(dir,"mine.json");
            File.WriteAllText(path,CommunityPackText());
            var store=new HighlightRuleStore(path,personal);
            var updates=new CommunityUpdates(store);
            updates.LoadInstalled();
            Equal<string?>(null,updates.Warning);
            Equal<string?>(null,store.Load().Warning);
            Equal(false,File.Exists(personal));
            var current=store.Load().Rules;
            Equal(true,Version.TryParse(current.PackVersion,out var v) && v.Revision>=0);
            var dagger=Parse(Fixture("community-dagger-plate-piercer.txt"));
            Equal("magic-plate-piercer-phys-speed",current.Evaluate(dagger,catalog:testTradeCatalog).Matches.Single().Id);
            Equal("magic-swords-melee-4",current.Evaluate(Parse(Fixture("community-sword-melee.txt")),catalog:testTradeCatalog).Matches.Single().Id);
            var tablet=Parse(Fixture("celestial-invocation.txt"));
            Equal(true,current.Evaluate(tablet,catalog:testTradeCatalog).Matches.Any(m=>m.Id=="abyss-depths-three"));
        }));
        Test("Canonical COUNT tests actual flat attack damage averages at both inclusive limits",()=>{
            foreach(var (damage,id) in new[]{("Physical","3032590688"),("Cold","4067062424"),("Fire","1573130764"),("Lightning","1754445556")})
            {
                var rule=ParseRules(PersonalCommunityPack("""{"count":{"min":1,"filters":[{"tradeStat":{"id":"explicit.stat_ID","min":10,"max":10}}]}}""".Replace("ID",id)));
                int Hits(int high)=>rule.Evaluate(Parse($"Item Class: Rings\nRarity: Rare\nDusk Grasp\nGold Ring\n--------\nItem Level: 80\n--------\n{{ Prefix Modifier \"Test\" (Tier: 1) }}\nAdds 4 to {high} {damage} Damage to Attacks")).Matches.Count;
                Equal(0,Hits(15)); Equal(1,Hits(16)); Equal(0,Hits(17)); Equal(0,Hits(3));
            }
        });
        Test("Canonical pseudo life uses whole-item values and fails closed without a calculator",()=>{
            var item=Parse(Fixture("storm-grip.txt"));
            var stats=PseudoStats.Load(Path.Combine(AppContext.BaseDirectory,"data","pseudo-stats.en.json"));
            const string condition="""{"tradeStat":{"id":"pseudo.pseudo_total_life","min":26}}""";
            var rule=ParseRules(PersonalCommunityPack(condition));
            Equal(0,rule.Evaluate(item).Matches.Count);
            Equal("pseudo:life",rule.Evaluate(item,pseudo:stats).Matches.Single().RowKeys.Single());
            Equal(0,ParseRules(PersonalCommunityPack(condition.Replace("26","27"))).Evaluate(item,pseudo:stats).Matches.Count);
            Throws<InvalidDataException>(()=>ParseRules(PersonalCommunityPack(condition.Replace("\"min\":26","\"kind\":\"Suffix\""))));
        });
        Test("Preview copy uses corrected weapon IDs without overwriting personal edits or files",()=>InTemp(dir=>{
            var baseline=Path.Combine(dir,"starter.json");
            var local=Path.Combine(dir,"personal.json");
            File.WriteAllText(baseline,CommunityPackText());
            var old=CommunityPackText().Replace(ParseRules(CommunityPackText()).PackVersion,"0.6.0-preview")
                .Replace("explicit.stat_210067635","explicit.stat_681332047");
            File.WriteAllText(local,old);
            var store=new HighlightRuleStore(baseline,local);
            var item=Parse(Fixture("community-dagger-plate-piercer.txt"));
            Equal("magic-plate-piercer-phys-speed",store.Load().Rules.Evaluate(item,catalog:testTradeCatalog).Matches.Single().Id);
            Equal(old,File.ReadAllText(local));
            Equal(old,store.ExportText());
            var custom=System.Text.Json.Nodes.JsonNode.Parse(old)!;
            var dagger=custom["rules"]!.AsArray().Single(r=>(string?)r!["id"]=="magic-plate-piercer-phys-speed")!;
            var speed=dagger["when"]!["all"]!.AsArray().Single(n=>(string?)n!["tradeStat"]?["id"]=="explicit.stat_681332047")!;
            speed["tradeStat"]!["min"]=35;
            File.WriteAllText(local,custom.ToJsonString());
            Equal(0,store.Load().Rules.Evaluate(item,catalog:testTradeCatalog).Matches.Count);
            Equal(true,store.EditorText().Contains("explicit.stat_681332047"));
        }));
        Test("A pseudo COUNT keeps the threshold through the query round trip",()=>{
            using var condition=JsonDocument.Parse("""{"count":{"min":1,"filters":[{"tradeStat":{"id":"pseudo.pseudo_total_life","min":26}}]}}""");
            var draft=RuleTradeSearch.Create(condition.RootElement,testTradeCatalog,"Standard","securable").Single().Draft;
            var query=Query(TradeFilters.Build(draft));
            var filter=query.GetProperty("stats").EnumerateArray().Single(g=>g.GetProperty("type").GetString()=="count").GetProperty("filters")[0];
            Equal("pseudo.pseudo_total_life",filter.GetProperty("id").GetString());
            Equal(26,filter.GetProperty("value").GetProperty("min").GetInt32());
        });
        Test("One catalog label across editor, rule name, preview, tooltip data and summary; query retains the ID",()=>{
            const string id="explicit.stat_210067635";
            const string label="#% increased Attack Speed (Local)";
            Equal(label,TradeStatCatalog.DisplayTextForId(testTradeCatalog,id));
            var node=System.Text.Json.Nodes.JsonNode.Parse("""{"tradeStat":{"id":"explicit.stat_210067635","min":20}}""")!.AsObject();
            var rule=new System.Text.Json.Nodes.JsonObject { ["when"]=node };
            var preview=RuleTradeSearch.Create(JsonSerializer.SerializeToElement(node),testTradeCatalog,"Standard","securable").Single();
            var link=TradeFilters.Build(preview.Draft);
            var hit=ParseRules(PersonalCommunityPack(node.ToJsonString())).Evaluate(Parse(Fixture("community-dagger-plate-piercer.txt"))).Matches.Single();
            foreach(var visible in new[]{RuleText.Name(rule,testTradeCatalog),CommunityRuleEditorDraft.DescribeCondition(node,testTradeCatalog),
                preview.Details.Single(),preview.Draft.Choices.Single().Row.Label,string.Join(" ",link.Summary),hit.Details.Single().Label})
            {
                Equal(true,visible.Contains(label));
                Equal(false,visible.Contains(id));
            }
            Equal("Variant 1 · "+label+" ≥ 20",TradeStatCatalog.DisplayTextForId(testTradeCatalog,"Variant 1 · "+id+" ≥ 20",embedded:true));
            Equal(true,link.Json.Contains(id));
            Equal(id,(string?)node["tradeStat"]!["id"]);
        });
        Test("Missing, pseudo and implicit modifiers have readable labels without exposing IDs",()=>{
            Equal("Choose a modifier",TradeStatCatalog.DisplayTextForId(null,""));
            Equal("Modifier catalog unavailable",TradeStatCatalog.DisplayTextForId(null,"explicit.stat_1"));
            Equal("Unknown modifier",TradeStatCatalog.DisplayTextForId(testTradeCatalog,"explicit.stat_999999999999"));
            foreach(var id in new[]{"pseudo.pseudo_total_life","implicit.stat_1964837119"})
            {
                var label=TradeStatCatalog.DisplayTextForId(testTradeCatalog,id);
                Equal(false,label.Contains(id));
                Equal(false,label=="Unknown modifier");
                Equal(true,label.Contains('['));
            }
        });
        Test("P0: Create rule and URL preserve Abyss uses and all eight COUNT entries",()=>{
            var text=CommunityPackText();
            using var pack=JsonDocument.Parse(text);
            var rule=pack.RootElement.GetProperty("rules").EnumerateArray().Single(r=>r.GetProperty("id").GetString()=="abyss-depths-three");
            var draft=RuleTradeSearch.Create(rule.GetProperty("when"),testTradeCatalog,"Standard","securable").First().Draft;
            var editor=new CommunityRuleEditorDraft(text,text);
            var item=Parse(Fixture("celestial-invocation.txt"));
            var id=new SearchRuleSeed(item,draft).AddTo(editor,out var missing);
            Equal(0,missing.Length);
            var when=editor.Rules.Single(n=>(string?)n["id"]==id)["when"]!;
            var imported=RuleSearchImport.Parse(TradeFilters.Build(draft).Url,testTradeCatalog);
            Equal(true,System.Text.Json.Nodes.JsonNode.DeepEquals(when,imported));
            var all=when["all"]!.AsArray();
            Equal(10,(int)all.Single(n=>n!["tabletUses"]!=null)!["tabletUses"]!["min"]!);
            var count=all.Single(n=>n!["count"]!=null)!["count"]!;
            Equal(3,(int)count["min"]!);
            Equal(8,count["filters"]!.AsArray().Count);
            _=editor.ValidatedText();
        });
        Test("Movement speed is transferable through the shared pseudo registry",()=>{
            using var node=JsonDocument.Parse("""{"tradeStat":{"id":"pseudo.pseudo_increased_movement_speed","min":20}}""");
            var draft=RuleTradeSearch.Create(node.RootElement,testTradeCatalog,"Standard","securable").Single().Draft;
            var link=TradeFilters.Build(draft);
            Equal("pseudo.pseudo_increased_movement_speed",(string?)RuleSearchImport.Parse(link.Url,testTradeCatalog)["all"]![0]!["tradeStat"]!["id"]);
        });
        Test("P0: shared analysis retains canonical hits and reuses observations",()=>{
            var rules=ParseRules(CommunityPackText());
            var stats=PseudoStats.Load(Path.Combine(AppContext.BaseDirectory,"data","pseudo-stats.en.json"));
            foreach(var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory,"fixtures"),"*.txt"))
            {
                if(!parser.TryParse(File.ReadAllText(file),out var it)||it==null)continue;
                var analysis=new ItemAnalysis(it,calculator.Calculate(it),testTradeCatalog,stats);
                Equal(true,ReferenceEquals(analysis.Canonical,analysis.Canonical));
                Equal(string.Join(",",rules.Evaluate(it,pseudo:stats).Matches.Select(m=>m.Id)),
                      string.Join(",",rules.Evaluate(analysis).Matches.Select(m=>m.Id)));
            }
        });
    }
}
