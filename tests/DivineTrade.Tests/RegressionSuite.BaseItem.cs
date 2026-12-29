// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void BaseItem()
    {
        Test("Distorted Amulet keeps both catalogued anointments as independent base filters",()=>{
            var item=Parse(Fixture("distorted-amulet.txt"));
            Equal(true,InspectionLayout.StartsInBaseMode(item));
            Equal("Distorted Amulet",BaseItemSearch.ExactBase(item));
            Equal(2,item.Modifiers.Count(g=>g.Kind==ModifierKind.Enchant));
            Equal(1,item.Modifiers.Count(g=>g.Kind==ModifierKind.Implicit));
            var cat=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Exact,catalog:cat);
            var choices=rows.Where(r=>r.Label.StartsWith("Allocates ")).Select(row=>{
                var group=item.Modifiers[int.Parse(row.Key.Split(':')[1])];
                Equal(true,BaseItemSearch.PersistentModifier(row,group));
                var res=CanonicalStatResolver.Resolve(cat,row,group,item,matchExactSource:true);
                return new TradeFilterChoice(row,true,TradeId:res.Id!);
            }).ToArray();
            Equal(2,choices.Length);
            foreach(var n in new[]{1,2})
            {
                var link=TradeFilters.Build(new TradeDraft("Standard","securable","false",BaseItemSearch.Choices(item,"normal",choices.Take(n))));
                Equal(0,link.Warnings.Count);
                var filters=Query(link).GetProperty("stats")[0].GetProperty("filters");
                Equal(n,filters.GetArrayLength());
                Equal("enchant.stat_2954116742|33216",filters[0].GetProperty("id").GetString());
                if(n==2)Equal("enchant.stat_2954116742|16618",filters[1].GetProperty("id").GetString());
            }
            Equal(false,TradeFilters.IsSupportedStatId("enchant.stat_123|33216",false));
            Equal(false,TradeFilters.IsSupportedStatId("enchant.stat_2954116742|bad",false));
        });
        Test("Amulet allocation text survives both compact pages and missing enhancement headers",()=>{
            var raw=Fixture("distorted-amulet.txt").ReplaceLineEndings("\n");
            var cat=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            foreach(var copy in new[]{raw,raw.Replace("{ Enhancement }\n","")})
            {
                var item=Parse(copy);
                var page=InspectionPageLayout.For(item);
                var rows=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Category,catalog:cat);
                var stats=CompactFilterPresentation.OrderStats(rows,item.Modifiers);
                var lines=stats.Where(r=>r.Label.StartsWith("Allocates ")).Select(r=>
                {
                    var group=item.Modifiers[int.Parse(r.Key.Split(':')[1])];
                    Equal(true,BaseItemSearch.IsAnointment(r,group));
                    Equal(r.Label,CompactFilterPresentation.Label(r,null,group));
                    return new InspectionRow(r,group,false,false);
                }).ToArray();
                Equal(2,lines.Length);
                Equal("Allocates Slicing Stance",lines[0].Row.Label);
                Equal("Allocates Jack of all Trades",lines[1].Row.Label);
                foreach(var layout in new[]{page,page.AsBase()})
                    Equal(0,layout.Hidden(item,lines).Count);
                var second=lines[1];
                var id=CanonicalStatResolver.Resolve(cat,second.Row,second.Group,item).Id;
                Equal("enchant.stat_2954116742|16618",id);
                var choices=BaseItemSearch.Choices(item,"normal",[new TradeFilterChoice(second.Row,true,TradeId:id!)]);
                var query=Query(TradeFilters.Build(new TradeDraft("Standard","securable","false",choices)));
                var filter=query.GetProperty("stats")[0].GetProperty("filters").EnumerateArray().Single();
                Equal(id,filter.GetProperty("id").GetString());
                Equal(false,filter.TryGetProperty("value",out _));
                var unknown=second.Row with {Label="Allocates Unlisted Passive"};
                Equal(false,CanonicalStatResolver.Resolve(cat,unknown,second.Group,item).Resolved);
                Equal(false,BaseItemSearch.IsAnointment(second.Row,second.Group! with {Kind=ModifierKind.Explicit}));
            }
        });
        Test("Heart of the Well unrevealed unique base search", () =>
        {
            var item=Parse("Item Class: Jewels\nRarity: Unique\nHeart of the Well\nDiamond\n--------\nLimited to: 1\n--------\nItem Level: 82\n--------\n{ Prefix Modifier \"\" }\nDesecrated Prefix\n{ Prefix Modifier \"\" }\nDesecrated Prefix\n{ Suffix Modifier \"\" }\nDesecrated Suffix\n{ Suffix Modifier \"\" }\nDesecrated Suffix");
            Equal(true,BaseItemSearch.IsUnrevealedUnique(item));
            Equal(true,InspectionLayout.StartsInBaseMode(item));
            Equal(4,BaseItemSearch.UnrevealedCount(item));
            var rules=ParseRules(CommunityPackText());
            var match=rules.Evaluate(item).Matches.Single();
            Equal("sniping-item",match.Category);Equal(true,match.CompareUnrevealed);
            Equal(0,rules.Evaluate(item with {Name="Other"}).Matches.Count);
            Equal(0,rules.Evaluate(item with {BaseType="Other"}).Matches.Count);
            Equal(0,rules.Evaluate(item with {Modifiers=item.Modifiers.Take(3).ToArray()}).Matches.Count);
            var link=Query(TradeFilters.Build(new("Example League","securable","any",BaseItemSearch.Choices(item,"any",[]))));
            Equal(false,link.TryGetProperty("filters",out _));
            Equal("securable",link.GetProperty("status").GetProperty("option").GetString());
            Equal("Heart of the Well",link.GetProperty("name").GetString());
            Equal("Diamond",link.GetProperty("type").GetString());
            Equal(4,link.GetProperty("stats")[0].GetProperty("filters")[0].GetProperty("value").GetProperty("min").GetInt32());
            Equal("Diamond",BaseItemSearch.ExactBase(item));
            var query=Query(TradeFilters.Build(new("Example League","securable","any",BaseItemSearch.Choices(item,"unique",[]))));
            Equal("Heart of the Well",query.GetProperty("name").GetString());
            Equal("Diamond",query.GetProperty("type").GetString());
            Equal("unique",PropertyFilter(query,"type_filters","rarity").GetProperty("option").GetString());
            Equal("pseudo.pseudo_number_of_unrevealed_mods",query.GetProperty("stats")[0].GetProperty("filters")[0].GetProperty("id").GetString());
            Equal(4,query.GetProperty("stats")[0].GetProperty("filters")[0].GetProperty("value").GetProperty("min").GetInt32());
        });
        Test("Exceptional Chieftain Bow matches the supplied trade query without a rarity or poison constraint", () =>
        {
            var item=Parse("""
        Item Class: Bows
        Rarity: Normal
        Exceptional Chieftain Bow
        --------
        Physical Damage: 38-79
        Critical Hit Chance: 5.00%
        Attacks per Second: 1.15
        --------
        Requires: Level 76, 225 (augmented) Dex
        --------
        Sockets: S S S
        --------
        Item Level: 80
        --------
        { Implicit Modifier }
        Targets can be affected by +1 of your Poisons at the same time
        """);
            var dps=calculator.Calculate(item);
            var level=TradeFilters.Rows(item,dps,null,TradeMode.Category).Single(r=>r.Field==TradeField.ItemLevel);
            var choices=BaseItemSearch.Choices(item,BaseItemSearch.DefaultRarity(item),
                [new TradeFilterChoice(level,true,TradeFilters.SuggestedMinimum(level,100))]);
            var link=TradeFilters.Build(new("Conquerors of Wraeclast","securable",BaseItemSearch.DefaultCorruption(item),choices)
                {Extra=InspectionLayout.DefaultBaseFilters(item,TradeOptions.Detect(item,dps))});
            const string expected="""{"status":{"option":"securable"},"type":"Chieftain Bow","stats":[{"type":"and","filters":[]}],"filters":{"equipment_filters":{"filters":{"rune_sockets":{"min":3}}},"type_filters":{"filters":{"ilvl":{"min":80}}},"misc_filters":{"filters":{"corrupted":{"option":"false"}}}}}""";
            Equal(true,JsonElement.DeepEquals(JsonSerializer.Deserialize<JsonElement>(expected),Query(link)));
            Equal("false",BaseItemSearch.DefaultCorruption(item with { States=["Corrupted"] }));
            Equal("3",InspectionLayout.DefaultBaseFilters(item,new Dictionary<string,string>()).Single().Min);
            Equal(true,BaseItemSearch.Choices(item,"normal",[]).Any(c=>c.Row.Field==TradeField.Rarity));
            var plain=Parse(item.RawText.Replace("Exceptional ",""));
            Equal("normal",BaseItemSearch.DefaultRarity(plain));
            Equal(0,InspectionLayout.DefaultBaseFilters(plain,TradeOptions.Detect(plain,dps)).Count);
            Equal("true",BaseItemSearch.DefaultCorruption(plain with { States=["Corrupted"] }));
        });
        Test("three socket body armour base defaults to augmentable socket constraint", () =>
        {
            var item=Parse("Item Class: Body Armours\nRarity: Normal\nExceptional Abyssal Cuirass\n--------\nSockets: S S S\n--------\nItem Level: 82");
            Equal("Exceptional Abyssal Cuirass", item.CanonicalBaseType ?? item.BaseType);
            Equal("Abyssal Cuirass", BaseItemSearch.ExactBase(item));
            Equal(true,InspectionLayout.StartsInBaseMode(item));
            var detected=TradeOptions.Detect(item,calculator.Calculate(item));
            Equal("3",detected["rune_sockets"]);
            var defaults=InspectionLayout.DefaultBaseFilters(item,detected);
            Equal(1,defaults.Count);
            Equal("rune_sockets",defaults[0].Key);
            Equal("3",defaults[0].Min);
            Equal(3,PropertyFilter(Query(TradeFilters.Build(new("Example League","available","false",
                BaseItemSearch.Choices(item,"normal",[])) {Extra=defaults})),"equipment_filters","rune_sockets").GetProperty("min").GetInt32());
            var tradeQuery=Query(TradeFilters.Build(new("Example League","available","false",
                BaseItemSearch.Choices(item,"normal",[])) {Extra=defaults}));
            Equal("Abyssal Cuirass",tradeQuery.GetProperty("type").GetString());
            Equal(false,tradeQuery.GetProperty("filters").GetProperty("equipment_filters").TryGetProperty("disabled",out _));
            Equal("3",InspectionLayout.DefaultBaseFilters(item,new Dictionary<string,string> { ["rune_sockets"]="2" }).Single().Min);
            var plain=Parse(item.RawText.Replace("Exceptional ",""));
            Equal(0,InspectionLayout.DefaultBaseFilters(plain, new Dictionary<string,string> { ["rune_sockets"]="2" }).Count);
            Equal(0,InspectionLayout.DefaultBaseFilters(plain with {ItemClass="Helmets"},detected).Count);
        });
        Test("base item mode uses confirmed magic base, exact rarity and optional item level without ordinary stats", () =>
        {
            var item=Parse(Fixture("community-dagger-plate-piercer.txt"));
            Equal("Plate Piercer",BaseItemSearch.ExactBase(item));
            Equal("magic",BaseItemSearch.DefaultRarity(item));
            var normal=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Category)
                .Select(r=>new TradeFilterChoice(r,true,Minimum:r.IsNumeric?"1":"",Option:r.Option??"",TradeId:r.IsStat?"explicit.stat_123":"")).ToArray();
            // An independent base draft starts with only its own selections. The
            // normal mode can keep its checked affixes, DPS and category unchanged.
            var independent=normal.Select(c=>c.Row.IsStat ? c with {Selected=false} : c).ToArray();
            var choices=BaseItemSearch.Choices(item,"normal",independent);
            var link=TradeFilters.Build(new("Example League","available","false",choices)
                {Extra=[new SiteValue("quality","20"),new SiteValue("rune_sockets","2")]});
            var query=Query(link);
            Equal("Plate Piercer",query.GetProperty("type").GetString());
            Equal("normal",PropertyFilter(query,"type_filters","rarity").GetProperty("option").GetString());
            Equal(1,PropertyFilter(query,"type_filters","ilvl").GetProperty("min").GetInt32());
            Equal(20,PropertyFilter(query,"type_filters","quality").GetProperty("min").GetInt32());
            Equal(2,PropertyFilter(query,"equipment_filters","rune_sockets").GetProperty("min").GetInt32());
            Equal(0,query.GetProperty("stats")[0].GetProperty("filters").GetArrayLength());
            Equal(false,query.GetProperty("filters").GetProperty("equipment_filters").GetProperty("filters").TryGetProperty("pdps",out _));
            Equal(false,query.GetProperty("filters").GetProperty("type_filters").GetProperty("filters").TryGetProperty("category",out _));
            Equal(true,normal.Any(c=>c.Row.Field==TradeField.ExactStat&&c.Selected));
            Equal<string?>(null,BaseItemSearch.ExactBase(item with {CanonicalBaseType=null}));
            Equal<string?>(null,BaseItemSearch.ExactBase(item with {Rarity="Unique"}));
            Throws<InvalidDataException>(()=>BaseItemSearch.Choices(item,"unique",[]));
        });
        Test("base item mode retains selected ordinary, implicit and fractured stats with exact source IDs", () =>
        {
            var item=Parse("Item Class: Rings\nRarity: Rare\nExample Ring\nPearl Ring\n--------\nItem Level: 80\n--------\n{ Implicit Modifier }\n9% increased Cast Speed\n--------\n{ Fractured Prefix Modifier }\n+80 to maximum Life\n{ Suffix Modifier }\n+30% to Cold Resistance");
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Category).Where(r=>r.IsStat).ToArray();
            Equal(3,rows.Length);
            var choices=rows.Select((r,i)=>new TradeFilterChoice(r,true,TradeId:i==0?"implicit.stat_123":i==1?"fractured.stat_456":"explicit.stat_789")).ToArray();
            var baseChoices=BaseItemSearch.Choices(item,"rare",choices);
            Equal(3,baseChoices.Count(c=>c.Row.IsStat));
            Equal("implicit.stat_123,fractured.stat_456,explicit.stat_789",string.Join(",",baseChoices.Where(c=>c.Row.IsStat).Select(c=>c.TradeId)));
            Equal(true,BaseItemSearch.DefaultModifier(item,choices[1],item.Modifiers[1],2));
            Equal(false,BaseItemSearch.DefaultModifier(item,choices[0],item.Modifiers[0],2));
            Equal(false,BaseItemSearch.DefaultModifier(item,choices[2],item.Modifiers[2] with {Tier=1},2));
            Throws<InvalidDataException>(()=>BaseItemSearch.Choices(item,"normal",[choices[2]]));
            Throws<InvalidDataException>(()=>BaseItemSearch.Choices(item,"rare",[choices[1] with {TradeId="explicit.stat_456"}]));
        });
        Test("base modifier rows: real catalogue, T1/T2 defaults, crafted and desecrated opt-in", () =>
        {
            var item=Parse(Fixture("kraken-fingers-crafted-desecrated.txt"));
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Category,catalog:testTradeCatalog);
            var all=rows.Where(r=>r.Field==TradeField.ExactStat).Select(row=>
            {
                var group=item.Modifiers[int.Parse(row.Key.Split(':')[1])];
                Equal(true,BaseItemSearch.IncludesModifier(item,row,group));
                var exact=CanonicalStatResolver.Resolve(testTradeCatalog,row,group,item,matchExactSource:true);
                return (group,choice:new TradeFilterChoice(row,false,TradeId:exact.Id??""));
            }).ToArray();
            Equal(6,all.Length);
            var selected=all.Where(x=>BaseItemSearch.DefaultModifier(item,x.choice,x.group,2)).ToArray();
            Equal(2,selected.Length);
            Equal(true,selected.All(x=>x.group.Tier==1 && x.group.Source==null));
            var special=all.Where(x=>x.group.Source is "Desecrated" or "Crafted").ToArray();
            Equal(2,special.Length);
            foreach(var (group,choice) in special)
            {
                Equal(true,BaseItemSearch.HasExactSource(choice,group));
                Equal(false,BaseItemSearch.DefaultModifier(item,choice,group,2));
                var filters=Query(TradeFilters.Build(new("Standard","securable","false",
                    BaseItemSearch.Choices(item,"rare",[choice with {Selected=true}])))).GetProperty("stats")[0].GetProperty("filters");
                Equal(choice.TradeId,filters[0].GetProperty("id").GetString());
                Throws<InvalidDataException>(()=>BaseItemSearch.Choices(item,"rare",[choice with {Selected=true,TradeId="explicit.stat_123"}]));
            }
            var defaultChoices=all.Select(x=>x.choice with {Selected=BaseItemSearch.DefaultModifier(item,x.choice,x.group,2)}).ToArray();
            var query=Query(TradeFilters.Build(new("Standard","securable","false",BaseItemSearch.Choices(item,"rare",defaultChoices))));
            Equal(2,query.GetProperty("stats")[0].GetProperty("filters").GetArrayLength());
            Equal("Stalking Bracers",query.GetProperty("type").GetString());
        });
        Test("base item creates a crafting-base rule even with selected exact stats", () =>
        {
            var item=Parse(Fixture("kraken-fingers-crafted-desecrated.txt"));
            var row=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Category,catalog:testTradeCatalog)
                .Single(r=>r.Label.Contains("to Level of all Melee Skills"));
            var group=item.Modifiers[int.Parse(row.Key.Split(':')[1])];
            var res=CanonicalStatResolver.Resolve(testTradeCatalog,row,group,item,matchExactSource:true);
            Equal(true,res.Resolved);
            var choice=new TradeFilterChoice(row,true,Minimum:"2",TradeId:res.Id!);
            var draft=new TradeDraft("Standard","securable","false",BaseItemSearch.Choices(item,"rare",[choice]));
            var starter=CommunityPackText();
            var editor=new CommunityRuleEditorDraft(starter,starter);
            var id=new SearchRuleSeed(item,draft) { BaseComparison=true }.AddTo(editor,out var missing);
            Equal(0,missing.Length);
            var rule=editor.Rules.Single(x=>(string?)x["id"]==id);
            Equal("crafting-base",(string?)rule["category"]);
            Equal(false,(bool)rule["enabled"]!);
            rule["enabled"]=true;
            Equal(true,ParseRules(editor.ValidatedText()).Evaluate(item,"Standard").Matches.Any(m=>m.Id==id));
        });
        Test("base exact-origin rule round trip matches only its original source and preserves search IDs", () =>
        {
            var item=Parse(Fixture("victory-gutter-weapon-comparison.txt"));
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Category,catalog:testTradeCatalog);
            var mod=rows.Single(r=>r.Key=="mod:5:0");
            const string source="desecrated.stat_9187492", comparable="explicit.stat_9187492";
            var choice=new TradeFilterChoice(mod,true,Minimum:"2",TradeId:source);
            var draft=new TradeDraft("Standard","securable","false",BaseItemSearch.Choices(item,"rare",[choice]));
            var starter=CommunityPackText();
            var editor=new CommunityRuleEditorDraft(starter,starter);
            var id=new SearchRuleSeed(item,draft) { BaseComparison=true }.AddTo(editor,out var missing);
            Equal(0,missing.Length);
            foreach(var entry in editor.Rules) entry["enabled"]=(string?)entry["id"]==id;
            var rules=ParseRules(editor.ValidatedText());
            var evaluation=rules.Evaluate(item,"Standard");
            Equal(id,evaluation.Matches.Single().Id);
            Equal(false,rules.Evaluate(Parse(item.RawText.Replace("Desecrated Suffix Modifier","Suffix Modifier")),"Standard").Matches.Any(m=>m.Id==id));
            var observed=CanonicalStatResolver.Observe(item,testTradeCatalog).Where(s=>s.Key==mod.Key).ToArray();
            Equal(true,observed.Any(s=>s.Id==comparable));
            Equal(true,observed.Any(s=>s.Id==source));
            var broad=draft with {Choices=draft.Choices.Select(c=>c.Row.Key==mod.Key?c with {TradeId=comparable}:c).ToArray()};
            var narrowed=broad with {Choices=CommunitySearchSelection.Apply(broad.Choices,evaluation,90)};
            Equal(source,narrowed.Choices.Single(c=>c.Row.Key==mod.Key).TradeId);
            Equal(false,new CommunityInspectionSearch().TrySchedule(evaluation,broad,true));
            Equal(true,new CommunityInspectionSearch().TrySchedule(evaluation,narrowed,true));
        });
        Test("base exact modifier visibility: weapons, jewels, magic flasks, not runes or endgame duplicates", () =>
        {
            foreach(string fixture in new[]{"advanced-bow.txt","damnation-sliver-jewel.txt","dense-life-flask.txt","community-dagger-plate-piercer.txt"})
            {
                var item=Parse(Fixture(fixture));
                Equal(true,InspectionPageLayout.For(item).HasModeSwitch);
                var rows=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Category,catalog:testTradeCatalog);
                var originals=rows.Where(r=>r.Field==TradeField.ExactStat).Select(r=>new InspectionRow(r,
                    item.Modifiers[int.Parse(r.Key.Split(':')[1])],false,false)).ToArray();
                var included=originals.Where(r=>BaseItemSearch.IncludesModifier(item,r.Row,r.Group)).ToArray();
                Equal(true,included.Length>0);
                Equal(0,InspectionPageLayout.For(item).AsBase().Hidden(item,included).Count);
                Equal(true,included.Any(r=>r.Group?.Kind is ModifierKind.Prefix or ModifierKind.Suffix));
            }
            var sword=Parse(Fixture("compact-affixes.txt"));
            var rune=TradeFilters.Rows(sword,calculator.Calculate(sword),null,TradeMode.Category).First(r=>r.Key=="mod:0:0");
            Equal(false,BaseItemSearch.IncludesModifier(sword,rune,sword.Modifiers[0]));
            var tablet=Parse(Fixture("delirium-tablet.txt"));
            Equal(false,InspectionPageLayout.For(tablet).HasModeSwitch);
            Equal<string?>(null,BaseItemSearch.ExactBase(tablet));
            Equal<TradeFilterRow?>(null,BaseItemSearch.EmptyModifierRow(tablet));
        });
        Test("base open slots: jewel-specific capacity, fracture and hybrid counting, no guesses", () =>
        {
            var jewel=Parse(Fixture("damnation-sliver-jewel.txt"));
            var row=BaseItemSearch.EmptyModifierRow(jewel)!;
            Equal("pseudo:empty-suffix",row.Key);
            Equal<decimal?>(1,row.Actual);
            var id=CanonicalStatResolver.Resolve(testTradeCatalog,row,null,jewel).Id;
            Equal("pseudo.pseudo_number_of_empty_suffix_mods",id);
            var choices=BaseItemSearch.Choices(jewel,"rare",[new TradeFilterChoice(row,true,Minimum:"1",TradeId:id!)]);
            var query=Query(TradeFilters.Build(new("Standard","securable","false",choices)));
            Equal(id,query.GetProperty("stats")[0].GetProperty("filters")[0].GetProperty("id").GetString());
            var dagger=Parse(Fixture("community-dagger-plate-piercer.txt"));
            Equal<TradeFilterRow?>(null,BaseItemSearch.EmptyModifierRow(dagger)); // full magic item, hybrid is one prefix
            var partial=dagger with {Modifiers=dagger.Modifiers.Take(2).ToArray()};
            Equal("pseudo:empty-suffix",BaseItemSearch.EmptyModifierRow(partial)?.Key);
            var fracture=partial with {Modifiers=partial.Modifiers.Select(g=>g.Kind==ModifierKind.Prefix?g with {Source="Fractured"}:g).ToArray()};
            Equal<decimal?>(1,BaseItemSearch.EmptyModifierRow(fracture)?.Actual);
            Equal<TradeFilterRow?>(null,BaseItemSearch.EmptyModifierRow(partial with {States=["Corrupted"]}));
            Equal<TradeFilterRow?>(null,BaseItemSearch.EmptyModifierRow(partial with {Modifiers=partial.Modifiers.Select(g=>g with {RawHeader=null}).ToArray()}));
            var wrong=new TradeFilterChoice(row,true,TradeId:"pseudo.pseudo_number_of_empty_affix_mods");
            Throws<InvalidDataException>(()=>BaseItemSearch.Choices(jewel,"rare",[wrong]));
        });
    }
}
