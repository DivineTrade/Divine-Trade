// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void InspectorFiltersAndQuality()
    {
        Test("quality 5 to 20 uses multiplicative physical ratio", () => { var q=Q20("Quality: +5% (augmented)\nPhysical Damage: 181-336 (augmented)\nAttacks per Second: 1.30")!; Equal(5m,q.CurrentQuality); Equal(384.1m,decimal.Round(q.Total,1)); Equal(q.Total,q.Physical); });
        Test("quality projection preserves elemental and chaos DPS", () => { var q=Q20("Quality: +10%\nPhysical Damage: 50-60\nFire Damage: 10-20\nChaos Damage: 5-15\nAttacks per Second: 2")!; Equal(120m,q.Physical); Equal(170m,q.Total); });
        Test("missing quality means zero on standard physical weapon", () => { var q=Q20("Physical Damage: 10-20\nAttacks per Second: 2")!; Equal(0m,q.CurrentQuality); Equal(36m,q.Total); });
        Test("no projection at or above twenty quality", () => { foreach (var quality in new[]{20,23,30}) Equal<QualityDpsEstimate?>(null,Q20($"Quality: +{quality}%\nPhysical Damage: 10-20\nAttacks per Second: 2")); });
        Test("malformed or duplicate quality suppresses estimate", () => { foreach (var quality in new[]{"+5", "-5%", "+5% (unknown)", "+5%\nQuality: +6%", "++5%"}) { var item=Parse($"Item Class: Bows\nRarity: Rare\nExample\nBase\n--------\nQuality: {quality}\nPhysical Damage: 10-20\nAttacks per Second: 2"); Equal<decimal?>(30m,calculator.Calculate(item).Total); Equal<QualityDpsEstimate?>(null,calculator.EstimateAtTwentyQuality(item,calculator.Calculate(item))); } });
        Test("no projection for elemental-only or invalid DPS", () => { Equal<QualityDpsEstimate?>(null,Q20("Fire Damage: 10-20\nAttacks per Second: 2")); Equal<QualityDpsEstimate?>(null,Q20("Physical Damage: 20-10\nAttacks per Second: 2")); });
        Test("alternate quality effect and unidentified item suppress estimate", () => { Equal<QualityDpsEstimate?>(null,Q20("Physical Damage: 10-20\nAttacks per Second: 2\n--------\nQuality does not increase Physical Damage")); Equal<QualityDpsEstimate?>(null,Q20("Physical Damage: 10-20\nAttacks per Second: 2\n--------\nUnidentified")); });
        Test("quality estimate leaves actual DPS and runes unchanged", () => { var item=Parse("Item Class: Bows\nRarity: Rare\nExample\nBase\n--------\nQuality: +5%\nPhysical Damage: 42-63\nAttacks per Second: 2\n--------\n28% increased Physical Damage (rune)\n--------\nCorrupted"); var d=calculator.Calculate(item); var q=calculator.EstimateAtTwentyQuality(item,d)!; Equal(120m,q.Total); Equal<decimal?>(105m,d.Total); Equal(105m,d.Breakdown.Single().Dps); });
        var smartSword = Parse("Item Class: Two Hand Swords\nRarity: Rare\nExample\nExample Sword\n--------\nQuality: +5%\nPhysical Damage: 181-336\nAttacks per Second: 1.30\n--------\nItem Level: 76");
        var smartSwordDps = calculator.Calculate(smartSword);

        Test("compact list hides only inactive fully covered originals", () => {
            var covered = new HashSet<string>(StringComparer.Ordinal) { "mod:0:0" };
            var row = new TradeFilterRow("mod:0:0", TradeField.ExactStat, "+20 to Strength", 20, null, "") { SourceKeys = ["mod:0:0"] };
            Equal(true, CompactFilterPresentation.CanHide(row, false, covered));
            Equal(false, CompactFilterPresentation.CanHide(row, true, covered));
            Equal(false, CompactFilterPresentation.CanHide(row with { SourceKeys = ["mod:0:0", "mod:1:0"] }, false, covered));
            Equal(false, CompactFilterPresentation.CanHide(row with { SourceKeys = [] }, false, covered));
            Equal(false, CompactFilterPresentation.CanHide(row with { Field = TradeField.PseudoStat }, false, covered));
        });
        Test("compact stat labels preserve original rolls and pseudo units", () => {
            var row = new TradeFilterRow("mod:0:0", TradeField.ExactStat, "Adds 6 to 12 Physical Damage", null, null, "");
            Equal(row.Label, CompactFilterPresentation.Label(row, null));
            var pseudo = new PseudoStatRow("res", "Fire resistance", "percent", "global", 45, [], false);
            Equal("Fire resistance · 45%", CompactFilterPresentation.Label(row with { Field = TradeField.PseudoStat, Label = pseudo.Label, Actual = 45 }, pseudo));
            Equal("Physical DPS · 336.05", CompactFilterPresentation.Label(row with { Field = TradeField.PhysicalDps, Label = "Physical DPS", Actual = 336.05m }, null));
        });
        Test("inline modifier tags combine known type and tier", () => {
            var row = new TradeFilterRow("mod:0:0", TradeField.ExactStat, "+20 to Strength", 20, null, "");
            var group = new ModifierGroup(1, ModifierKind.Prefix, null, null, 5, [], null, [new ModifierLine(row.Label, [])]);
            Equal("P5", CompactFilterPresentation.InlineTag(row, group));
            Equal("S2", CompactFilterPresentation.InlineTag(row, group with { Kind = ModifierKind.Suffix, Tier = 2 }));
            Equal("P?", CompactFilterPresentation.InlineTag(row, group with { Tier = null }));
            Equal("S?", CompactFilterPresentation.InlineTag(row, group with { Kind = ModifierKind.Suffix, Tier = 0 }));
        });
        Test("inline pseudo tags count distinct sources and never inherit a tier", () => {
            var row = new TradeFilterRow("pseudo:res", TradeField.PseudoStat, "Resistance", 20, null, "");
            var group = new ModifierGroup(1, ModifierKind.Prefix, null, null, 5, [], null, []);
            Equal("Pseudo ×2", CompactFilterPresentation.InlineTag(row with { SourceKeys = ["mod:0:0", "mod:1:0"] }, group));
            Equal("Pseudo", CompactFilterPresentation.InlineTag(row with { SourceKeys = ["mod:0:0", "mod:0:0"] }, null));
        });
        Test("inline non-affix tags keep source and do not invent tiers", () => {
            var row = new TradeFilterRow("mod:0:0", TradeField.ExactStat, "Example", null, null, "");
            var group = new ModifierGroup(1, ModifierKind.Implicit, null, null, null, [], null, []);
            Equal("I", CompactFilterPresentation.InlineTag(row, group));
            Equal("R", CompactFilterPresentation.InlineTag(row, group with { Kind = ModifierKind.Rune }));
            Equal("E", CompactFilterPresentation.InlineTag(row, group with { Kind = ModifierKind.Explicit }));
            Equal("?", CompactFilterPresentation.InlineTag(row, null));
            Equal("", CompactFilterPresentation.InlineTag(row with { Field = TradeField.TotalDps }, group));
        });
        Test("inline source tags show crafting rank without an affix prefix", () => {
            var row = new TradeFilterRow("mod:0:0", TradeField.ExactStat, "Example", null, null, "");
            var group = new ModifierGroup(1, ModifierKind.Crafted, null, null, null, [], null, []) { CraftedRank = 2 };
            Equal("C2", CompactFilterPresentation.InlineTag(row, group));
            Equal("C2", CompactFilterPresentation.InlineTag(row, group with { Kind = ModifierKind.Prefix, Source = "Crafted", Tier = 4 }));
        });

        Test("crafted and desecrated source tags are consistent in search and overview", () => {
            var item = Parse(Fixture("kraken-fingers-crafted-desecrated.txt"));
            var rows = TradeFilters.Rows(item, calculator.Calculate(item), pseudo.Calculate(item), TradeMode.Category);
            var crafted = item.Modifiers[5];
            var desecrated = item.Modifiers[4];
            var craftRow = rows.Single(r => r.Key == "mod:5:0");
            var desecratedRow = rows.Single(r => r.Key == "mod:4:0");
            Equal(ModifierKind.Suffix, crafted.Kind);
            Equal(ModifierKind.Suffix, desecrated.Kind);
            Equal("C3", CompactFilterPresentation.InlineTag(craftRow, crafted));
            Equal("C3", ModifierVisual.Label(crafted));
            Equal("D1", CompactFilterPresentation.InlineTag(desecratedRow, desecrated));
            Equal("D1", ModifierVisual.Label(desecrated));
            Equal("D2", CompactFilterPresentation.InlineTag(desecratedRow, desecrated with { Kind = ModifierKind.Prefix, Tier = 2 }));
            Equal("C", CompactFilterPresentation.InlineTag(craftRow, crafted with { Tier = null }));
            Equal("D", CompactFilterPresentation.InlineTag(desecratedRow, desecrated with { Tier = null }));
            Equal("C2", ModifierVisual.Label(crafted with { Source = "Master Crafted", Tier = null, CraftedRank = 2 }));
            Equal("S1", CompactFilterPresentation.InlineTag(rows.Single(r=>r.Key=="mod:3:0"), item.Modifiers[3]));
        });
        Test("compact rune visibility never hides runes", () => {
            var item = Parse(Fixture("advanced-bow.txt"));
            var group = item.Modifiers.FirstOrDefault(g => g.Kind == ModifierKind.Rune) ?? (item.Modifiers.First() with { Kind = ModifierKind.Rune });
            var row = new TradeFilterRow("mod:0:0", TradeField.ExactStat, "Rune", null, null, "");
            var covered = new HashSet<string>();
            Equal(false, CompactFilterPresentation.CanHide(row, false, covered, group));
            Equal(false, CompactFilterPresentation.CanHide(row, true, covered, group));
            covered.Add("mod:0:0");
            Equal(false, CompactFilterPresentation.CanHide(row with { SourceKeys = ["mod:0:0"] }, false, covered, group));
            Equal(false, CompactFilterPresentation.CanHide(row with { Field = TradeField.PseudoStat }, false, covered, group));
        });
        Test("Kraken Fang modifier order follows clipboard and groups even with shuffled rows", () => {
            var item = Parse(Fixture("kraken-fang.txt"));
            var d = calculator.Calculate(item);
            var rows = TradeFilters.Rows(item, d, pseudo.Calculate(item), TradeMode.Pseudo);
            var ordered = CompactFilterPresentation.OrderStats(rows.Reverse(), item.Modifiers);
            var originals = ordered.Where(r => r.Field == TradeField.ExactStat).ToArray();
            Equal("mod:0:0,mod:1:0,mod:2:0,mod:3:0,mod:3:1,mod:4:0,mod:5:0,mod:6:0,mod:7:0", string.Join(",", originals.Select(r => r.Key)));
            var expected = new[] { "R", "I", "P1", "P5", "P5", "D6", "S4", "S3", "S5" };
            var groups = item.Modifiers.SelectMany(g => g.Lines.Select(_ => g)).ToArray();
            Equal(string.Join(",", expected), string.Join(",", originals.Select((r, i) => CompactFilterPresentation.InlineTag(r, groups[i]))));
            Equal("Desecrated", item.Modifiers[4].Source);
            Equal("Adds 2 to 60 Lightning Damage", CompactFilterPresentation.Label(originals[0], null, groups[0]));
            Equal("Adds 18 to 300 Lightning Damage", originals[2].Label);
            Equal("+73 to Accuracy Rating", originals[4].Label);
            Equal<decimal?>(505.11m, d.Total);
            Equal(true, ordered.Skip(originals.Length).Any());
            Equal(true, ordered.Skip(originals.Length).All(r => r.Field == TradeField.PseudoStat));
            Equal(rows.Count(r => r.IsStat), ordered.Count);
        });
        Test("compact ordering preserves numeric source positions within groups and keeps unknowns separate", () => {
            var line = new ModifierLine("Example", []);
            var group = new ModifierGroup(1, ModifierKind.Prefix, null, null, 2, [], null, [line]);
            var groups = Enumerable.Repeat(group, 12).ToArray();
            groups[0] = group with { Kind = ModifierKind.Suffix };
            groups[1] = group with { Kind = ModifierKind.Unknown };
            var row = new TradeFilterRow("mod:0:0", TradeField.ExactStat, "Example", null, null, "");
            var input = new[] { row with { Key = "pseudo:one", Field = TradeField.PseudoStat }, row with { Key = "mod:10:0" }, row, row with { Key = "mod:1:0" }, row with { Key = "mod:2:0" }, row with { Key = "base", Field = TradeField.BaseType } };
            var ordered = CompactFilterPresentation.OrderStats(input, groups);
            Equal("mod:2:0,mod:10:0,mod:0:0,mod:1:0,pseudo:one", string.Join(",", ordered.Select(r => r.Key)));
            Equal(CompactStatSection.Other, CompactFilterPresentation.Section(row, null));
        });
        Test("compact group separators skip hidden and empty sections", () => {
            var sections = new CompactStatSection?[] { null, CompactStatSection.Rune, null, CompactStatSection.Prefix, CompactStatSection.Prefix, null, CompactStatSection.Suffix, CompactStatSection.Pseudo, CompactStatSection.Pseudo };
            Equal("False,False,False,True,False,False,True,True,False", string.Join(",", CompactFilterPresentation.SectionBreaks(sections)));
            Equal(0, CompactFilterPresentation.SectionBreaks([]).Count);
            Equal(false, CompactFilterPresentation.SectionBreaks([CompactStatSection.Suffix]).Single());
        });
        Test("collapsed item filter summary reports active constraints and excludes stats", () => {
            var baseRow = new TradeFilterRow("base", TradeField.BaseType, "Base / type", null, "Flamberge", "");
            var dps = new TradeFilterRow("dps", TradeField.TotalDps, "Total DPS", 505.1m, null, "");
            var stat = new TradeFilterRow("mod:0:0", TradeField.ExactStat, "Damage", 43, null, "");
            var choices = new[] { new TradeFilterChoice(baseRow, true, Option: "Flamberge"), new TradeFilterChoice(dps, true, "454.5", ""), new TradeFilterChoice(stat, true, "40") };
            var settings = new PriceCheckSettings("Standard", SmartSearchMode.Smart, "online", "false");
            var result = CompactFilterPresentation.ItemFilterSummary(choices, settings);
            Equal("2 item filters · Smart · Not corrupted · In person", result.Label);
            Equal(true, result.Hint.Contains("Flamberge") && result.Hint.Contains("454.5") && result.Hint.Contains("Standard"));
            Equal(false, result.Hint.Contains("Damage:"));
        });
        Test("compact filters only offer detected item properties plus price and listing age", () => {
            var fields = TradeOptions.RelevantFields(new Dictionary<string,string> { ["crit"] = "5", ["aps"] = "1.25", ["rune_sockets"] = "2" }).Select(f => f.Key).ToHashSet();
            Equal(true, fields.SetEquals(new[] { "crit", "aps", "rune_sockets", "price", "indexed" }));
            Equal(false, fields.Contains("map_tier") || fields.Contains("account") || fields.Contains("es"));
        });
        Test("price check settings migrate league and persist separate local defaults", () => InTemp(dir => {
            string path = Path.Combine(dir, "price-check-settings.json");
            var initial = PriceCheckSettings.Load(path, "Standard", out var warning);
            Equal<string?>(null, warning); Equal("Standard", initial.League); Equal(SmartSearchMode.Category, initial.Mode);
            var custom = new PriceCheckSettings("Private league", SmartSearchMode.Exact, "online", "false", 85);
            custom.Save(path); Equal(custom, PriceCheckSettings.Load(path, "Standard", out warning)); Equal<string?>(null, warning);
        }));
        Test("invalid price check defaults fail safely and preserve existing file", () => InTemp(dir => {
            string path = Path.Combine(dir, "price-check-settings.json");
            var valid = new PriceCheckSettings("Standard"); valid.Save(path); var before = File.ReadAllText(path);
            foreach (var invalid in new[] { valid with { League = "bad/league" }, valid with { Mode = (SmartSearchMode)99 }, valid with { Listing = "bad" }, valid with { Corruption = "bad" }, valid with { ManualMinimumPercent = 0 }, valid with { SchemaVersion = 2 } })
                Throws<InvalidDataException>(() => invalid.Save(path));
            Equal(before, File.ReadAllText(path)); File.WriteAllText(path, "not json");
            Equal(valid, PriceCheckSettings.Load(path, "Standard", out var warning)); Equal(true, warning is not null); Equal("not json", File.ReadAllText(path));
        }));

        Test("exact retains actual base; unsupported categories and uniques retain identity", () => {
            var rows=TradeFilters.Rows(smartSword,smartSwordDps,null,TradeMode.Exact);
            Equal(true,rows.Single(r=>r.Field==TradeField.BaseType).DefaultSelected);
            Equal(false,rows.Any(r=>r.Field==TradeField.Category));
            foreach(var mode in new[]{TradeMode.Pseudo,TradeMode.Category}) {
                var unknown=TradeFilters.Rows(smartSword with {ItemClass="Unknown Sword Variant"},smartSwordDps,null,mode);
                Equal(false,unknown.Any(r=>r.Field==TradeField.Category));
                Equal(true,unknown.Single(r=>r.Field==TradeField.BaseType).DefaultSelected);
                var unique=TradeFilters.Rows(smartSword with {Rarity="Unique"},smartSwordDps,null,mode);
                Equal(false,unique.Any(r=>r.Field==TradeField.Category));
                Equal(true,unique.Single(r=>r.Field==TradeField.BaseType).DefaultSelected);
                Equal(true,unique.Single(r=>r.Field==TradeField.UniqueName).DefaultSelected);
            }
        });
        Test("Kraken Fang category mode sends category and rarity without base or stats", () => {
            var item=Parse(Fixture("kraken-fang.txt")); var d=calculator.Calculate(item);
            var rows=TradeFilters.Rows(item,d,pseudo.Calculate(item),TradeMode.Category);
            var choices=DefaultChoices(rows);
            Equal(2,choices.Count(x=>x.Selected));
            var cat=rows.Single(r=>r.Field==TradeField.Category);
            Equal("Two-handed Sword",CompactFilterPresentation.OptionLabel(cat,cat.Option!));
            Equal("Category · Two-handed Sword",CompactFilterPresentation.Label(cat,null));
            Equal(false,rows.Any(r=>r.Field==TradeField.BaseType));
            Equal(true,rows.Any(r=>r.Field==TradeField.TotalDps));
            Equal(item.Modifiers.Sum(g=>g.Lines.Count),rows.Count(r=>r.Field==TradeField.ExactStat));
            var q=Query(Link(choices));
            Equal(false,q.TryGetProperty("type",out _)); Equal(false,q.TryGetProperty("name",out _));
            Equal("weapon.twosword",PropertyFilter(q,"type_filters","category").GetProperty("option").GetString());
            Equal("rare",PropertyFilter(q,"type_filters","rarity").GetProperty("option").GetString());
            Equal(false,q.GetProperty("filters").TryGetProperty("equipment_filters",out _));
            Equal(0,q.GetProperty("stats")[0].GetProperty("filters").GetArrayLength());
        });
        Test("category weapon accepts DPS without stat IDs and reset removes bounds", () => {
            var item=Parse(Fixture("kraken-fang.txt"));
            var d=calculator.Calculate(item);
            var rows=TradeFilters.Rows(item,d,pseudo.Calculate(item),TradeMode.Category);
            var choices=DefaultChoices(rows);
            var dps=choices.Single(c=>c.Row.Field==TradeField.TotalDps);
            Equal(false,dps.Selected);
            var edited=choices.Select(c=>c==dps ? c with {Selected=true,Minimum="450"} : c).ToArray();
            var q=Query(Link(edited));
            Equal(450m,PropertyFilter(q,"equipment_filters","dps").GetProperty("min").GetDecimal());
            Equal("weapon.twosword",PropertyFilter(q,"type_filters","category").GetProperty("option").GetString());
            Equal(0,q.GetProperty("stats")[0].GetProperty("filters").GetArrayLength());
            Equal(false,Query(Link(DefaultChoices(rows))).GetProperty("filters").TryGetProperty("equipment_filters",out _));
        });
        Test("category cannot submit a selected unresolved modifier", () => {
            var row=FilterRows(TradeMode.Category).First(r=>r.IsStat);
            var c=new TradeFilterChoice(row,true);
            Equal(true,TradeFilters.NeedsTradeId(c));
            Throws<InvalidDataException>(()=>Link(c));
        });
        Test("manual search only offers to deselect unresolved active stats", () => {
            var row = new TradeFilterRow("res", TradeField.PseudoStat, "Resistance", 26, null, "");
            var missing = new TradeFilterChoice(row, true, "23");
            Equal(true, TradeFilters.NeedsTradeId(missing));
            Equal(false, TradeFilters.NeedsTradeId(missing with {Selected=false}));
            Equal(false, TradeFilters.NeedsTradeId(missing with {TradeId="pseudo.pseudo_total_elemental_resistance"}));
            Equal(true, TradeFilters.NeedsTradeId(missing with {TradeId="explicit.stat_123"}));
            Equal(false, TradeFilters.NeedsTradeId(Pick("base")));
            Throws<InvalidDataException>(()=>Link(missing));
        });
        if (Environment.GetEnvironmentVariable("DIVINETRADE_CASES") is {Length: > 0} casesPath)
        {
            using var cases = JsonDocument.Parse(File.ReadAllText(casesPath));
            foreach (var sample in cases.RootElement.GetProperty("cases").EnumerateArray())
            {
                if (sample.GetProperty("kind").GetString() != "clipboard") continue;
                Test("offline browser draft " + sample.GetProperty("id").GetString(), () => {
                    var item = Parse(sample.GetProperty("clipboard").GetString()!);
                    var expected = sample.GetProperty("expectedItem");
                    Equal(expected.GetProperty("itemClass").GetString(), item.ItemClass);
                    Equal(expected.GetProperty("rarity").GetString(), item.Rarity);
                    var d = calculator.Calculate(item);
                    var rows = TradeFilters.Rows(item,d,pseudo.Calculate(item),TradeMode.Pseudo);
                    var choices = DefaultChoices(rows);
                    var q = Query(Link(choices.Select(c => TradeFilters.NeedsTradeId(c) ? c with {Selected=false} : c).ToArray()));
                    if (item.Rarity == "Unique")
                        Equal(expected.GetProperty("displayName").GetString(),q.GetProperty("name").GetString());
                    else if (InspectionLayout.IdentityOnly(InspectionLayout.Kind(item)))
                        Equal(item.BaseType,q.GetProperty("type").GetString());
                    else
                    {
                        Equal(false,q.TryGetProperty("type",out _));
                        Equal(TradeCategories.ForItemClass(item.ItemClass)!.Id,PropertyFilter(q,"type_filters","category").GetProperty("option").GetString());
                    }
                });
            }
        }
        Test("category mode selects a known magic category without guessing a base", () => {
            var rows=TradeFilters.Rows(smartSword with {Rarity="Magic"},smartSwordDps,null,TradeMode.Category);
            Equal("weapon.twosword",rows.Single(r=>r.Field==TradeField.Category && r.DefaultSelected).Option);
            Equal(false,rows.Any(r=>r.Field==TradeField.BaseType));
        });
        Test("legacy BaseItem settings numeric mode migrates to Category", () => InTemp(dir => {
            string path=Path.Combine(dir,"price-check-settings.json");
            File.WriteAllText(path,"{\"League\":\"Standard\",\"Mode\":4,\"Listing\":\"available\",\"Corruption\":\"any\",\"ManualMinimumPercent\":90,\"SchemaVersion\":1}");
            var settings=PriceCheckSettings.Load(path,"Standard",out var warning);
            Equal<string?>(null,warning); Equal(SmartSearchMode.Category,settings.Mode);
            settings.Save(path); Equal(settings,PriceCheckSettings.Load(path,"Standard",out warning));
        }));
        Test("category cannot be silently changed or guessed", () => {
            var row=TradeFilters.Rows(smartSword,smartSwordDps,null,TradeMode.Category).Single(r=>r.Field==TradeField.Category);
            Throws<InvalidDataException>(()=>Link(new TradeFilterChoice(row,true,Option:"weapon.bow")));
            Throws<InvalidDataException>(()=>Link(new TradeFilterChoice(row,true,Option:"Two-handed Sword")));
            Equal(false,Query(Link(new TradeFilterChoice(row,false),Pick("base"))).TryGetProperty("filters",out _));
        });
    }
}
