// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void ModifierParsingPresentation()
    {
        Test("advanced fixture keeps raw DPS unchanged", () => { var raw=Fixture("advanced-bow.txt"); var i=Parse(raw); Equal(raw,i.RawText); Equal<decimal?>(412.5m,calculator.Calculate(i).Total); Equal("Corrupted",i.States.Single()); Equal(5,i.Modifiers.Count); });
        Test("advanced prefix and suffix groups counted once", () => { var i=Parse(Fixture("advanced-bow.txt")); Equal(2,i.Modifiers.Count(m=>m.Kind==ModifierKind.Prefix)); Equal(2,i.Modifiers.Count(m=>m.Kind==ModifierKind.Suffix)); });
        Test("hybrid prefix retains both lines and name", () => { var m=Parse(Fixture("advanced-bow.txt")).Modifiers.First(x=>x.Kind==ModifierKind.Prefix); Equal("Example hybrid",m.Name); Equal<int?>(2,m.Tier); Equal(2,m.Lines.Count); Equal("Physical",m.Tags[1]); Equal(120m,m.Lines[0].Rolls.Single().Actual); Equal(35m,m.Lines[1].Rolls.Single().Actual); });
        Test("desecrated prefix preserves source and two roll ranges", () => { var m=Parse(Fixture("advanced-bow.txt")).Modifiers.Single(x=>x.Source=="Desecrated"); Equal(ModifierKind.Prefix,m.Kind); Equal<int?>(1,m.Tier); Equal(2,m.Lines.Single().Rolls.Count); Equal(15m,m.Lines[0].Rolls[0].Min); Equal(45m,m.Lines[0].Rolls[1].Max); });
        Test("fixed modifier without tier does not invent range", () => { var m=Parse(Fixture("advanced-bow.txt")).Modifiers.Last(); Equal<int?>(null,m.Tier); Equal(0,m.Lines.Single().Rolls.Count); });
        Test("basic tagged implicit", () => { var m=Body("40% increased Physical Damage (implicit)").Modifiers.Single(); Equal(ModifierKind.Implicit,m.Kind); Equal(false,m.IsAdvanced); });
        Test("ordinary text remains unclassified", () => { var m=Body("+100 to maximum Life").Modifiers.Single(); Equal(ModifierKind.Unknown,m.Kind); Equal<int?>(null,m.Tier); Equal(0,m.Lines.Single().Rolls.Count); });
        Test("unknown header retains all body lines", () => { var m=Body("{ New Format: Future }\nLine A\nLine B").Modifiers.Single(); Equal(ModifierKind.Unknown,m.Kind); Equal("{ New Format: Future }",m.RawHeader); Equal(2,m.Lines.Count); });
        Test("unknown qualified affix preserves source", () => { var m=Body("{ Future Prefix Modifier \"Example\" (Tier: 4) }\n10(9-12)% example").Modifiers.Single(); Equal(ModifierKind.Prefix,m.Kind); Equal("Future",m.Source); Equal<int?>(4,m.Tier); });
        Test("unknown modifier kind never guessed", () => { var m=Body("{ Future Modifier \"Example\" (Tier: 2) }\nExample").Modifiers.Single(); Equal(ModifierKind.Unknown,m.Kind); Equal("Future",m.Source); Equal<int?>(2,m.Tier); });
        Test("unique modifier without name or tier", () => { var m=Body("{ Unique Modifier }\n67(60-80)% increased example — Unscalable Value").Modifiers.Single(); Equal(ModifierKind.Unique,m.Kind); Equal<string?>(null,m.Name); Equal<int?>(null,m.Tier); Equal(67m,m.Lines[0].Rolls[0].Actual); });
        Test("empty affix name and veiled body preserved", () => { var m=Body("{ Prefix Modifier \"\" }\nDesecrated Prefix").Modifiers.Single(); Equal("",m.Name); Equal("Desecrated Prefix",m.Lines.Single().Raw); Equal<int?>(null,m.Tier); });
        Test("signed decimal rolls", () => { var m=Body("{ Suffix Modifier }\n-3.5(-5--2.5)% example").Modifiers.Single(); var r=m.Lines[0].Rolls.Single(); Equal(-3.5m,r.Actual); Equal(-5m,r.Min); Equal(-2.5m,r.Max); Equal(true,r.IsWithinRange); });
        Test("out-of-range roll not clamped", () => { var r=Body("{ Prefix Modifier }\n50(10-20)% example").Modifiers.Single().Lines[0].Rolls.Single(); Equal(50m,r.Actual); Equal(false,r.IsWithinRange); });
        Test("reversed range and nonnumeric annotation not parsed", () => { var m=Body("{ Prefix Modifier }\n5(10-1)% example\n20(augmented)% example").Modifiers.Single(); Equal(0,m.Lines.Sum(l=>l.Rolls.Count)); });
        Test("unknown section before weapon properties does not suppress DPS", () => Equal<decimal?>(30m,calculator.Calculate(Body("Unknown new section\n--------\nPhysical Damage: 10-20\nAttacks per Second: 2")).Total));
        Test("advanced body cannot masquerade as weapon properties", () => { var i=Body("Physical Damage: 10-20\nAttacks per Second: 2\n--------\n{ Prefix Modifier }\nAttacks per Second: 999"); Equal<decimal?>(30m,calculator.Calculate(i).Total); Equal("Attacks per Second: 999",i.Modifiers.Single().Lines.Single().Raw); });
        Test("empty modifier header still preserved", () => { var m=Body("{ Prefix Modifier }").Modifiers.Single(); Equal(0,m.Lines.Count); Equal(ModifierKind.Prefix,m.Kind); });
        Test("fractured item state recognized separately", () => { var i=Body("{ Prefix Modifier }\nUnknown mod\n--------\nFractured Item"); Equal("Fractured Item",i.States.Single()); Equal(1,i.Modifiers.Count); });
        Test("repeated header labels rejected", () => Equal(false,parser.TryParse("Item Class: Bows\nItem Class: Rings\nRarity: Rare\nName\nBase",out _)));
        // Compact UI retains exact actual values; original ranges remain in source models.
        Test("compact hybrid displays both actual rolls", () => { var m=Parse(Fixture("advanced-bow.txt")).Modifiers.First(x=>x.Kind==ModifierKind.Prefix); Equal("120% increased Physical Damage",CompactModifierText.Format(m.Lines[0])); Equal("+35 to Accuracy Rating",CompactModifierText.Format(m.Lines[1])); Equal("120(110-130)% increased Physical Damage",m.Lines[0].Raw); });
        Test("compact two-roll modifier keeps both numbers", () => { var m=Parse(Fixture("advanced-bow.txt")).Modifiers.Single(x=>x.Source=="Desecrated"); Equal("Adds 20 to 40 Fire Damage",CompactModifierText.Format(m.Lines.Single())); });
        Test("compact preserves signed decimal precision and unknown annotations", () => { var m=Body("{ Prefix Modifier }\n-3.50(-5--2.5)% example (unknown)").Modifiers.Single(); Equal("-3.50% example (unknown)",CompactModifierText.Format(m.Lines.Single())); });
        Test("compact does not hide out-of-range values", () => { var m=Body("{ Prefix Modifier }\n50(10-20)% example").Modifiers.Single(); Equal(m.Lines.Single().Raw,CompactModifierText.Format(m.Lines.Single())); });
        Test("compact leaves nonnumeric text unchanged", () => { var m=Body("{ Prefix Modifier }\n20(augmented)% example").Modifiers.Single(); Equal(m.Lines.Single().Raw,CompactModifierText.Format(m.Lines.Single())); });
        Test("trade stat candidate context keeps ambiguity safe", () => {
            string path = Path.GetTempFileName();
            try {
                File.WriteAllText(path, """{"result":[{"label":"Explicit","entries":[{"id":"explicit.stat_1","text":"+# to maximum Life"},{"id":"explicit.stat_2","text":"+# to maximum Life"}]},{"label":"Implicit","entries":[{"id":"implicit.stat_3","text":"+# to maximum Life"}]}]}""");
                var catalog = TradeStatCatalog.Load(path);
                Equal(3, catalog.Candidates("+100 to maximum Life").Count);
                Equal(2, catalog.Candidates("+100 to maximum Life", ModifierKind.Prefix).Count);
                Equal(1, catalog.Candidates("+100 to maximum Life", ModifierKind.Implicit).Count);
                Equal(3, catalog.Candidates("+100 to maximum Life", ModifierKind.Unknown).Count);
            } finally { File.Delete(path); }
        });
        Test("bundled official catalog resolves screenshot modifiers without manual IDs", () => {
            var catalog = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory, "data", "trade-stats.en.json"));
            Equal(9343, catalog.Count);
            Equal("explicit.stat_3336890334", catalog.Candidates("Adds 18 to 300 Lightning Damage", ModifierKind.Prefix).Single().Id);
            Equal("explicit.stat_3336890334", catalog.Candidates("Adds 2 to 60 Lightning Damage", ModifierKind.Rune, "Explicit").Single().Id);
            Equal("rune.stat_3336890334", catalog.Candidates("Adds 18 to 300 Lightning Damage", ModifierKind.Rune, "Augment").Single().Id);
        });
        Test("official lightning damage resolves automatically", () => {
            var catalog = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory, "data", "trade-stats.en.json"));
            var group = new ModifierGroup(1, ModifierKind.Prefix, null, null, 1, [], "{ Prefix Modifier (Tier: 1) }", [new ModifierLine("Adds 18 to 300 Lightning Damage", [])]);
            var row = new TradeFilterRow("mod:0:0", TradeField.ExactStat, "Adds 18 to 300 Lightning Damage", null, null, "");
            var resolution = CanonicalStatResolver.Resolve(catalog, row, group);
            Equal("explicit.stat_3336890334", resolution.Id);
            Equal(true, resolution.Resolved);
        });
        Test("official source-specific lightning damage resolves", () => {
            var catalog = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory, "data", "trade-stats.en.json"));
            var group = new ModifierGroup(1, ModifierKind.Prefix, "Desecrated", null, 1, [], null, [new ModifierLine("Adds 18 to 300 Lightning Damage", [])]);
            var row = new TradeFilterRow("mod:0:0", TradeField.ExactStat, "Adds 18 to 300 Lightning Damage", null, null, "");
            Equal("explicit.stat_3336890334", CanonicalStatResolver.Resolve(catalog, row, group).Id);
            Equal("desecrated.stat_3336890334", CanonicalStatResolver.Resolve(catalog, row, group, matchExactSource: true).Id);
        });
        // Compact affix presentation and advanced copy transaction tests.
        Test("compact prefix and suffix labels", () => { var i=AdvancedItem(); Equal("P2",ModifierVisual.Label(i.Modifiers.Single(m=>m.Name=="Example hybrid"))); Equal("S3",ModifierVisual.Label(SpeedGroup(i))); });
        Test("crafted source uses C while keeping known affix slot", () => { var g=SpeedGroup(AdvancedItem()) with { Source="Crafted", Tier=1 }; Equal("C1",ModifierVisual.Label(g)); Equal("SuffixInk",ModifierVisual.ColorKey(g)); Equal("Crafted",ModifierVisual.Special(g)); });
        Test("unknown crafted tier is never invented", () => { var g=SpeedGroup(AdvancedItem()) with { Kind=ModifierKind.Crafted, Tier=null }; Equal("C",ModifierVisual.Label(g)); Equal("Muted",ModifierVisual.ColorKey(g)); });
        Test("roll bar at 75 percent", () => { var g=SpeedGroup(AdvancedItem()) with { Lines=[new("0.75(0-1)",[new(0.75m,0,1,"0.75(0-1)")])] }; var b=ModifierVisual.Lines(g).Single().Bars.Single(); Equal(0.75,b.Fraction); Equal(36.0,b.FilledWidth); });
        Test("hybrid stat lines have aligned full bars and one label", () => { var g=AdvancedItem().Modifiers.Single(m=>m.Name=="Example hybrid"); var rows=ModifierVisual.Lines(g); Equal(2,rows.Count); Equal(true,rows[0].First); Equal(false,rows[1].First); Equal("120% increased Physical Damage",rows[0].Text); Equal("+35 to Accuracy Rating",rows[1].Text); foreach(var row in rows) { var bar=row.Bars.Single(); Equal(0.5,bar.Fraction); Equal(48.0,bar.TrackWidth); } });
        Test("roll bars omit fixed and out of range values", () => { var g=SpeedGroup(AdvancedItem()) with { Lines=[new("fixed",[new(1,1,1,"1")]),new("invalid",[new(2,0,1,"2")])] }; Equal(true,ModifierVisual.Lines(g).All(row=>row.Bars.Count==0)); });
        Test("roll bars preserve endpoints and negative values", () => { var g=SpeedGroup(AdvancedItem()) with { Lines=[new("negative low",[new(-5,-5,-1,"a")]),new("negative high",[new(-1,-5,-1,"b")])] }; var rows=ModifierVisual.Lines(g); Equal(0.0,rows[0].Bars.Single().Fraction); Equal(1.0,rows[1].Bars.Single().Fraction); });
        Test("cold damage interval uses sum of endpoints and one full bar", () => { var g=ParsedRollGroup("Adds 18(5-22) to 25(8-32) Cold Damage"); var row=ModifierVisual.Lines(g).Single(); Equal("Adds 18 to 25 Cold Damage",row.Text); var bar=row.Bars.Single(); NearFraction((double)(30m/41m),bar.Fraction); Equal(48.0,bar.TrackWidth); Equal(true,bar.Hint.Contains("43 [13–54]")); });
        Test("cold damage interval uses actual annotated minimum not assumed value", () => { var g=ParsedRollGroup("Adds 18(5-22) to 25(3-32) Cold Damage"); NearFraction((double)(35m/46m),ModifierVisual.Lines(g).Single().Bars.Single().Fraction); });
        Test("damage interval includes fixed endpoint", () => { var g=ParsedRollGroup("Adds 18(18-18) to 25(20-40) Cold Damage"); Equal(0.25,ModifierVisual.Lines(g).Single().Bars.Single().Fraction); });
        Test("damage interval suppresses incomplete invalid or reversed range", () => { foreach (var text in new[]{"Adds 18(5-22) to 25 Cold Damage","Adds 18(5-22) to 33(8-32) Cold Damage","Adds 18(5-22) to 25(32-8) Cold Damage","Adds 18(18-18) to 25(25-25) Cold Damage"}) Equal(0,ModifierVisual.Lines(ParsedRollGroup(text)).Single().Bars.Count); });
        Test("unknown multi-value stat does not split into guessed bars", () => { var g=ParsedRollGroup("10(5-15)% increased Example and +20(10-40) to Other"); Equal(0,ModifierVisual.Lines(g).Single().Bars.Count); });
        Test("merged physical and hybrid physical contributions have separate bars", () => { var pure=ParsedRollGroup("130(100-140)% increased Physical Damage"); var hybrid=AdvancedItem().Modifiers.Single(g=>g.Name=="Example hybrid"); var bars=ModifierVisual.Bars(new(pure,pure.Lines[0]),new(hybrid,hybrid.Lines[0])); Equal(2,bars.Count); Equal(0.75,bars[0].Fraction); Equal(0.5,bars[1].Fraction); Equal(23.0,bars[0].TrackWidth); Equal(1,ModifierVisual.Lines(hybrid)[1].Bars.Count); });
        Test("same affix cannot split a track across unrelated lines", () => { var g=AdvancedItem().Modifiers.Single(g=>g.Name=="Example hybrid"); Equal(0,ModifierVisual.Bars(new(g,g.Lines[0]),new(g,g.Lines[1])).Count); });
        Test("unmerged duplicate text retains independent affix identities", () => { var a=ParsedRollGroup("20(10-30)% increased Physical Damage"); var b=ParsedRollGroup("20(15-35)% increased Physical Damage"); var rows=ModifierVisual.Arrange([a,b]).SelectMany(r=>ModifierVisual.Lines(r.Group)).ToArray(); Equal(2,rows.Length); Equal(rows[0].Text,rows[1].Text); Equal(0.5,rows[0].Bars.Single().Fraction); Equal(0.25,rows[1].Bars.Single().Fraction); });
        Test("merged row with unknown contribution has no misleading bar", () => { var a=ParsedRollGroup("20(10-30)% increased Physical Damage"); var b=ParsedRollGroup("20% increased Physical Damage"); Equal(0,ModifierVisual.Bars(new(a,a.Lines[0]),new(b,b.Lines[0])).Count); });
        Test("affix color does not depend on tier", () => { var g=SpeedGroup(AdvancedItem()); Equal(ModifierVisual.ColorKey(g),ModifierVisual.ColorKey(g with { Tier=1 })); Equal("SuffixInk",ModifierVisual.ColorKey(g)); });
        Test("only one separator between known prefix and suffix groups", () => { var i=AdvancedItem(); var rows=ModifierVisual.Arrange(i.Modifiers.Reverse().ToArray()); Equal(i.Modifiers.Count,rows.Count); Equal(1,rows.Count(r=>r.SeparatorBefore)); Equal(ModifierKind.Suffix,rows.Single(r=>r.SeparatorBefore).Group.Kind); Equal(true,rows.Where(r=>r.Group.Kind==ModifierKind.Prefix).All(r=>!r.SeparatorBefore)); });
        Test("no separator for single affix family", () => { var g=SpeedGroup(AdvancedItem()); Equal(false,ModifierVisual.Arrange([g]).Single().SeparatorBefore); });
        Test("special icon only on recognized source", () => { var g=SpeedGroup(AdvancedItem()); Equal<string?>(null,ModifierVisual.Special(g)); Equal<string?>(null,ModifierVisual.Special(g with { Source="new unknown source" })); Equal("Desecrated",ModifierVisual.Special(g with { Source="Desecrated" })); });
    }
}
