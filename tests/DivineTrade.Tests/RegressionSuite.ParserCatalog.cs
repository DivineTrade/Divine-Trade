// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void ParserCatalog()
    {
        Test("EE2-inspired: markup and zero-width spaces are normalized while raw clipboard survives", () =>
        {
            var raw = "Item Class: Bows\nRarity: Rare\nName\nBase\n--------\n{ Suffix Modifier }\n38(35-40)% increased [Critical|Critical Hit] Chance\u200B\n(An explanatory note\nspanning two lines.)\n+12 to [Strength]";
            var i = Parse(raw);
            Equal(raw, i.RawText);
            Equal(2, i.Modifiers.Single().Lines.Count);
            Equal("38% increased Critical Hit Chance", TradeFilters.DisplayText(i.Modifiers[0].Lines[0]));
            Equal("+12 to Strength", i.Modifiers[0].Lines[1].Raw);
            Equal(false, parser.TryParse("--------\n\u200B\n--------", out _));
            Equal(2, Body("{ Future Format }\n(Unknown effect)\nOther effect").Modifiers.Single().Lines.Count);
        });
        Test("EE2-inspired: literal numeric constants do not collide and are not the roll", () =>
        {
            var cat = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory, "data", "trade-stats.en.json"));
            var i = Body("{ Suffix Modifier }\n12% increased Attack Speed per 20 Dexterity");
            var row = TradeFilters.Rows(i, calculator.Calculate(i), null, TradeMode.Exact, catalog: cat).Single(r => r.IsStat);
            Equal<decimal?>(12, row.Actual);
            Equal("explicit.stat_720908147", CanonicalStatResolver.Resolve(cat, row, i.Modifiers[0], i).Id);
            Equal("explicit.stat_889691035", cat.Candidates("12% increased Attack Speed per 10 Dexterity", ModifierKind.Prefix).Single().Id);
            Equal(0, cat.Candidates("12% increased Attack Speed per 19 Dexterity", ModifierKind.Prefix).Count);
            Equal(0, cat.Candidates("-12% increased Attack Speed per 20 Dexterity", ModifierKind.Prefix).Count);
        });
        Test("EE2-inspired: literal-only numeric stat and unscalable stat are presence filters", () =>
        {
            using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
                {"result":[{"label":"Explicit","entries":[{"id":"explicit.stat_1","text":"Every 5 seconds, gain Rage"},{"id":"explicit.stat_2","text":"#% increased Attack Speed"}]}]}
                """));
            var cat = TradeStatCatalog.Load(stream);
            var i = Body("{ Prefix Modifier }\nEvery 5 seconds, gain Rage\n10% increased Attack Speed — Unscalable Value");
            var rows = TradeFilters.Rows(i, calculator.Calculate(i), null, TradeMode.Exact, catalog: cat).Where(x => x.IsStat).ToArray();
            Equal<decimal?>(null, rows[0].Actual);
            Equal<decimal?>(null, rows[1].Actual);
            Equal("explicit.stat_2", CanonicalStatResolver.Resolve(cat, rows[1], i.Modifiers[0], i).Id);
        });
        Test("EE2-inspired: exact multiline effect is one trade row; independent hybrid stays separate", () =>
        {
            var cat = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory, "data", "trade-stats.en.json"));
            var i = Body("{ Unique Modifier }\n43% increased Rarity of Items found\nYour other Modifiers to Rarity of Items found do not apply\n{ Prefix Modifier }\n+100 to maximum Life\n+50 to maximum Mana");
            var rows = TradeFilters.Rows(i,calculator.Calculate(i),null,TradeMode.Exact,catalog:cat).Where(r=>r.IsStat).ToArray();
            Equal(3, rows.Length);
            Equal("mod:0:0,mod:0:1", string.Join(",", rows[0].SourceKeys));
            var result=CanonicalStatResolver.Resolve(cat, rows[0], i.Modifiers[0], i);
            Equal<string?>(null,result.Id); // same exact full text occurs twice
            Equal(true,result.Candidates.Contains("explicit.stat_1602191394"));
            Equal(true,result.Candidates.Contains("explicit.stat_2261942307"));
            Equal<decimal?>(43, rows[0].Actual);
            Equal("mod:1:0",rows[1].Key);
            Equal("mod:1:1",rows[2].Key);
            var unique=Body("{ Unique Modifier }\nWhen a Party Member in your Presence Casts a Spell, you\nSacrifice 15% of Mana and they Leech that Mana");
            var one=TradeFilters.Rows(unique,calculator.Calculate(unique),null,TradeMode.Exact,catalog:cat).Single(r=>r.IsStat);
            Equal("explicit.stat_603021645",CanonicalStatResolver.Resolve(cat,one,unique.Modifiers[0],unique).Id);
            Equal<decimal?>(15,one.Actual);
        });
        Test("EE2-inspired: overlapping pseudo fragments of a combined restriction are excluded", () =>
        {
            var cat = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory, "data", "trade-stats.en.json"));
            var i = Body("{ Prefix Modifier }\n43% increased Rarity of Items found\nYour other Modifiers to Rarity of Items found do not apply");
            var result = pseudo.Calculate(i);
            var rows = TradeFilters.Rows(i, calculator.Calculate(i), result, TradeMode.Category, catalog: cat);
            Equal(false, rows.Any(r => r.Key == "pseudo:item-rarity"));
            Equal(1, rows.Count(r => r.Field == TradeField.ExactStat));
        });
        Test("EE2-inspired: additional rune tag and fractured precedence", () =>
        {
            var cat = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var i = Body("Adds 2 to 60 Lightning Damage (added rune)\n--------\n{ Fractured Desecrated Prefix Modifier }\n+42 to maximum Life");
            Equal(ModifierKind.Rune, i.Modifiers[0].Kind);
            Equal("Fractured",i.Modifiers[1].Source);
            var row=TradeFilters.Rows(i, calculator.Calculate(i), null, TradeMode.Category, catalog:cat).Single(r=>r.Key=="mod:0:0");
            Equal("rune.stat_3336890334", CanonicalStatResolver.Resolve(cat,row,i.Modifiers[0],i).Id);
            Equal(0, cat.Candidates("+42 to maximum Life", ModifierKind.Prefix, "Future").Count);
        });
        Test("EE2-inspired: fixed advanced roll and repeated identical range preserve display", () =>
        {
            var i = Body("{ Prefix Modifier }\nAdds 10(10) to 10(10) Cold Damage to Attacks");
            var line=i.Modifiers.Single().Lines.Single();
            Equal(2,line.Rolls.Count);
            Equal("Adds 10 to 10 Cold Damage to Attacks",TradeFilters.DisplayText(line));
            Equal<decimal?>(10,TradeFilters.Rows(i, calculator.Calculate(i), null, TradeMode.Exact).Single(r=>r.IsStat).Actual);
        });
        Test("Flask properties and usage never become trade modifiers",()=>{
            var bases=CommunityBaseCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","community-bases.en.json"));
            var parserWithBases=new ItemParser(schema,bases);
            var raw=Fixture("dense-life-flask.txt");
            var flaskCatalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            foreach(var copy in new[]{raw,raw.Replace("Life","Mana").Replace("920 Mana over 2,10 (augmented)","165 (augmented) Mana over 2.50")})
            {
                if(!parserWithBases.TryParse(copy,out var result) || result==null)throw new Exception("Flask parse failed");
                Equal(copy,result.RawText);
                Equal(copy==raw?"Ultimate Life Flask":"Ultimate Mana Flask",BaseItemSearch.ExactBase(result));
                Equal("0 Charges",result.Properties.Single(p=>p.Label=="Currently has").Value);
                Equal("10 of 123 (augmented) Charges on use",result.Properties.Single(p=>p.Label=="Consumes").Value);
                Equal(true,result.Properties.Any(p=>p.Label=="Recovers"));
                Equal(2,result.Modifiers.Count);
                Equal(ModifierKind.Prefix,result.Modifiers[0].Kind);
                Equal(ModifierKind.Suffix,result.Modifiers[1].Kind);
                var mods=TradeFilters.Rows(result,calculator.Calculate(result),null,TradeMode.Category)
                    .Where(r=>r.Field==TradeField.ExactStat).ToArray();
                Equal(2,mods.Length);
                Equal("44% increased Recovery rate",mods[0].Label);
                Equal("64% increased maximum Charges",mods[1].Label);
                Equal("explicit.stat_173226756",CanonicalStatResolver.Resolve(flaskCatalog,mods[0],result.Modifiers[0],result).Id);
                Equal("explicit.stat_1366840608",CanonicalStatResolver.Resolve(flaskCatalog,mods[1],result.Modifiers[1],result).Id);
            }
        });
    }
}
