// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void TradeMappingAndUniqueParser()
    {

        Test("Damnation Sliver parses only three jewel modifiers and preserves the instruction in raw source", () =>
        {
            var raw=Fixture("damnation-sliver-jewel.txt");
            var item=Parse(raw);
            const string instruction="Place into an allocated Jewel Socket on the Passive Skill Tree. Right click to remove from the Socket.";
            Equal(raw,item.RawText);
            Equal(true,item.OtherSections.SelectMany(s=>s.Lines).Contains(instruction));
            Equal(3,item.Modifiers.Count);
            Equal("Prefix,Prefix,Suffix",string.Join(",",item.Modifiers.Select(m=>m.Kind)));
            Equal(true,item.Modifiers.All(m=>m.Tier==1));
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Category)
                .Where(r=>r.Field==TradeField.ExactStat).ToArray();
            Equal(3,rows.Length);
            var choices=ResolveExactRows(item);
            Equal("explicit.stat_2653955271,explicit.stat_2843214518,explicit.stat_2968503605",
                string.Join(",",choices.Select(c=>c.TradeId)));
            Equal("7,9,11",string.Join(",",choices.Select(c=>c.Minimum)));
            Equal(3,Query(Link(choices)).GetProperty("stats")[0].GetProperty("filters").GetArrayLength());
            // Known UI instructions no longer make an otherwise complete advanced
            // item uncertain when evaluating NOT conditions on its actual mods.
            var rule=ParseRules(PersonalCommunityPack("""{"not":{"tradeStat":{"id":"explicit.stat_681332047"}}}"""));
            Equal(1,rule.Evaluate(item).Matches.Count);
        });
        Test("usage instruction sections recognize whitespace variations in both basic and advanced copies", () =>
        {
            var raw=Fixture("damnation-sliver-jewel.txt");
            foreach(var variant in new[]{
                raw.Replace("Passive Skill Tree. Right click","Passive Skill Tree.\nRight click"),
                raw.Replace("Passive Skill Tree.","Passive  Skill\nTree."),
                raw.Replace("Passive Skill Tree. Right click","Passive Skill Tree.\n--------\nRight click"),
                raw.Replace("Right click to remove from the Socket.",""),
                raw.Replace("Place into an allocated Jewel Socket on the Passive Skill Tree.","")
            })
                Equal(3,Parse(variant.Replace("\n","\r\n")).Modifiers.Count);
            var basic=string.Join("\n",raw.Split('\n').Where(l=>!l.StartsWith('{')));
            Equal(3,Parse(basic).Modifiers.Count);
            var corrupted=Parse(raw+"\n--------\nCorrupted");
            Equal("Corrupted",corrupted.States.Single());Equal(3,corrupted.Modifiers.Count);
            // No blanket footer suppression: legitimate and new wording survive.
            var future=Parse(raw+"\n--------\n20% increased Damage while Socketed in a Jewel Socket");
            Equal(4,future.Modifiers.Count);
            Equal("20% increased Damage while Socketed in a Jewel Socket",future.Modifiers.Last().Lines.Single().Raw);
            var known=Parse(raw+"\n--------\n{ Suffix Modifier }\nCannot be Frozen");
            Equal(4,known.Modifiers.Count);
            Equal("Cannot be Frozen",known.Modifiers.Last().Lines.Single().Raw);
        });
        Test("Evergrasping Ring keeps four official stats and preserves flavour only in source", () => {
            var raw = Fixture("unique-evergrasping-ring.txt");
            var item = Parse(raw);
            Equal(raw, item.RawText);
            Equal(4, item.Modifiers.Count);
            var choices = ResolveExactRows(item);
            Equal("implicit.stat_2891184298,explicit.stat_1050105434,explicit.stat_4258251165,explicit.stat_1224838456",
                string.Join(",", choices.Select(c => c.TradeId)));
            Equal("74", choices[1].Minimum);
            Equal(4, Query(Link(choices)).GetProperty("stats")[0].GetProperty("filters").GetArrayLength());
            Equal(4, Parse(raw + "\n--------\nCorrupted").Modifiers.Count);
            var prefix = raw[..raw.LastIndexOf("--------", StringComparison.Ordinal)];
            Equal(5, Parse(prefix + "--------\n{ Unique Modifier }\nCannot be Frozen").Modifiers.Count);
            Equal(4, Parse(prefix + "--------\nIn the year 1200, only 10% returned.").Modifiers.Count);
            Equal(5, Parse(prefix + "--------\nCannot be Frozen (implicit)").Modifiers.Count);
        });
        Test("Sunken Vessel retains numeric and presence-only mods but excludes quoted flavour", () => {
            CheckUniqueFixture("unique-sunken-vessel.txt", [
                "179(120-180)% increased Armour and Evasion",
                "+100(80-120) to maximum Life",
                "30% reduced Life Recovery rate",
                "33% chance to avoid Projectiles",
                "Physical Damage of Enemies Hitting you is Unlucky",
                "Convert All Armour to Evasion Rating — Unscalable Value"
            ], "- Captain Sventura, the Unlucky");
        });
        Test("Gloomform retains unscalable mods and granted skill but excludes multiline flavour", () => {
            CheckUniqueFixture("unique-gloomform.txt", [
                "126(100-150)% increased Evasion and Energy Shield",
                "+15(10-20) to Dexterity",
                "+19(10-20)% to Fire Resistance",
                "20% reduced Light Radius",
                "Evasion Rating is doubled while Sprinting — Unscalable Value",
                "Enemies in your Presence are Blinded — Unscalable Value"
            ], "- Kylian Cyaxan");
            var item = Parse(Fixture("unique-gloomform.txt"));
            Equal("Level 17 Shadow Illusion", item.Properties.Single(p => p.Label == "Grants Skill").Value);
        });
        Test("unique footer detection is structural and independent of item name or flavour wording", () => {
            const string head = "Item Class: Rings\nRarity: Unique\nArbitrary Future Item\nRing\n--------\n";
            const string mods = "{ Unique Modifier }\nCannot be Frozen\n{ Unique Modifier }\n+42 to maximum Life";
            const string flavour = "\n--------\nYear 1200: only 10% returned.\n--------\nAnother note.\n--------\nCorrupted";
            var item = Parse(head + mods + flavour);
            Equal(2, item.Modifiers.Count);
            Equal("Cannot be Frozen", item.Modifiers[0].Lines.Single().Raw);
            Equal("Corrupted", item.States.Single());
            Equal(true, item.OtherSections.SelectMany(s => s.Lines).Contains("Year 1200: only 10% returned."));
            Equal(2, Parse(head + mods).Modifiers.Count);
            Equal(2, Parse(head.Replace("Unique", "unique") + mods + flavour).Modifiers.Count);
            Equal(1, Parse(head + "{ Implicit Modifier }\nCannot be Frozen" + flavour).Modifiers.Count);
            var withTag = Parse(head + mods + "\n--------\n+10 to Strength (rune)\nContinuation" + flavour);
            Equal(4, withTag.Modifiers.Count);
            Equal(ModifierKind.Rune, withTag.Modifiers[2].Kind);
            Equal("Continuation", withTag.Modifiers[3].Lines.Single().Raw);
            var unknown = Parse(head + mods + "\n--------\n{ New Format: Future }\nUnknown effect" + flavour);
            Equal(3, unknown.Modifiers.Count);
            Equal("Unknown effect", unknown.Modifiers[2].Lines.Single().Raw);
            var withPlainBefore = Parse(head + "Plain effect\n--------\n" + mods + flavour);
            Equal(3, withPlainBefore.Modifiers.Count);
            // Without advanced headers, no structural evidence tells prose from a stat.
            Equal(2, Parse(head + "+20 to maximum Life\n--------\nCannot be Frozen").Modifiers.Count);
            Equal(3, Parse(head.Replace("Unique", "Rare") + "{ Prefix Modifier }\nCannot be Frozen" + flavour).Modifiers.Count);
        });
        Test("gloves resolve signed rolls and combine selected hybrid and pure ES only", () => {
            var item = Parse("Item Class: Gloves\nRarity: Rare\nExample\nGloves\n--------\n" +
                Affix("Prefix","accuracy","+396(300-400) to Accuracy Rating") + "\n" +
                Affix("Prefix","hybrid","36(30-40)% increased Energy Shield\n+37(30-40) to maximum Life") + "\n" +
                Affix("Prefix","shield","68(60-70)% increased Energy Shield"));
            var choices = ResolveExactRows(item);
            Equal("explicit.stat_803737631,explicit.stat_4015621042,explicit.stat_3299347043,explicit.stat_4015621042",
                string.Join(",", choices.Select(c => c.TradeId)));
            var filters = Query(Link(choices)).GetProperty("stats")[0].GetProperty("filters");
            Equal(3, filters.GetArrayLength());
            Equal(356m, filters[0].GetProperty("value").GetProperty("min").GetDecimal());
            Equal(93m, filters[1].GetProperty("value").GetProperty("min").GetDecimal());
            Equal(33m, filters[2].GetProperty("value").GetProperty("min").GetDecimal());
            choices[1] = choices[1] with { Maximum = "40" };
            Throws<InvalidDataException>(() => Link(choices));
            choices[3] = choices[3] with { Maximum = "70" };
            Equal(110m, Query(Link(choices)).GetProperty("stats")[0].GetProperty("filters")[1].GetProperty("value").GetProperty("max").GetDecimal());
            choices[1] = choices[1] with { Selected = false };
            Equal(61m, Query(Link(choices)).GetProperty("stats")[0].GetProperty("filters")[2].GetProperty("value").GetProperty("min").GetDecimal());
        });
        Test("signed positive values never absorb negative signs", () => {
            var catalog = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory, "data", "trade-stats.en.json"));
            Equal("explicit.stat_3372524247", catalog.Candidates("+40% to Fire Resistance", ModifierKind.Suffix).Single().Id);
            Equal(false, catalog.Candidates("-40% to Fire Resistance").Any(x => x.Id == "explicit.stat_3372524247"));
        });
        Test("trade damage range uses average while unrelated multi-value lines remain presence only", () => {
            var item = Body(Affix("Prefix","damage","Adds 18(5-22) to 25(8-32) Cold Damage\nGain 3 Life every 2 seconds"));
            var rows = TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Exact).Where(r => r.IsStat).ToArray();
            Equal<decimal?>(21.5m, rows[0].Actual);
            Equal<decimal?>(null, rows[1].Actual);
            Throws<InvalidDataException>(() => Link(new TradeFilterChoice(rows[1],true,"18",TradeId:"explicit.stat_123")));
        });
        Test("trade invalid damage warnings and chaos-inclusive total not silently mapped", () => {var withChaos=calculator.Calculate(Parse(Fixture("rare-bow.txt"))); Equal(false,TradeFilters.Rows(tradeItem,withChaos,null,TradeMode.Pseudo).Any(r=>r.Field==TradeField.TotalDps)); Equal(false,TradeFilters.Rows(tradeItem,tradeDps with {Warnings=["warning"]},null,TradeMode.Exact).Any(r=>r.Field==TradeField.PhysicalDps));});
        Test("trade corrupted defaults any and explicit No is encoded", () => {var q=Query(Link(Pick("base"))); Equal(false,q.TryGetProperty("filters",out _)); var no=Query(TradeFilters.Build(new("Example League","available","false",[Pick("base")]))); Equal("false",PropertyFilter(no,"misc_filters","corrupted").GetProperty("option").GetString());});
        Test("trade empty league and empty selection are rejected", () => {Throws<InvalidDataException>(()=>TradeFilters.Build(new("","available","any",[Pick("base")]))); Throws<InvalidDataException>(()=>Link()); Throws<InvalidDataException>(()=>TradeFilters.Build(new("../other","available","any",[Pick("base")])));});
        Test("trade browser gzip base64url roundtrip encodes direct query not api envelope", () => {var l=Link(Pick("base"),Pick("mod:0:0","72",id:"explicit.stat_123")); var uri=new Uri(l.Url); Equal("pathofexile2.com",uri.Host); Equal(true,uri.AbsolutePath.StartsWith("/trade/search/poe2/Example%20League/")); string blob=uri.Segments[^1].Replace('-','+').Replace('_','/'); blob+=new string('=',(4-blob.Length%4)%4); using var bytes=new MemoryStream(Convert.FromBase64String(blob)); using var gzip=new System.IO.Compression.GZipStream(bytes,System.IO.Compression.CompressionMode.Decompress); using var reader=new StreamReader(gzip); Equal(l.Json,reader.ReadToEnd()); Equal(false,Query(l).TryGetProperty("query",out _)); Equal("explicit.stat_123",TradeFilters.ReadLinkStatIds(l.Url).Single());});
        Test("trade decoder rejects foreign host and unresolved server ids", () => {Throws<InvalidDataException>(()=>TradeFilters.ReadLinkStatIds("https://example.com/trade/search/poe2/Standard/H4sI")); Throws<InvalidDataException>(()=>TradeFilters.ReadLinkStatIds("https://pathofexile2.com/trade/search/poe2/Standard/abc123"));});
        Test("trade draft never mutates item, dps or pseudo sums", () => {var raw=tradeItem.RawText; _=Link(Pick("pdps","1","999"),Pick("pseudo:ele-res-sum","10",id:"pseudo.pseudo_example")); Equal(raw,tradeItem.RawText); Equal(240m,calculator.Calculate(tradeItem).Total!.Value); Equal(65m,Row(pseudo.Calculate(tradeItem),"ele-res-sum").Value);});
        var leagues = TradeLeagueOptions.Load(Path.Combine(AppContext.BaseDirectory, "data", "trade-leagues.json"));
        Test("offline league list includes default and permanent trade leagues", () => { Equal(true, leagues.Leagues.Contains(leagues.DefaultLeague)); Equal(true, leagues.Leagues.Contains("Standard")); Equal(true, leagues.Leagues.Contains("Hardcore")); Equal(leagues.DefaultLeague, leagues.Select(null)); });
        Test("league selection retains a valid private league in dropdown", () => { const string custom = "Example Private League (PL123)"; Equal(custom, leagues.Select(custom)); Equal(custom, leagues.Choices(custom).Last()); Equal(leagues.Leagues.Count, leagues.Choices(leagues.DefaultLeague).Count); });
        Test("invalid league names are rejected and missing preference falls back", () => { foreach (var invalid in new[]{"", "..", "../other", "a%20b", "a#b", "a?b", "a\nb", "  Standard", new string('x',101)}) { Equal(false, TradeLeagueOptions.IsValidName(invalid)); Equal(leagues.DefaultLeague, leagues.Select(invalid)); } });
        Test("legacy league is only a fallback for the shared price preferences", () => InTemp(dir => {
            var path=Path.Combine(dir,"trade-league.txt");
            Equal(leagues.DefaultLeague,leagues.LoadSelection(path));
            File.WriteAllText(path,"Example Private League");
            Equal("Example Private League",leagues.LoadSelection(path));
            var settings=Path.Combine(dir,"price-check-settings.json");
            new DivineTrade.Windows.PriceCheckSettings("Hardcore").Save(settings);
            Equal("Hardcore",DivineTrade.Windows.PriceCheckSettings.Load(settings,leagues.LoadSelection(path),out _).League);
        }));
        Test("corrupt saved league falls back and invalid catalog is rejected", () => InTemp(dir => { var path=Path.Combine(dir,"league.txt"); File.WriteAllText(path,"../bad"); Equal(leagues.DefaultLeague,leagues.LoadSelection(path)); File.WriteAllText(path,"{\"schemaVersion\":1,\"defaultLeague\":\"Missing\",\"leagues\":[\"Standard\"]}"); Throws<InvalidDataException>(()=>TradeLeagueOptions.Load(path)); }));
        Test("league preselection reaches the browser URL unchanged", () => { var link=TradeFilters.Build(new(leagues.DefaultLeague,"available","any",[Pick("base")])); Equal(leagues.DefaultLeague,Uri.UnescapeDataString(new Uri(link.Url).Segments[^2].TrimEnd('/'))); });
        Test("reviewed exact mapping uses item class affix and source", () => {var map=TradeMappings.Create(MapDoc(ExactRule())); var row=Mapped("mod:0:0",map); Equal("explicit.stat_123",row.Mapping!.Id); Equal<ResolvedTradeMapping?>(null,Mapped("mod:1:0",map).Mapping); Equal<ResolvedTradeMapping?>(null,Mapped("mod:0:0",map,tradeItem with {ItemClass="Crossbows"}).Mapping); var item=tradeItem with {Modifiers=[tradeItem.Modifiers[0] with {Source="Fractured"}]}; Equal<ResolvedTradeMapping?>(null,Mapped("mod:0:0",map,item).Mapping); });
        Test("reviewed mapped filter auto fills ID and scales both bounds", () => {var r=Mapped("mod:0:0",TradeMappings.Create(MapDoc(ExactRule(factor:0.1m)))); var f=Stat(Link(new TradeFilterChoice(r,true,"70","90"))); Equal("explicit.stat_123",f.GetProperty("id").GetString()); Equal(7m,f.GetProperty("value").GetProperty("min").GetDecimal()); Equal(9m,f.GetProperty("value").GetProperty("max").GetDecimal()); });
        Test("negative mapping factor swaps min and max", () => {var r=Mapped("mod:0:0",TradeMappings.Create(MapDoc(ExactRule(factor:-1m)))); var f=Stat(Link(new TradeFilterChoice(r,true,"70","90"))).GetProperty("value"); Equal(-90m,f.GetProperty("min").GetDecimal()); Equal(-70m,f.GetProperty("max").GetDecimal()); var one=Stat(Link(new TradeFilterChoice(r,true,"70"))).GetProperty("value"); Equal(false,one.TryGetProperty("min",out _)); Equal(-70m,one.GetProperty("max").GetDecimal()); });
        Test("mapped filter rejects unreviewed league and ID override", () => {var r=Mapped("mod:0:0",TradeMappings.Create(MapDoc(ExactRule()))); Throws<InvalidDataException>(()=>TradeFilters.Build(new("Standard","available","any",[new(r,true,"70")]))); Throws<InvalidDataException>(()=>Link(new TradeFilterChoice(r,true,"70",TradeId:"explicit.stat_456"))); });
        Test("ambiguous matching rules never assign automatic IDs", () => {var map=TradeMappings.Create(MapDoc(ExactRule(),ExactRule("other",affix:null,id:"explicit.stat_456"))); var r=Mapped("mod:0:0",map); Equal<ResolvedTradeMapping?>(null,r.Mapping); Equal(true,r.Hint.Contains("Conflicting")); });
        Test("hybrid lines keep distinct affix context", () => {var map=TradeMappings.Create(MapDoc(ExactRule(),ExactRule("hybrid",affix:"Synthetic hybrid physical",id:"explicit.stat_456"),ExactRule("accuracy",affix:"Synthetic hybrid physical",template:"{n} to Accuracy Rating",id:"explicit.stat_789"))); Equal("explicit.stat_456",Mapped("mod:1:0",map).Mapping!.Id); Equal("explicit.stat_789",Mapped("mod:1:1",map).Mapping!.Id); Equal(35m,Mapped("mod:1:1",map).Actual!.Value); });
        Test("reviewed damage range can reduce to average or sum", () => {var line=new ModifierLine("Adds 18(5-22) to 25(8-32) Cold Damage",[new(18,5,22,"18(5-22)"),new(25,8,32,"25(8-32)")]); var item=tradeItem with {Modifiers=[tradeItem.Modifiers[0] with {Lines=[line]}]}; var avg=TradeMappings.Create(MapDoc(ExactRule(reduction:"average",template:"Adds {n} to {n} Cold Damage"))); var sum=TradeMappings.Create(MapDoc(ExactRule(reduction:"sum",template:"Adds {n} to {n} Cold Damage"))); Equal(21.5m,Mapped("mod:0:0",avg,item).Actual!.Value); Equal(43m,Mapped("mod:0:0",sum,item).Actual!.Value); });
        Test("invalid rolls and unclassified basic lines cannot map automatically", () => {var map=TradeMappings.Create(MapDoc(ExactRule())); var g=tradeItem.Modifiers[0]; var basic=tradeItem with {Modifiers=[g with {RawHeader=null}]}; Equal<ResolvedTradeMapping?>(null,Mapped("mod:0:0",map,basic).Mapping); var invalid=tradeItem with {Modifiers=[g with {Lines=[new("80(90-100)% increased Physical Damage",[new(80,90,100,"80(90-100)")])]}]}; Equal<ResolvedTradeMapping?>(null,Mapped("mod:0:0",map,invalid).Mapping); });
        Test("reviewed native pseudo mapping requires all contribution rule IDs", () => {var r=PseudoRuleForTest(); var map=TradeMappings.Create(MapDoc(r)); Equal("pseudo.pseudo_example",Mapped("pseudo:ele-res-sum",map).Mapping!.Id); Equal<ResolvedTradeMapping?>(null,Mapped("pseudo:ele-res-sum",TradeMappings.Create(MapDoc(r with {PseudoRuleIds=["fire-res"]}))).Mapping); });
        Test("strength and derived life can be searched together without overlap warning", () => {
            var item=Parse("Item Class: Rings\nRarity: Rare\nSkull Nail\nGold Ring\n--------\nItem Level: 82\n--------\n"+
                Affix("Suffix","of the Titan","+32 to Strength"));
            var p=pseudo.Calculate(item);
            Equal(32m,Row(p,"strength").Value);
            Equal(64m,Row(p,"life").Value);
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),p,TradeMode.Pseudo);
            var strength=rows.Single(r=>r.Key=="pseudo:strength");
            var life=rows.Single(r=>r.Key=="pseudo:life");
            var link=Link(new TradeFilterChoice(strength,true,"28",TradeId:"pseudo.pseudo_total_strength"),
                new TradeFilterChoice(life,true,"57",TradeId:"pseudo.pseudo_total_life"));
            Equal(false,link.Warnings.Any(w=>w.StartsWith("Overlapping contributions")));
            Equal(2,Query(link).GetProperty("stats")[0].GetProperty("filters").GetArrayLength());
        });
        Test("pseudo and exact overlap is disclosed in link warnings", () => {var l=Link(Pick("pseudo:ele-res-sum","50",id:"pseudo.pseudo_example"),Pick("mod:2:0","30",id:"explicit.stat_123")); Equal(true,l.Warnings.Any(w=>w.StartsWith("Overlapping contributions"))); Equal(2,Query(l).GetProperty("stats")[0].GetProperty("filters").GetArrayLength()); });
        Test("complex selection warns without changing selected filters", () => {var selected=FilterRows(TradeMode.Pseudo).Where(r=>r.IsStat).Take(7).Select((r,i)=>new TradeFilterChoice(r,true,TradeId:(r.Field==TradeField.PseudoStat?"pseudo":"explicit")+".stat_"+(i+1))).ToArray(); var l=Link(selected); Equal(true,l.Warnings.Any(w=>w.StartsWith("Many stat filters"))); Equal(7,Query(l).GetProperty("stats")[0].GetProperty("filters").GetArrayLength()); });
        Test("mapping schema rejects unsupported IDs factors and reductions", () => {var r=ExactRule(); foreach(var invalid in new[]{r with {Factor=0},r with {TradeId="pseudo.pseudo_example"},r with {Reduction="average"},r with {Evidence=""},r with {Kind="Unknown"}}) Throws<InvalidDataException>(()=>TradeMappings.Create(MapDoc(invalid))); Throws<InvalidDataException>(()=>TradeMappings.Create(MapDoc(r,r))); });
        Test("mapping document round trips from local JSON and rejects unknown fields", () => InTemp(dir => {var path=Path.Combine(dir,"map.json"); var json=JsonSerializer.Serialize(MapDoc(ExactRule()),new JsonSerializerOptions(JsonSerializerDefaults.Web)); File.WriteAllText(path,json); Equal(1,TradeMappings.Load(path).Count); File.WriteAllText(path,json.Insert(1,"\"unexpected\":true,")); Throws<JsonException>(()=>TradeMappings.Load(path)); }));
        Test("mapped presence filter omits numeric value", () => {var r=Mapped("mod:0:0",TradeMappings.Create(MapDoc(ExactRule(reduction:"presence")))); Equal<decimal?>(null,r.Actual); var f=Stat(Link(new TradeFilterChoice(r,true))); Equal(false,f.TryGetProperty("value",out _)); });
        Test("scaled bounds exceeding the conservative limit are rejected", () => {var r=Mapped("mod:0:0",TradeMappings.Create(MapDoc(ExactRule(factor:1000m)))); Throws<InvalidDataException>(()=>Link(new TradeFilterChoice(r,true,"1000000000"))); });
    }
}
