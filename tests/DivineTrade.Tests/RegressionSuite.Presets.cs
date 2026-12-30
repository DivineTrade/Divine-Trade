// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;

internal sealed partial class RegressionSuite
{
    // Test the production composition root, not a second implementation of its policy.
    private void PresetRegressions()
    {
        var game=GameCatalogs.Default;
        var official=SmartProfiles.Read(Path.Combine(AppContext.BaseDirectory,"data","smart-filter-defaults.json"));
        var layers=new SmartFilterLayers(official,null,null,"");
        ItemAnalysis Analyze(string raw)
        {
            Equal(true,game.Parser.TryParse(raw,out var item));
            return game.Analyze(item!);
        }
        InspectionPresets Presets(ItemAnalysis analysis,HighlightEvaluation? hits=null,SmartFilterLayers? profiles=null)
            =>new(analysis,profiles??layers,90,"any",hits,game.Calculator.EstimateAtTwentyQuality(analysis.Item,analysis.Dps));
        TradeDraft ModsDraft(InspectionPresets presets,int variant=0)
        {
            var tablet=presets.Tablets.Count>0?presets.Tablets[variant]:null;
            return new("Standard","securable",tablet?.Corruption??presets.Mods.Corruption,tablet?.Choices??presets.Mods.Choices)
            {
                Extra=presets.Mods.Properties.Selected.Values.ToArray(),
                CountGroup=tablet?.CountEnabled==true?tablet.Match?.Comparison?.Resolve(game.Trade):null
            };
        }
        TradeDraft BaseDraft(ItemAnalysis analysis,InspectionFilterPreset preset)
            =>new("Standard","securable",preset.Corruption,BaseItemSearch.Choices(analysis.Item,preset.Rarity!,preset.Choices))
            {Extra=preset.Properties.Selected.Values.ToArray()};

        Test("Derived pseudos: editor finds all free-slot labels and every mapped pseudo is transferable",()=>{
            foreach(var pair in TradeStatOverrides.Default.Document.PseudoIds)
            {
                var flags=StatCapabilities.For(pair.Value,testTradeCatalog,game.Pseudo);
                if(!flags.Local || !flags.Trade)throw new Exception("Unavailable pseudo: "+pair.Key);
            }
            foreach(string slot in new[]{"prefix","suffix","affix"})
            {
                string key="pseudo:empty-"+slot;
                var id=TradeStatOverrides.Default.Document.PseudoIds[key];
                var matches=testTradeCatalog.SearchForEditor("Empty "+slot+" slots",70,
                    value=>StatCapabilities.For(value,testTradeCatalog,game.Pseudo).Local);
                Equal(true,matches.Any(m=>m.Id==id));
            }
        });
        Test("Marksman bow: full base search, editor, local evaluation and reverse query agree",()=>{
            const string raw="""
                Item Class: Bows
                Rarity: Magic
                Obliterator Bow of the Marksman
                --------
                Physical Damage: 49-91
                Critical Hit Chance: 5.00%
                Attacks per Second: 1.15
                --------
                Requires: Level 78, 225 (augmented) Dex
                --------
                Item Level: 81
                --------
                { Implicit Modifier }
                Bow Rain Skills fire 50% increased number of Projectiles
                --------
                { Suffix Modifier "of the Marksman" (Tier: 2) }
                +3 to Level of all Projectile Skills
                """;
            var analysis=Analyze(raw);
            var preset=Presets(analysis).Base!;
            var draft=BaseDraft(analysis,preset);
            Equal("1",draft.Choices.Single(c=>c.Selected && c.Row.Key=="pseudo:empty-prefix").Minimum);
            Equal("false",draft.Extra.Single(e=>e.Key=="fractured_item").Option);
            Equal(3,draft.Choices.Count(c=>c.Selected && c.Row.IsStat));
            var text=CommunityPackText();
            var editor=new CommunityRuleEditorDraft(text,text);
            var id=new SearchRuleSeed(analysis.Item,draft){BaseComparison=true}.AddTo(editor,out var missing);
            Equal("",string.Join(", ",missing));
            var when=editor.Rules.Single(n=>(string?)n["id"]==id)["when"]!;
            var url=TradeFilters.Build(draft).Url;
            Equal(true,System.Text.Json.Nodes.JsonNode.DeepEquals(when,RuleSearchImport.Parse(url,testTradeCatalog)));
            var reverse=RuleTradeSearch.Create(System.Text.Json.JsonSerializer.SerializeToElement(when),testTradeCatalog,"Standard","securable").Single().Draft;
            Equal("false",reverse.Extra.Single(e=>e.Key=="fractured_item").Option);
            Equal("1",reverse.Choices.Single(c=>c.TradeId=="pseudo.pseudo_number_of_empty_prefix_mods").Minimum);
            foreach(var entry in editor.Rules)entry["enabled"]=(string?)entry["id"]==id;
            var rules=ParseRules(editor.ValidatedText());
            var hits=rules.Evaluate(analysis,"Standard");
            Equal(id,hits.Matches.Single().Id);
            var matched=Presets(analysis,hits);
            var mods=ModsDraft(matched);
            Equal("false",mods.Corrupted);
            Equal("false",mods.Extra.Single(e=>e.Key=="fractured_item").Option);
            Equal("magic",mods.Choices.Single(c=>c.Selected && c.Row.Field==TradeField.Rarity).Option);
            Equal("Obliterator Bow",mods.Choices.Single(c=>c.Selected && c.Row.Field==TradeField.BaseType).Option);
            Equal("81",mods.Choices.Single(c=>c.Selected && c.Row.Field==TradeField.ItemLevel).Minimum);
            Equal("1",mods.Choices.Single(c=>c.Selected && c.Row.Key=="pseudo:empty-prefix").Minimum);
            Equal(false,mods.Choices.Any(c=>c.Selected && c.Row.Field==TradeField.Category));
            string Filters(TradeDraft d)
            {
                var query=Query(TradeFilters.Build(d));
                return string.Join("|",query.GetProperty("stats")[0].GetProperty("filters").EnumerateArray()
                    .Select(x=>x.GetRawText()).Order());
            }
            Equal(Filters(draft),Filters(mods));
            Equal(Filters(reverse),Filters(mods));
            Equal(true,new CommunityInspectionSearch().TrySchedule(hits,mods,true));
            Equal(false,new CommunityInspectionSearch().TrySchedule(hits,mods with {Extra=[]},true));
            Equal(false,new CommunityInspectionSearch().TrySchedule(hits,mods with {Choices=mods.Choices.Where(c=>c.Row.Key!="pseudo:empty-prefix").ToArray()},true));
            Equal("1,0,1",string.Join(",",new[]{"prefix","suffix","affix"}.Select(slot=>
                analysis.Canonical.Single(c=>c.Key=="pseudo:empty-"+slot).Value)));
            var fractured=analysis.Item with {Modifiers=analysis.Item.Modifiers.Select(g=>
                g.Kind==ModifierKind.Suffix?g with {Source="Fractured"}:g).ToArray()};
            var noFracture=ParseRules(PersonalCommunityPack("""{"not":{"state":["Fractured"]}}"""));
            Equal(0,noFracture.Evaluate(game.Analyze(fractured)).Matches.Count);
            var prefix=ParseRules(PersonalCommunityPack("""{"tradeStat":{"id":"pseudo.pseudo_number_of_empty_prefix_mods","min":1}}"""));
            Equal(1,prefix.Evaluate(analysis).Matches.Count);
            var full=Analyze(raw.Replace("Obliterator Bow of", "Strong Obliterator Bow of")+"\n{ Prefix Modifier \"Strong\" (Tier: 1) }\n10% increased Physical Damage");
            Equal(0,prefix.Evaluate(full).Matches.Count);
            Equal(0,rules.Evaluate(Analyze(raw+"\n--------\nFractured Item"),"Standard").Matches.Count);
        });
        Test("Relics: canonical base, selectable Sanctum stats and rule roundtrip",()=>{
            const string honour="sanctum.stat_1583320325", resistance="sanctum.stat_2287831219";
            var raw=Fixture("enlivening-urn-relic.txt");
            var analysis=Analyze(raw);
            Equal("Urn Relic",InspectionLayout.Title(analysis.Item));
            Equal(2,analysis.Item.Modifiers.Count);
            Equal(3,analysis.Item.Modifiers[0].Tier);
            Equal(1,analysis.Item.Modifiers[1].Tier);
            Equal(17m,analysis.Canonical.Single(c=>c.Id==honour).Value);
            Equal(20m,analysis.Canonical.Single(c=>c.Id==resistance).Value);
            var initial=ModsDraft(Presets(analysis));
            Equal("Urn Relic",initial.Choices.Single(c=>c.Row.Field==TradeField.BaseType && c.Selected).Option);
            Equal(2,initial.Choices.Count(c=>c.Row.Field==TradeField.ExactStat));
            Equal(honour,initial.Choices.Single(c=>c.Row.Key=="mod:0:0").TradeId);
            Equal(resistance,initial.Choices.Single(c=>c.Row.Key=="mod:1:0").TradeId);
            Equal("17",initial.Choices.Single(c=>c.TradeId==honour).Minimum);
            Equal("20",initial.Choices.Single(c=>c.TradeId==resistance).Minimum);
            var draft=initial with {Choices=initial.Choices.Select(c=>c.Row.Field==TradeField.ExactStat?c with {Selected=true,Minimum=c.TradeId==honour?"16":"19"}:c).ToArray()};
            var link=TradeFilters.Build(draft);
            Equal(0,link.Warnings.Count);
            var q=Query(link);
            Equal("Urn Relic",q.GetProperty("type").GetString());
            var stats=q.GetProperty("stats")[0].GetProperty("filters").EnumerateArray().ToArray();
            Equal(2,stats.Length);
            Equal(16m,stats.Single(f=>f.GetProperty("id").GetString()==honour).GetProperty("value").GetProperty("min").GetDecimal());
            Equal(19m,stats.Single(f=>f.GetProperty("id").GetString()==resistance).GetProperty("value").GetProperty("min").GetDecimal());
            var starter=CommunityPackText();
            var editor=new CommunityRuleEditorDraft(starter,starter);
            var id=new SearchRuleSeed(analysis.Item,draft).AddTo(editor,out var missing,game.Trade,game.Pseudo);
            Equal(0,missing.Length);
            var rule=editor.Rules.Single(r=>(string?)r["id"]==id);
            Equal(false,rule.ContainsKey("creatorId"));
            rule["enabled"]=true;
            Equal(true,ParseRules(editor.ValidatedText()).Evaluate(analysis,"Standard").Matches.Any(m=>m.Id==id));
            var again=RuleTradeSearch.Create(System.Text.Json.JsonSerializer.SerializeToElement(rule["when"]),game.Trade!,"Standard","securable").Single();
            Equal(0,TradeFilters.Build(again.Draft).Warnings.Count);
            Equal(true,again.Draft.Choices.Any(c=>c.TradeId==honour && c.Minimum=="16"));
            Equal(true,again.Draft.Choices.Any(c=>c.TradeId==resistance && c.Minimum=="19"));
            Equal(true,game.Trade!.EditorGroups("Honour restored",id=>StatCapabilities.For(id,game.Trade,game.Pseudo).Local)
                .Any(g=>g.Key=="Sanctum" && g.Any(s=>s.Id==honour)));
        });
        Test("All catalogued Relic bases share the same source; basic copies and unknown sources stay safe",()=>{
            var raw=Fixture("enlivening-urn-relic.txt");
            foreach(var name in game.Bases.Bases("Relics"))
            {
                var relic=Analyze(raw.Replace("Urn Relic",name));
                Equal(name,relic.Item.CanonicalBaseType);
                Equal(2,relic.Canonical.Count(c=>c.Id.StartsWith("sanctum.")));
            }
            var basic=System.Text.RegularExpressions.Regex.Replace(raw,@"(?m)^\{[^\r\n]+\}\r?\n|\([0-9]+-[0-9]+\)","");
            var copy=Analyze(basic);
            Equal("Urn Relic",copy.Item.CanonicalBaseType);
            Equal(2,copy.Canonical.Count(c=>c.Id.StartsWith("sanctum.")));
            var wrongClass=Analyze(raw.Replace("Item Class: Relics","Item Class: Rings"));
            Equal(false,wrongClass.Canonical.Any(c=>c.Id.StartsWith("sanctum.")));
            var future=Analyze(raw.Replace("Prefix Modifier","Unknown Modifier"));
            Equal(false,future.Canonical.Any(c=>c.Id=="sanctum.stat_1583320325"));
        });
        Test("central presets: no-hit Delirium uses actual rolls and supports safe auto-search",()=>{
            var analysis=Analyze(Fixture("delirium-tablet.txt"));
            var presets=Presets(analysis,ParseRules(CommunityPackText()).Evaluate(analysis));
            Equal(false,presets.StartsInBaseMode);
            Equal(false,presets.CanCompareBase);
            Equal<InspectionFilterPreset?>(null,presets.Base);
            Equal<HighlightMatch?>(null,presets.Tablets.Single().Match);
            var draft=ModsDraft(presets);
            Equal("10,11,17,30,80",string.Join(",",draft.Choices.Where(c=>c.Selected&&c.Row.IsStat).Select(c=>int.Parse(c.Minimum)).Order()));
            Equal(false,draft.Choices.Single(c=>c.Row.Field==TradeField.Rarity).Selected);
            Equal(0,TradeFilters.Build(draft).Warnings.Count);
            Equal(true,new EndgameInspectionSearch().TrySchedule(analysis.Item,draft,true));
        });
        Test("central presets: unresolved tablet rolls stay represented and block auto-search",()=>{
            var analysis=Analyze(Fixture("delirium-tablet.txt").Replace(
                "Delirium Encounters in Map are 30(15-30)% more likely to spawn Unique Bosses","A never before observed modifier 30%"));
            var presets=Presets(analysis);
            var draft=ModsDraft(presets);
            var unknown=draft.Choices.Single(c=>c.Row.Label.Contains("never before observed"));
            Equal(false,unknown.Selected);
            Equal("",unknown.TradeId);
            Equal(false,new EndgameInspectionSearch().TrySchedule(analysis.Item,draft,true));
        });
        Test("central presets: tablet strategies preserve count group and independent current rolls",()=>{
            var analysis=Analyze(Fixture("celestial-invocation.txt"));
            var hits=ParseRules(DecemberStarter()).Evaluate(analysis);
            var presets=Presets(analysis,hits);
            Equal<HighlightMatch?>(null,presets.Tablets[0].Match);
            Equal(false,presets.Tablets[0].CountEnabled);
            Equal(true,presets.Tablets[1].CountEnabled);
            Equal("10,11,16,24,31",string.Join(",",ModsDraft(presets).Choices.Where(c=>c.Selected&&c.Row.IsStat).Select(c=>int.Parse(c.Minimum)).Order()));
            var draft=ModsDraft(presets,1);
            var query=Query(TradeFilters.Build(draft));
            var group=query.GetProperty("stats").EnumerateArray().Single(g=>g.GetProperty("type").GetString()=="count");
            Equal(3,group.GetProperty("value").GetProperty("min").GetInt32());
            Equal(8,group.GetProperty("filters").GetArrayLength());
            // Editing a mounted snapshot never changes the source preset or its siblings.
            var current=TradeFilters.Build(ModsDraft(presets)).Json;
            var changed=draft with {Choices=draft.Choices.Select(c=>c with {Selected=false}).ToArray(),CountGroup=null};
            Equal(false,changed.Choices.Any(c=>c.Selected));
            Equal(current,TradeFilters.Build(ModsDraft(presets)).Json);
            Equal(true,ModsDraft(presets,1).CountGroup!=null);
        });
        Test("central presets: base defaults preserve original affix sources and are isolated from community hits",()=>{
            var analysis=Analyze(Fixture("kraken-fingers-crafted-desecrated.txt"));
            var presets=Presets(analysis);
            Equal(true,presets.CanCompareBase);
            Equal(false,presets.StartsInBaseMode);
            var basis=presets.Base!;
            Equal("rare",basis.Rarity);
            var exact=basis.Rows.Where(r=>r.Choice.Row.Field==TradeField.ExactStat).ToArray();
            Equal(6,exact.Length);
            Equal(2,exact.Count(r=>r.Choice.Selected));
            Equal(true,exact.Where(r=>r.Choice.Selected).All(r=>r.Group?.Tier==1&&r.Group.Source==null));
            foreach(var r in exact.Where(r=>r.Group?.Source is "Crafted" or "Desecrated"))
            {
                Equal(false,r.Choice.Selected);
                Equal(true,BaseItemSearch.HasExactSource(r.Choice,r.Group));
                Equal(true,r.Choice.TradeId.StartsWith(r.Group!.Source!.ToLowerInvariant()+"."));
            }
            var json=TradeFilters.Build(BaseDraft(analysis,basis)).Json;
            Equal("Stalking Bracers",Query(TradeFilters.Build(BaseDraft(analysis,basis))).GetProperty("type").GetString());
            var selected=exact.First(r=>r.Choice.Selected).Choice;
            var pack=PersonalCommunityPack("{\"tradeStat\":{\"id\":\""+selected.TradeId+"\"}}");
            var hits=ParseRules(pack).Evaluate(analysis);
            Equal(1,hits.Matches.Count);
            var matched=Presets(analysis,hits);
            Equal(json,TradeFilters.Build(BaseDraft(analysis,matched.Base!)).Json);
            Equal(false,ReferenceEquals(matched.Mods.Properties.Selected,matched.Base!.Properties.Selected));
            Equal(true,matched.Mods.Choices.Any(c=>c.Selected&&c.TradeId==selected.TradeId));
            Equal(false,basis.Choices.Any(c=>c.Row.Field is TradeField.PhysicalDps or TradeField.TotalDps or TradeField.ElementalDps));
        });
        Test("central presets: exceptional normal base starts in Base mode and includes required socket filter",()=>{
            var analysis=Analyze("Item Class: Bows\nRarity: Normal\nExceptional Chieftain Bow\n--------\nQuality: +22%\nPhysical Damage: 38-79\nAttacks per Second: 1.2\nSockets: S S S\n--------\nItem Level: 84");
            var presets=Presets(analysis);
            Equal(true,presets.StartsInBaseMode);
            var basis=presets.Base!;
            Equal("any",basis.Rarity);
            Equal("82",basis.Choices.Single(c=>c.Row.Field==TradeField.ItemLevel).Minimum);
            Equal(new SiteValue("rune_sockets","3"),basis.Properties.Selected["rune_sockets"]);
            Equal(new SiteValue("quality","22"),basis.Properties.Selected["quality"]);
            var query=Query(TradeFilters.Build(BaseDraft(analysis,basis)));
            Equal("Chieftain Bow",query.GetProperty("type").GetString());
            Equal(false,query.GetProperty("filters").GetProperty("type_filters").GetProperty("filters").TryGetProperty("rarity",out _));
        });
        Test("central presets: unrevealed unique respects matched snipe rule",()=>{
            var analysis=Analyze("Item Class: Jewels\nRarity: Unique\nHeart of the Well\nDiamond\n--------\nLimited to: 1\n--------\nItem Level: 82\n--------\n{ Prefix Modifier \"\" }\nDesecrated Prefix\n{ Prefix Modifier \"\" }\nDesecrated Prefix\n{ Suffix Modifier \"\" }\nDesecrated Suffix\n{ Suffix Modifier \"\" }\nDesecrated Suffix");
            var presets=Presets(analysis,ParseRules(CommunityPackText()).Evaluate(analysis));
            Equal(true,presets.StartsInBaseMode);
            Equal("any",presets.Base!.Rarity);
            Equal("any",presets.Base.Corruption);
            Equal<int?>(4,presets.Base.UnrevealedCount);
            Equal(false,presets.Base.Choices.Any(c=>c.Selected&&c.Row.Field==TradeField.ItemLevel));
            var query=Query(TradeFilters.Build(BaseDraft(analysis,presets.Base)));
            Equal("Heart of the Well",query.GetProperty("name").GetString());
            Equal(4,query.GetProperty("stats")[0].GetProperty("filters")[0].GetProperty("value").GetProperty("min").GetInt32());
        });
        Test("central presets: Q20 selection and personal override do not alter original DPS",()=>{
            var analysis=Analyze("Item Class: Bows\nRarity: Rare\nWind Road\nCrude Bow\n--------\nQuality: +5%\nPhysical Damage: 181-336\nAttacks per Second: 1.30\n--------\nItem Level: 76");
            var presets=Presets(analysis);
            var phys=presets.Mods.Rows.Single(r=>r.Initial.Row.Field==TradeField.PhysicalDps);
            Equal(true,phys.Choice.Selected);
            Equal(true,phys.ProjectQuality);
            Equal(analysis.Dps.Physical,phys.Initial.Row.Actual);
            Equal(game.Calculator.EstimateAtTwentyQuality(analysis.Item,analysis.Dps)!.Physical,phys.Choice.Row.Actual);
            var disable=SmartProfiles.Empty("Personal") with
            {Rules=[new SmartFilterRule("*","*","Category","pdps",false,"automatic",null,100,"Disable physical DPS",75)]};
            var personal=Presets(analysis,profiles:layers with {Personal=disable});
            var disabled=personal.Mods.Rows.Single(r=>r.Initial.Row.Field==TradeField.PhysicalDps);
            Equal(false,disabled.Choice.Selected);
            Equal(false,disabled.ProjectQuality);
            Equal(phys.Initial.Row.Actual,disabled.Choice.Row.Actual);
        });
        Test("central presets: gems, currency, uncut and waystone property defaults",()=>{
            var gem=Analyze("Item Class: Skill Gems\nRarity: Gem\nHerald of Thunder\n--------\nLevel: 19\nQuality: +16%\nSockets: S S S");
            var gemPreset=Presets(gem);
            Equal(1,gemPreset.Mods.Choices.Count);
            Equal(new SiteValue("gem_sockets","3"),gemPreset.Mods.Properties.Selected["gem_sockets"]);
            Equal(new SiteValue("gem_level","19"),gemPreset.Mods.Properties.Selected["gem_level"]);
            Equal(new SiteValue("quality","16"),gemPreset.Mods.Properties.Selected["quality"]);
            Equal(0,TradeFilters.Build(ModsDraft(gemPreset)).Warnings.Count);
            var currency=Presets(Analyze("Item Class: Stackable Currency\nRarity: Currency\nGemcutter's Prism\n--------\nStack Size: 15/20"));
            Equal("15",currency.Mods.Properties.Detected["stack_size"]);
            Equal(false,currency.Mods.Properties.Selected.ContainsKey("stack_size"));
            Equal("any",currency.Mods.Corruption);
            var uncut=Presets(Analyze("Item Class: Stackable Currency\nRarity: Currency\nUncut Skill Gem\n--------\nLevel: 16"));
            Equal(new SiteValue("gem_level","15","17"),uncut.Mods.Properties.Selected["gem_level"]);
            var waystone=Presets(Analyze("Item Class: Waystones\nRarity: Rare\nWind Road\nWaystone (Tier 15)\n--------\nMonster Level: 79"));
            Equal(new SiteValue("map_tier","15","15"),waystone.Mods.Properties.Selected["map_tier"]);
            Equal("any",waystone.Mods.Corruption);
        });
    }
}
