// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void RunPseudoStats()
    {
        Test("trade uses one elemental resistance pseudo even for single elements, keeping chaos separate", () =>
        {
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            foreach(var (stat,sum,chaos) in new[]{
                ("+30% to Fire Resistance",30,0),("+21% to Cold Resistance",21,0),
                ("+17% to Lightning Resistance",17,0),("+12% to Fire and Cold Resistances",24,0),
                ("+10% to all Elemental Resistances",30,0),("+17% to Lightning and Chaos Resistances",17,17),
                ("+15% to Chaos Resistance",0,15),
                ("+30% to Fire Resistance\n"+Affix("Suffix","cold","+20% to Cold Resistance"),50,0)})
            {
                var item=Parse("Item Class: Rings\nRarity: Rare\nExample Ring\nPearl Ring\n--------\nItem Level: 80\n--------\n"+Affix("Suffix","res",stat));
                foreach(var mode in new[]{TradeMode.Pseudo,TradeMode.Category})
                {
                    var rows=TradeFilters.Rows(item,calculator.Calculate(item),pseudo.Calculate(item),mode,catalog:catalog);
                    var totals=rows.Where(r=>r.Field==TradeField.PseudoStat).ToArray();
                    Equal((sum>0?1:0)+(chaos>0?1:0),totals.Length);
                    Equal(true,rows.Any(r=>r.Field==TradeField.ExactStat));
                    if(chaos>0) Equal((decimal?)chaos,totals.Single(r=>r.Key=="pseudo:chaos-res").Actual);
                    if(sum==0) continue;
                    var row=totals.Single(r=>r.Key=="pseudo:ele-res-sum");
                    Equal("Total Elemental Resistance",row.Label);
                    Equal((decimal?)sum,row.Actual);
                    Equal(false,InspectionLayout.HiddenInCompact(InspectionKind.Equipment,
                        totals.Select(r=>new InspectionRow(r,null,false,false)).ToArray()).Contains(row.Key));
                    var id=CanonicalStatResolver.Resolve(catalog,row,null).Id!;
                    var link=TradeFilters.Build(new("Example League","securable","any",[new TradeFilterChoice(row,true,"10",TradeId:id)]));
                    var filter=Query(link).GetProperty("stats")[0].GetProperty("filters").EnumerateArray().Single();
                    Equal("pseudo.pseudo_total_elemental_resistance",filter.GetProperty("id").GetString());
                }
            }
        });
        Test("pseudo elemental contribution expands once into each resistance", () => {var r=Pseudo(Affix("Suffix","all","+10(8-12)% to all Elemental Resistances")); foreach(var id in new[]{"fire-res","cold-res","lightning-res"}) Equal(10m,Row(r,id).Value); Equal(30m,Row(r,"ele-res-sum").Value); Equal(30m,Row(r,"res-sum").Value); Equal(1,r.RecognizedLines);});
        Test("pseudo resistance sums include chaos only in full resistance sum", () => {var r=Pseudo(string.Join("\n",Affix("Suffix","all","+10% to all Elemental Resistances"),Affix("Suffix","fire","+35% to Fire Resistance"),Affix("Suffix","chaos","+15% to Chaos Resistance"))); Equal(45m,Row(r,"fire-res").Value); Equal(65m,Row(r,"ele-res-sum").Value); Equal(80m,Row(r,"res-sum").Value);});
        Test("pseudo dual resistances expand without double counting", () => {var r=Pseudo(Affix("Suffix","dual","+12% to Fire and Cold Resistances")); Equal(12m,Row(r,"fire-res").Value); Equal(12m,Row(r,"cold-res").Value); Equal(24m,Row(r,"ele-res-sum").Value); Equal(false,r.Rows.Any(x=>x.Id=="lightning-res"));});
        Test("pseudo attributes sum individual dual and all attributes", () => {var r=Pseudo(string.Join("\n",Affix("Suffix","all","+10 to all Attributes"),Affix("Suffix","dual","+5 to Strength and Dexterity"),Affix("Suffix","int","+3 to Intelligence"))); Equal(15m,Row(r,"strength").Value); Equal(15m,Row(r,"dexterity").Value); Equal(13m,Row(r,"intelligence").Value); Equal(43m,Row(r,"attribute-sum").Value);});
        Test("pseudo life combines flat life and strength including all attributes", () => {
            var r=Pseudo(string.Join("\n",Affix("Prefix","life","+80 to maximum Life"),
                Affix("Suffix","strength","+20 to Strength"),Affix("Suffix","all","+10 to all Attributes")));
            Equal(140m,Row(r,"life").Value);
            Equal(30m,Row(r,"strength").Value);
            Equal(3,Row(r,"life").Contributions.Count);
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var item=Parse("Item Class: Body Armours\nRarity: Rare\nExample\nExample Base\n--------\nArmour: 100\n--------\nItem Level: 80\n--------\n"+
                Affix("Prefix","life","+80 to maximum Life")+"\n"+Affix("Suffix","strength","+20 to Strength"));
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),pseudo.Calculate(item),TradeMode.Pseudo,catalog:catalog);
            var life=rows.Single(x=>x.Key=="pseudo:life");
            Equal(120m,life.Actual!.Value);
            Equal("pseudo.pseudo_total_life",CanonicalStatResolver.Resolve(catalog,life,null,item).Id);
        });
        Test("pseudo negative and zero rolls remain numeric contributions", () => {var r=Pseudo(string.Join("\n",Affix("Suffix","minus","-5% to Fire Resistance"),Affix("Suffix","plus","+5% to Fire Resistance"))); Equal(0m,Row(r,"fire-res").Value); Equal(2,Row(r,"fire-res").Contributions.Count);});
        Test("pseudo conditional and unfamiliar wording are not matched", () => {var r=Pseudo(Affix("Suffix","conditional","+35% to Fire Resistance while Moving\n+20 to Strength if you have Rage\n+5% to maximum Fire Resistance")); Equal(0,r.Rows.Count); Equal(3,r.UnrecognizedLines);});
        Test("pseudo unknown basic text and unsupported special sources remain unclassified", () => {var r=Pseudo("+10% to Fire Resistance\n"+Affix("Unknown Suffix","special","+20% to Cold Resistance")); Equal(0,r.Rows.Count); Equal(2,r.UnrecognizedLines);});
        Test("Kraken Fingers recognizes crafted plus desecrated chaos resistance and can build the official pseudo filter", () => {
            var item = Parse(Fixture("kraken-fingers-crafted-desecrated.txt"));
            Equal(6, item.Modifiers.Count);
            Equal("Desecrated", item.Modifiers[4].Source);
            Equal("Crafted", item.Modifiers[5].Source);
            var result = pseudo.Calculate(item);
            Equal(2, result.RecognizedLines);
            Equal(4, result.UnrecognizedLines);
            Equal(33m, Row(result,"chaos-res").Value);
            Equal(2, Row(result,"chaos-res").Contributions.Count);
            Equal(17m, Row(result,"lightning-res").Value);
            Equal(17m, Row(result,"ele-res-sum").Value);
            Equal(50m, Row(result,"res-sum").Value);
            Equal(false, result.Rows.Any(r=>r.Id=="fire-res" || r.Id=="cold-res"));
            var rows = TradeFilters.Rows(item, calculator.Calculate(item), result, TradeMode.Category);
            var row = rows.Single(r=>r.Key=="pseudo:chaos-res");
            Equal("mod:4:0,mod:5:0", string.Join(",", row.SourceKeys));
            Equal("29", TradeFilters.SuggestedMinimum(row,90));
            var catalog = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var resolution = CanonicalStatResolver.Resolve(catalog,row,null);
            Equal("pseudo.pseudo_total_chaos_resistance",resolution.Id);
            Equal("explicit.stat_3465022881",CanonicalStatResolver.Resolve(catalog,rows.Single(r=>r.Key=="mod:4:0"),item.Modifiers[4],item).Id);
            Equal("desecrated.stat_3465022881",CanonicalStatResolver.Resolve(catalog,rows.Single(r=>r.Key=="mod:4:0"),item.Modifiers[4],item,true).Id);
            Equal("explicit.stat_2923486259",CanonicalStatResolver.Resolve(catalog,rows.Single(r=>r.Key=="mod:5:0"),item.Modifiers[5],item).Id);
            Equal("crafted.stat_2923486259",CanonicalStatResolver.Resolve(catalog,rows.Single(r=>r.Key=="mod:5:0"),item.Modifiers[5],item,true).Id);
            Equal("explicit.stat_2923486259",CanonicalStatResolver.Resolve(catalog,rows.Single(r=>r.Key=="mod:5:0"),item.Modifiers[5] with { Source="Master Crafted" },item).Id);
            var link = TradeFilters.Build(new("Example League","available","any",[
                new TradeFilterChoice(row,true,"29",TradeId:resolution.Id!)
            ]));
            var filter = JsonSerializer.Deserialize<JsonElement>(link.Json).GetProperty("stats")[0].GetProperty("filters")[0];
            Equal("pseudo.pseudo_total_chaos_resistance",filter.GetProperty("id").GetString());
            Equal(29m,filter.GetProperty("value").GetProperty("min").GetDecimal());
            // Display policy is tested without loading WPF.
            Equal("CraftedMod",ModifierVisual.TextColorKey(item.Modifiers[5]));
            Equal("CraftedMod",ModifierVisual.SourceAccentKey(item.Modifiers[5]));
            Equal<string?>(null,ModifierVisual.BackgroundKey(item.Modifiers[5]));
            Equal("DesecratedModTint",ModifierVisual.BackgroundKey(item.Modifiers[4]));
            Equal("DesecratedModAccent",ModifierVisual.SourceAccentKey(item.Modifiers[4]));
            Equal("ExplicitMod",ModifierVisual.TextColorKey(item.Modifiers[4]));
            Equal<string?>(null,ModifierVisual.BackgroundKey(item.Modifiers[3]));
        });
        Test("pseudo all three dual chaos combinations count once per component", () => {
            foreach (var (element,id) in new[]{("Fire","fire-res"),("Cold","cold-res"),("Lightning","lightning-res")})
            {
                var result=Pseudo(Affix("Desecrated Suffix","combined",$"+17(13-17)% to {element} and Chaos Resistances"));
                Equal(1,result.RecognizedLines);
                Equal(17m,Row(result,id).Value);
                Equal(17m,Row(result,"chaos-res").Value);
                Equal(17m,Row(result,"ele-res-sum").Value);
                Equal(34m,Row(result,"res-sum").Value);
            }
        });
        Test("pseudo explicit source opt-in includes known crafted and fractured unconditional contributions only", () => {
            var r=Pseudo(string.Join("\n",Affix("Crafted Suffix","crafted","+16(16-19)% to Chaos Resistance"),
                "{ Master Crafted Modifier (Rank: 1) }\n+10% to Chaos Resistance (crafted)",
                Affix("Fractured Suffix","fractured","+5% to Chaos Resistance"),
                Affix("Unknown Suffix","unknown","+99% to Chaos Resistance"),
                Affix("Desecrated Suffix","conditional","+99% to Chaos Resistance while Moving")));
            Equal(31m,Row(r,"chaos-res").Value);
            Equal(3,r.RecognizedLines);
            Equal(2,r.UnrecognizedLines);
            var contextual=Pseudo(Affix("Crafted Prefix","crafted","80% increased Physical Damage"),"Bows","Physical Damage: 10-20");
            Equal(0,contextual.Rows.Count);
        });
        Test("pseudo out of range and malformed annotations do not contribute", () => {var r=Pseudo(Affix("Suffix","bad","+25(10-20)% to Fire Resistance\n+15(20-10)% to Cold Resistance\n+10(unknown)% to Lightning Resistance")); Equal(0,r.Rows.Count); Equal(3,r.UnrecognizedLines);});
        Test("pseudo duplicate stat inside one affix is not counted twice", () => {var r=Pseudo(Affix("Suffix","duplicate","+10% to Fire Resistance\n+5% to Fire Resistance")); Equal(0,r.Rows.Count); Equal(0,r.RecognizedLines);});
        Test("pseudo physical and hybrid share one weapon-context summary without DPS change", () => {var item=Parse(Fixture("pseudo-demo.txt")); var r=pseudo.Calculate(item); var row=Row(r,"weapon-phys"); Equal(120m,row.Value); Equal("weapon-context",row.Scope); Equal(2,row.Contributions.Count); Equal(240m,calculator.Calculate(item).Total!.Value); Equal(5,r.RecognizedLines); Equal(1,r.UnrecognizedLines); Equal(65m,Row(r,"ele-res-sum").Value); Equal(45m,Row(r,"attribute-sum").Value);});
        Test("pseudo split bars keep distinct physical affixes and original tiers", () => {var row=Row(pseudo.Calculate(Parse(Fixture("pseudo-demo.txt"))),"weapon-phys"); var bars=ModifierVisual.SummaryBars(row); Equal(2,bars.Count); Equal("P1",bars[0].Label); Equal("P2",bars[1].Label); Equal(0.5,bars[0].Bar.Fraction); Equal(0.5,bars[1].Bar.Fraction); Equal(23.0,bars[0].Bar.TrackWidth);});
        Test("pseudo aggregate never splits across unlike stats", () => {var r=pseudo.Calculate(Parse(Fixture("pseudo-demo.txt"))); Equal(0,ModifierVisual.SummaryBars(Row(r,"ele-res-sum")).Count); Equal(0,ModifierVisual.SummaryBars(Row(r,"attribute-sum")).Count); Equal(2,ModifierVisual.SummaryBars(Row(r,"fire-res")).Count);});
        Test("pseudo no split if one contribution lacks a roll range", () => {var r=Pseudo(string.Join("\n",Affix("Suffix","a","+10(5-15)% to Fire Resistance"),Affix("Suffix","b","+20% to Fire Resistance"))); Equal(30m,Row(r,"fire-res").Value); Equal(0,ModifierVisual.SummaryBars(Row(r,"fire-res")).Count);});
        Test("pseudo global and weapon-context physical damage do not mix", () => {var r=Pseudo(string.Join("\n",Affix("Prefix","local","80% increased Physical Damage"),Affix("Prefix","global","20% increased Global Physical Damage")),"Bows","Physical Damage: 10-20\nAttacks per Second: 1.5"); Equal(80m,Row(r,"weapon-phys").Value); Equal(20m,Row(r,"global-phys").Value);});
        Test("pseudo unclassified physical damage is not inferred on other item classes", () => {var r=Pseudo(Affix("Prefix","unknown","80% increased Physical Damage"),"Body Armours","Physical Damage: 10-20"); Equal(0,r.Rows.Count);});
        Test("pseudo weapon rule requires physical damage property", () => {var r=Pseudo(Affix("Prefix","unknown","80% increased Physical Damage"),"Bows","Attacks per Second: 1.5"); Equal(0,r.Rows.Count);});
        var pseudoDocument=JsonSerializer.Deserialize<PseudoRuleDocument>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"data","pseudo-stats.en.json")),new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Test("pseudo rule validation rejects unknown and duplicate targets", () => {var r=pseudoDocument.Rules[0]; Throws<InvalidDataException>(()=>PseudoStats.Create(pseudoDocument with { Rules=[r with {Targets=["missing"]}] })); Throws<InvalidDataException>(()=>PseudoStats.Create(pseudoDocument with { Rules=[r with {Targets=[r.Targets[0],r.Targets[0]]}] }));});
        Test("pseudo rule validation rejects mixed units and local global sums", () => {var a=pseudoDocument.Aggregates[0]; Throws<InvalidDataException>(()=>PseudoStats.Create(pseudoDocument with { Aggregates=[a with {Inputs=["fire-res","strength"]}] })); Throws<InvalidDataException>(()=>PseudoStats.Create(pseudoDocument with { Aggregates=[a with {Inputs=["weapon-phys","global-phys"]}] }));});
        Test("pseudo rule validation rejects duplicate templates and unsupported schema", () => {var r=pseudoDocument.Rules[0]; Throws<InvalidDataException>(()=>PseudoStats.Create(pseudoDocument with {Rules=[r,r with {Id="other"}]})); Throws<InvalidDataException>(()=>PseudoStats.Create(pseudoDocument with {SchemaVersion=99}));});
        Test("pseudo source opt-in is validated and legacy rule sets stay conservative", () => {
            var rule=pseudoDocument.Rules.Single(r=>r.Id=="chaos-res");
            Throws<InvalidDataException>(()=>PseudoStats.Create(pseudoDocument with {Rules=[rule with {Sources=["Unknown"]}]}));
            var weapon=pseudoDocument.Rules.Single(r=>r.Id=="weapon-phys");
            Throws<InvalidDataException>(()=>PseudoStats.Create(pseudoDocument with {Rules=[weapon with {Sources=["Crafted"]}]}));
            var legacy=PseudoStats.Create(pseudoDocument with {Rules=[rule with {Kinds=["Prefix","Suffix","Implicit","Explicit"],Sources=[]}]});
            Equal(0,legacy.Calculate(Parse(Fixture("kraken-fingers-crafted-desecrated.txt"))).Rows.Count);
        });
        Test("pseudo numeric overflow never produces a misleading partial result", () => {var r=Pseudo(string.Join("\n",Affix("Suffix","a","+79228162514264337593543950335 to Strength"),Affix("Suffix","b","+1 to Strength"))); Equal(0,r.Rows.Count); Equal(true,r.Warning is not null);});
    }
}
