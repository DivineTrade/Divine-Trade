// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void SmartDefaultsAndReport(string[] args)
    {
        {
            var profile=SmartProfiles.Read(Path.Combine(AppContext.BaseDirectory,"data","smart-filter-defaults.json"));
            var layers=new SmartFilterLayers(profile,null,null,"");
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            TradeDraft Inspect68(ParsedItem it,bool hit=false,SmartFilterProfile? personal=null)
            {
                var d=calculator.Calculate(it);
                var plan=new InspectionDefaults(it,d,90,layers with {Personal=personal},hit);
                var rows=TradeFilters.Rows(it,d,pseudo.Calculate(it),TradeMode.Category,null,catalog).ToList();
                plan.PrepareRows(rows,catalog);
                var choices=rows.Select(r=>{
                    var group=r.Key.StartsWith("mod:")?it.Modifiers[int.Parse(r.Key.Split(':')[1])]:null;
                    return new TradeFilterChoice(r,r.DefaultSelected,TradeFilters.SuggestedMinimum(r,90),"",r.Option??"",
                        CanonicalStatResolver.Resolve(catalog,r,group,it).Id??"");
                }).ToArray();
                var draft=new TradeDraft("Example League","securable",plan.Corruption("any"),plan.Select(choices,calculator.EstimateAtTwentyQuality(it,d)))
                    {Extra=plan.Properties(TradeOptions.Detect(it,d)).Values.ToArray()};
                Equal(0,TradeFilters.Build(draft).Warnings.Count);
                return draft;
            }
            if(args is ["--launch-report",var reportPath])
            {
                var starterRules=ParseRules(CommunityPackText());
                var reports=new List<object>();
                void RecordLaunchCase(string source,string raw)
                {
                    try
                    {
                        var it=Parse(raw);
                        var hits=starterRules.Evaluate(it).Matches;
                        var draft=Inspect68(it,hits.Count>0);
                        if(it.TabletUses!=null)
                            draft=draft with {Choices=CommunitySearchSelection.TabletRolls(it,draft.Choices)};
                        var link=TradeFilters.Build(draft);
                        reports.Add(new {source, matches=hits.Select(h=>h.Id).ToArray(),
                            selected=draft.Choices.Where(c=>c.Selected).Select(c=>new {c.Row.Key,c.TradeId,c.Minimum}).ToArray(),
                            query=JsonDocument.Parse(link.Json).RootElement.Clone(),link.Warnings});
                    }
                    catch(Exception ex)
                    {
                        reports.Add(new {source,error=ex.Message});
                        Environment.ExitCode=1;
                    }
                }
                foreach(var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory,"fixtures"),"*.txt").Order())
                    RecordLaunchCase(Path.GetFileName(file),File.ReadAllText(file));
                foreach(var value in new[]{226,238,240})
                    RecordLaunchCase($"synthetic-widowhail-{value}",UniqueRollItem("Bows","Widowhail","Crude Bow",$"{{ Unique Modifier }}\n{value}(150-250)% increased bonuses gained from Equipped Quiver").RawText);
                File.WriteAllText(reportPath,JsonSerializer.Serialize(reports,new JsonSerializerOptions{WriteIndented=true}));
            }
            Test("Compact amulet inspection keeps original mods and selected pseudo rows",()=>{
                var item=Parse(Fixture("sol-charm-amulet-crit.txt"));
                Equal(false,InspectionLayout.StartsInBaseMode(item));
                var draft=Inspect68(item);
                var rows=draft.Choices.Select(c=>new InspectionRow(c.Row,c.Row.Key.StartsWith("mod:")?
                    item.Modifiers[int.Parse(c.Row.Key.Split(':')[1])]:null,c.Selected,false,!TradeFilters.NeedsTradeId(c))).ToArray();
                var hidden=InspectionLayout.HiddenInCompact(InspectionLayout.Kind(item),rows);
                Equal(true,rows.Any(r=>r.Row.Field==TradeField.ExactStat && !hidden.Contains(r.Row.Key)));
                Equal(false,rows.Any(r=>r.Selected && r.Row.Field==TradeField.PseudoStat && hidden.Contains(r.Row.Key)));
            });
            Test("Storm Grip: six item lines, only elemental sum selected, separate derived life",()=>{
                var ring=Parse(Fixture("storm-grip.txt"));
                var draft=Inspect68(ring);
                Equal(6,draft.Choices.Count(c=>c.Row.Field==TradeField.ExactStat));
                Equal(26m,draft.Choices.Single(c=>c.Row.Key=="pseudo:life").Row.Actual);
                Equal(39m,draft.Choices.Single(c=>c.Row.Key=="pseudo:attribute-sum").Row.Actual);
                var selected=draft.Choices.Single(c=>c.Selected && c.Row.IsStat);
                Equal("pseudo:ele-res-sum",selected.Row.Key);
                Equal("33",selected.Minimum);
                Equal(true,ComparisonSummary.Parts(draft).Contains("Ele Res ≥ 33"));
                Equal(false,ComparisonSummary.Parts(draft).Any(x=>x.StartsWith("Life")));
            });
            var tabletRules=ParseRules(DecemberStarter());
            Test("Celestial Invocation compares actual tablet rolls independently of the strategy",()=>{
                var item=Parse(Fixture("celestial-invocation.txt"));
                var draft=Inspect68(item,true);
                var choices=CommunitySearchSelection.TabletRolls(item,draft.Choices);
                var link=TradeFilters.Build(draft with {Choices=choices});
                var query=Query(link);
                Equal("Abyss Tablet",query.GetProperty("type").GetString());
                var group=query.GetProperty("stats").EnumerateArray().Single();
                Equal("and",group.GetProperty("type").GetString());
                Equal("pseudo.pseudo_number_of_uses_remaining=10,explicit.stat_2065500219=11,explicit.stat_3793155082=31,explicit.stat_2722831300=16,explicit.stat_1710200734=24",
                    string.Join(",",group.GetProperty("filters").EnumerateArray().Select(f=>f.GetProperty("id").GetString()+"="+f.GetProperty("value").GetProperty("min").GetInt32())));
                Equal(0,link.Warnings.Count);
                Equal("10,11,16,24,31",string.Join(",",choices.Where(c=>c.Selected && c.Row.IsStat).Select(c=>c.Minimum).Order()));
                var preset=CommunitySearchSelection.TabletPresets(item,tabletRules.Evaluate(item)).First(p=>p.Matches.Single().Comparison!=null);
                var comparison=preset.Matches.Single().Comparison!;
                Equal(3,comparison.Minimum);
                Equal(8,comparison.Options.Length);
                var strategy=TradeFilters.Build(draft with {
                    Choices=CommunitySearchSelection.Apply(draft.Choices,preset,90),CountGroup=comparison.Resolve(catalog)});
                Equal(0,strategy.Warnings.Count);
                var count=Query(strategy).GetProperty("stats").EnumerateArray().Single(x=>x.GetProperty("type").GetString()=="count");
                Equal(3,count.GetProperty("value").GetProperty("min").GetInt32());
                Equal(8,count.GetProperty("filters").GetArrayLength());
            });
            using(var samples=JsonDocument.Parse(Fixture("normalized/tablet-strategies.json")))
            foreach(var sample in samples.RootElement.EnumerateArray())
            {
                Test("Tablet strategy to trade query: "+sample.GetProperty("name").GetString(),()=>{
                    var raw=sample.GetProperty("clipboard").GetString()!;
                    var item=Parse(raw);
                    var expected=sample.GetProperty("expected").EnumerateArray().Select(x=>x.GetString()!).Order().ToArray();
                    var matches=tabletRules.Evaluate(item);
                    Equal(string.Join(",",expected),string.Join(",",matches.Matches.Select(x=>x.Id).Order()));
                    if(raw.Contains("1 additional random Modifier"))
                        Equal(matches.Matches.Count,tabletRules.Evaluate(Parse(raw.Replace("1 additional random Modifier","1 additional random Modifiers"))).Matches.Count);
                    var presets=CommunitySearchSelection.TabletPresets(item,matches);
                    Equal(expected.Length,presets.Length);
                    foreach(var preset in presets)
                    {
                        var draft=Inspect68(item,true);
                        var choices=CommunitySearchSelection.Apply(draft.Choices,preset,90);
                        var hit=preset.Matches.Single();
                        var link=TradeFilters.Build(draft with {Choices=choices,CountGroup=hit.Comparison?.Resolve(catalog)});
                        Equal(0,link.Warnings.Count);
                        if(hit.Id=="abyss-depths-three")
                        {
                            var expectedQuery=sample.GetProperty("query");
                            if(!System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(expectedQuery.GetRawText()),
                                System.Text.Json.Nodes.JsonNode.Parse(Query(link).GetRawText())))
                                throw new Exception("Different from supplied trade query: "+link.Json);
                            continue;
                        }
                        if(!hit.Id.StartsWith("personal-"))Equal(true,hit.StrategyUrl!=null);
                        Equal(true,hit.RowKeys.ToHashSet().SetEquals(choices.Where(c=>c.Selected && c.Row.Field==TradeField.ExactStat).Select(c=>c.Row.Key)));
                        var stats=Query(link).GetProperty("stats")[0].GetProperty("filters");
                        if(hit.Id!="pilot-expedition")
                        {
                            Equal(hit.RowKeys.Count,stats.EnumerateArray().Count(x=>x.GetProperty("id").GetString()!.StartsWith("explicit.")));
                            continue;
                        }
                        Equal(hit.RowKeys.Count+1,stats.GetArrayLength());
                        Equal(5,stats.EnumerateArray().Single(x=>x.GetProperty("id").GetString()=="pseudo.pseudo_number_of_uses_remaining").GetProperty("value").GetProperty("min").GetInt32());
                    }
                });
            }
            Test("Fractured dropdown choices agree with query in Base and Mods",()=>{
                var item=Parse(Fixture("storm-grip.txt"));
                var draft=Inspect68(item);
                foreach(var basis in new[]{true,false})
                foreach(var flag in new[]{"true","false","any"})
                {
                    var next=draft with { Choices=basis?BaseItemSearch.Choices(item,"nonunique",[]):draft.Choices,
                        Extra=flag=="any"?[]:[new SiteValue("fractured_item",Option:flag)] };
                    var misc=Query(TradeFilters.Build(next)).GetProperty("filters").GetProperty("misc_filters").GetProperty("filters");
                    Equal(flag!="any",misc.TryGetProperty("fractured_item",out var field));
                    if(flag!="any")Equal(flag,field.GetProperty("option").GetString());
                }
            });
            var boots68=Parse("Item Class: Boots\nRarity: Rare\nWind Road\nIron Greaves\n--------\nArmour: 100\n--------\n{ Prefix Modifier \"Example\" (Tier: 2) }\n+100 to maximum Life\n{ Suffix Modifier \"Example\" (Tier: 2) }\n+20 to Strength\n{ Suffix Modifier \"Example\" (Tier: 2) }\n+35% to Fire Resistance\n{ Suffix Modifier \"Example\" (Tier: 2) }\n+20% to Chaos Resistance\n{ Prefix Modifier \"Example\" (Tier: 2) }\n30% increased Movement Speed");
            Test("inspection defaults: life, resistance, speed, projected armour and editable rarity",()=>{
                var draft=Inspect68(boots68);
                Equal("false",draft.Corrupted);
                Equal("nonunique",draft.Choices.Single(c=>c.Row.Field==TradeField.Rarity).Option);
                Equal("108",draft.Extra.Single(x=>x.Key=="ar").Min);
                var active=draft.Choices.Where(c=>c.Selected && c.Row.IsStat).ToDictionary(c=>c.Row.Key,c=>c.Minimum);
                Equal("31",active["pseudo:ele-res-sum"]);
                Equal("18",active["pseudo:chaos-res"]);
                Equal("126",active["pseudo:life"]);
                Equal("27",active["pseudo:movement"]);
                Equal(4,active.Count);
            });
            Test("inspection defaults: no life from strength alone, no mana or attributes selected",()=>{
                var draft=Inspect68(Parse("Item Class: Rings\nRarity: Rare\nWind Road\nGold Ring\n--------\n{ Suffix Modifier \"Example\" (Tier: 2) }\n+20 to Strength\n{ Prefix Modifier \"Example\" (Tier: 2) }\n+100 to maximum Mana"));
                Equal(false,draft.Choices.Any(c=>c.Selected && c.Row.IsStat));
            });
            Test("inspection defaults: community takes precedence, personal overrides threshold and disable",()=>{
                var draft=Inspect68(boots68,true);
                Equal(false,draft.Choices.Any(c=>c.Selected && c.Row.IsStat));
                Equal(0,draft.Extra.Count);
                var local=profile with {Rules=profile.Rules.Where(r=>r.Mode=="Category" && r.Selector is "pseudo:life" or "pseudo:ele-res-sum")
                    .Select(r=>r with {Enabled=r.Selector!="pseudo:life",Threshold=50}).ToArray()};
                var active=Inspect68(boots68,false,local).Choices.Where(c=>c.Selected && c.Row.IsStat).ToArray();
                Equal(2,active.Length);
                Equal(false,active.Any(c=>c.Row.Key is "pseudo:life" or "pseudo:ele-res-sum"));
            });
            Test("inspection defaults: Widowhail span and automatic search snapshot",()=>{
                var it=Parse("Item Class: Bows\nRarity: Unique\nWidowhail\nCrude Bow\n--------\nItem Level: 82\n--------\n{ Unique Modifier }\n238(150-250)% increased bonuses gained from Equipped Quiver");
                var draft=Inspect68(it);
                Equal("228",draft.Choices.Single(c=>c.Selected && c.Row.IsStat).Minimum);
                var gate=new UniqueInspectionSearch();
                Equal(true,gate.TrySchedule(it,true,draft));
                Equal(true,gate.TryConsume(it,draft,true));
                Equal(false,gate.TryConsume(it,draft,true));
                gate=new UniqueInspectionSearch();
                Equal(true,gate.TrySchedule(it,true,draft));
                Equal(false,gate.TryConsume(it,draft with {Corrupted="any"},true));
            });
            Test("inspection defaults: projected physical and elemental thresholds",()=>{
                var it=Parse("Item Class: Bows\nRarity: Rare\nWind Road\nCrude Bow\n--------\nPhysical Damage: 70-90\nFire Damage: 10-30\nAttacks per Second: 1.00");
                var draft=Inspect68(it);
                Equal(3,draft.Choices.Count(c=>c.Selected && c.Row.Field is TradeField.PhysicalDps or TradeField.TotalDps or TradeField.ElementalDps));
                Equal(false,draft.Choices.Any(c=>c.Selected && c.Row.Field==TradeField.AttacksPerSecond));
            });
            Test("inspection defaults: gems at and below cutoffs",()=>{
                var gem=Parse("Item Class: Skill Gems\nRarity: Gem\nHerald of Thunder\n--------\nLevel: 19\nQuality: +16%\nSockets: S S S");
                Equal(3,Inspect68(gem).Extra.Count);
                Equal(0,Inspect68(gem with { Properties=[new("Level","18"),new("Quality","+15%"),new("Sockets","S S")] }).Extra.Count);
            });
            Test("inspection defaults: uncut bracket and support gem minimum",()=>{
                var it=Parse("Item Class: Stackable Currency\nRarity: Currency\nUncut Skill Gem\n--------\nLevel: 16");
                Equal(new SiteValue("gem_level","15","17"),Inspect68(it).Extra.Single());
                Equal(new SiteValue("gem_level","16"),Inspect68(it with {BaseType="Uncut Support Gem"}).Extra.Single());
            });
            Test("inspection defaults: eight waystone affixes, exact tier and no pack size",()=>{
                var it=Parse("Item Class: Waystones\nRarity: Rare\nWind Road\nWaystone (Tier 15)\n--------\nMonster Level: 79\n--------\n"+
                    string.Join("\n",Enumerable.Range(1,8).Select(i=>Affix(i<=4?"Prefix":"Suffix","Mod"+i,"+10 to Strength"))));
                var draft=Inspect68(it);
                Equal("8",draft.Choices.Single(c=>c.Selected && c.Row.IsStat).Minimum);
                Equal(new SiteValue("map_tier","15","15"),draft.Extra.Single(x=>x.Key=="map_tier"));
                Equal("any",draft.Corrupted);
            });
            Test("inspection defaults: tablet roll and uses, no item level",()=>{
                var it=Parse("Item Class: Tablet\nRarity: Magic\nBountiful Breach Tablet\n--------\nItem Level: 81\n--------\n{ Prefix Modifier \"Bountiful\" (Tier: 1) }\n30(25-35)% increased Quantity of Breach Splinters dropped by Breach Monsters in Map");
                var draft=Inspect68(it);
                Equal("30",draft.Choices.Single(c=>c.Selected && c.Row.Field==TradeField.ExactStat).Minimum);
                Equal(false,draft.Choices.Any(c=>c.Selected && c.Row.Key=="pseudo:tablet-uses"));
                Equal(false,draft.Choices.Any(c=>c.Selected && c.Row.Key=="pseudo:empty-suffix"));
                Equal(false,draft.Choices.Any(c=>c.Selected && c.Row.Key=="ilvl"));
            });
            Test("inspection defaults: one hybrid contribution permits both distinct resistance filters",()=>{
                var draft=Inspect68(Parse("Item Class: Rings\nRarity: Rare\nWind Road\nGold Ring\n--------\n"+Affix("Suffix","Res","+17% to Lightning and Chaos Resistances")));
                Equal(2,draft.Choices.Count(c=>c.Selected && c.Row.IsStat));
            });
            Test("inspection defaults: extra socket, quality and level caps",()=>{
                var it=Parse("Item Class: Bows\nRarity: Normal\nExceptional Chieftain Bow\n--------\nQuality: +22%\nSockets: S S S\n--------\nItem Level: 84");
                var plan=new InspectionDefaults(it,calculator.Calculate(it),90,layers);
                var props=plan.Properties(TradeOptions.Detect(it,calculator.Calculate(it)),true);
                Equal("3",props["rune_sockets"].Min);
                Equal("22",props["quality"].Min);
                Equal(82m,plan.Level(84));
                Equal("false",plan.Corruption("any"));
            });
            Test("inspection defaults: trial brackets",()=>{
                var trial=Parse("Item Class: Trial Coins\nRarity: Normal\nDjinn Barya\n--------\nArea Level: 69");
                Equal(new SiteValue("area_level","60","69"),Inspect68(trial).Extra.Single(v=>v.Key=="area_level"));
            });
            Test("inspection defaults: crossbow exclusion uses NOT",()=>{
                var it=Parse("Item Class: Crossbows\nRarity: Rare\nWind Road\nHeavy Crossbow\n--------\nItem Level: 82");
                var json=TradeFilters.Build(Inspect68(it)).Json;
                Equal(true,json.Contains("implicit.stat_3663551379") && json.Contains("\"not\""));
            });
        }
    }
}
