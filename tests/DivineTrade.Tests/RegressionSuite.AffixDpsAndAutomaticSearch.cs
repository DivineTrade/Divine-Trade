// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void AffixDpsAndAutomaticSearch()
    {
        Test("Kraken Fang hybrid displays one shared P5 and preserves independent stat choices", () => {
            var item=Parse(Fixture("kraken-fang.txt")); var d=calculator.Calculate(item);
            var group=item.Modifiers[3]; Equal(ModifierKind.Prefix,group.Kind); Equal(2,group.Lines.Count);
            var rows=TradeFilters.Rows(item,d,null,TradeMode.Exact).Where(r=>r.Key is "mod:3:0" or "mod:3:1").ToArray();
            Equal(2,rows.Length); Equal(43m,rows[0].Actual!.Value); Equal(73m,rows[1].Actual!.Value);
            Equal("False,True,False",string.Join(",",CompactFilterPresentation.AffixContinuations(new[]{(Group:(ModifierGroup?)group,Visible:true),(Group:(ModifierGroup?)group,Visible:true),(Group:(ModifierGroup?)item.Modifiers[4],Visible:true)})));
            var q=Query(Link(new TradeFilterChoice(rows[0],true,"40",TradeId:"explicit.stat_123"),new TradeFilterChoice(rows[1],true,"70",TradeId:"explicit.stat_456")));
            Equal(2,q.GetProperty("stats")[0].GetProperty("filters").GetArrayLength());
        });
        Test("shared affix tags survive hidden first line and never combine separate same-tier affixes", () => {
            var g=Parse(Fixture("kraken-fang.txt")).Modifiers[3]; var equalButDistinct=g with { };
            var lines=new (ModifierGroup? Group,bool Visible)[]{(g,false),(g,true),(equalButDistinct,true),(equalButDistinct,true),(null,true),(g,true)};
            Equal("False,False,False,True,False,False",string.Join(",",CompactFilterPresentation.AffixContinuations(lines)));
        });

        Test("Kraken Fang hybrid has one joined display row in clipboard order", () => {
            var item=Parse(Fixture("kraken-fang.txt")); var d=calculator.Calculate(item);
            var rows=TradeFilters.Rows(item,d,null,TradeMode.Exact).Where(r=>r.Key is "mod:2:0" or "mod:3:0" or "mod:3:1" or "mod:4:0").ToArray();
            Equal(4,rows.Length);
            var entries=new[]{(rows[0],(ModifierGroup?)item.Modifiers[2]),(rows[1],(ModifierGroup?)item.Modifiers[3]),(rows[2],(ModifierGroup?)item.Modifiers[3]),(rows[3],(ModifierGroup?)item.Modifiers[4])};
            var runs=CompactFilterPresentation.AffixRuns(entries);
            Equal(3,runs.Count); Equal((1,2),runs[1]);
            Equal("43% increased Physical Damage | +73 to Accuracy Rating",CompactFilterPresentation.AffixLabel(rows.Skip(1).Take(2),item.Modifiers[3]));
        });
        Test("hybrid presentation does not combine distinct affixes or non-advanced sources", () => {
            var item=Parse(Fixture("kraken-fang.txt")); var group=item.Modifiers[3];
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Exact).Where(r=>r.Key is "mod:3:0" or "mod:3:1").ToArray();
            var separate=new[]{(rows[0],(ModifierGroup?)group),(rows[1],(ModifierGroup?)(group with {}))};
            Equal(2,CompactFilterPresentation.AffixRuns(separate).Count);
            var unknown=group with { RawHeader=null };
            Equal(2,CompactFilterPresentation.AffixRuns(new[]{(rows[0],(ModifierGroup?)unknown),(rows[1],(ModifierGroup?)unknown)}).Count);
        });
        Test("Emperor's Flamberge renders one T2 hybrid band but keeps two independent trade stats", () => {
            var item=Parse(Fixture("emperors-flamberge-hybrid.txt"));
            Equal(2,item.Modifiers.Count);
            var group=item.Modifiers[1];
            Equal("Emperor's",group.Name);Equal<int?>(2,group.Tier);Equal(ModifierKind.Prefix,group.Kind);Equal(2,group.Lines.Count);
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Category,catalog:catalog);
            var phys=rows.Single(r=>r.Key=="mod:1:0");
            var accuracy=rows.Single(r=>r.Key=="mod:1:1");
            var implicitRow=rows.Single(r=>r.Key=="mod:0:0");
            Equal<decimal?>(73m,phys.Actual);Equal<decimal?>(152m,accuracy.Actual);
            Equal("P2",CompactFilterPresentation.InlineTag(phys,group));
            var lines=new (TradeFilterRow Row,ModifierGroup? Group,bool Visible)[]{
                (implicitRow,item.Modifiers[0],true),(phys,group,true),(accuracy,group,true)};
            var bands=CompactFilterPresentation.VisibleAffixBands(lines);
            Equal((false,false),bands[0]);Equal((true,false),bands[1]);Equal((true,true),bands[2]);
            // Hidden first line does not hide the visible line's tier label.
            lines[1]=(phys,group,false);
            var hidden=CompactFilterPresentation.VisibleAffixBands(lines);
            Equal((false,false),hidden[2]);
            // Equal labels/tiers are never sufficient to establish affix identity.
            lines[1]=(phys,group,true);lines[2]=(accuracy,group with {},true);
            Equal((false,false),CompactFilterPresentation.VisibleAffixBands(lines)[2]);
            var physId=CanonicalStatResolver.Resolve(catalog,phys,group,item).Id;
            var accuracyId=CanonicalStatResolver.Resolve(catalog,accuracy,group,item).Id;
            Equal("explicit.stat_1509134228",physId);
            Equal("explicit.stat_691932474",accuracyId);
            var filters=Query(Link(new TradeFilterChoice(phys,true,"65",TradeId:physId!),
                new TradeFilterChoice(accuracy,true,"136",TradeId:accuracyId!))).GetProperty("stats")[0].GetProperty("filters");
            Equal(2,filters.GetArrayLength());
            Equal(65m,filters[0].GetProperty("value").GetProperty("min").GetDecimal());
            Equal(136m,filters[1].GetProperty("value").GetProperty("min").GetDecimal());
            Equal(1,Query(Link(new TradeFilterChoice(phys,true,"65",TradeId:physId!),
                new TradeFilterChoice(accuracy,false,"136",TradeId:accuracyId!))).GetProperty("stats")[0].GetProperty("filters").GetArrayLength());
        });
        Test("hybrid checkbox reflects all none and partial without merging filter bounds", () => {
            Equal<bool?>(false,CompactFilterPresentation.AffixSelection(new[]{false,false}));
            Equal<bool?>(true,CompactFilterPresentation.AffixSelection(new[]{true,true}));
            Equal<bool?>(null,CompactFilterPresentation.AffixSelection(new[]{true,false}));
        });

        Test("advanced search shows every original stat even when a selected pseudo covers it", () => {
            var item = Parse(Fixture("kraken-fingers-crafted-desecrated.txt"));
            var rows = TradeFilters.Rows(item, calculator.Calculate(item), pseudo.Calculate(item), TradeMode.Category);
            var chaos = rows.Single(r => r.Key == "pseudo:chaos-res");
            var covered = chaos.SourceKeys.ToHashSet(StringComparer.Ordinal);
            foreach (var row in rows.Where(r => r.IsStat))
            {
                ModifierGroup? group = row.Field == TradeField.ExactStat
                    ? item.Modifiers[int.Parse(row.Key.Split(':')[1])] : null;
                bool redundant = CompactFilterPresentation.CanHide(row, false, covered, group);
                Equal(!redundant, CompactFilterPresentation.ShowRow(false, redundant));
                Equal(true, CompactFilterPresentation.ShowRow(true, redundant));
                Equal(true, CompactFilterPresentation.ShowRow(false, CompactFilterPresentation.CanHide(row, true, covered, group)));
            }
            Equal(2, rows.Count(r => CompactFilterPresentation.CanHide(r, false, covered)));
        });
        Test("advanced hybrid presentation uses only the original full-width child editors", () => {
            Equal((true,false,false), CompactFilterPresentation.HybridLayout(false,false,false,false,false));
            Equal((true,true,false), CompactFilterPresentation.HybridLayout(false,true,false,false,false));
            Equal((true,true,false), CompactFilterPresentation.HybridLayout(false,false,false,true,false));
            Equal((true,true,false), CompactFilterPresentation.HybridLayout(false,false,false,false,true));
            foreach (bool expanded in new[]{ false, true })
                Equal((false,true,true), CompactFilterPresentation.HybridLayout(true,expanded,false,false,false));
            // Switching the layout has no bearing on the selected sub-stat or bounds.
            var item=Parse(Fixture("kraken-fang.txt"));
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Exact)
                .Where(r=>r.Key is "mod:3:0" or "mod:3:1").ToArray();
            var choices=new[]{ new TradeFilterChoice(rows[0],true,"39","50",TradeId:"explicit.stat_123"),
                new TradeFilterChoice(rows[1],false,"65",TradeId:"explicit.stat_456") };
            string before=Link(choices).Json;
            var layout=CompactFilterPresentation.HybridLayout(true,false,false,false,false);
            Equal(true,layout.Children);
            Equal(before,Link(choices).Json);
            Equal(1,Query(Link(choices)).GetProperty("stats")[0].GetProperty("filters").GetArrayLength());
        });
        Test("Phoenix Hunger shows physical and lightning DPS without altering the total filter", () => {
            var item = Parse(Fixture("phoenix-hunger-dps-parts.txt"));
            var d = calculator.Calculate(item);
            Equal<decimal?>(363.125m, d.Total);
            Equal<decimal?>(131.25m, d.Physical);
            Equal<decimal?>(231.875m, d.Elemental);
            Equal(363.125m,d.Breakdown.Sum(b=>b.Dps));
            var parts = CompactFilterPresentation.DpsParts(d);
            Equal("Physical,Lightning",string.Join(",",parts.Select(p=>p.Type)));
            Equal("131.25 Phys + 231.88 Lightning",string.Join(" + ",parts.Select(p=>p.Text)));
            var rows = TradeFilters.Rows(item,d,null,TradeMode.Category);
            var total = rows.Single(r=>r.Field==TradeField.TotalDps);
            Equal("326.8",TradeFilters.SuggestedMinimum(total,90));
            Equal(326.8m,PropertyFilter(Query(Link(new TradeFilterChoice(total,true,"326.8"))),"equipment_filters","dps").GetProperty("min").GetDecimal());
            // Rune presentation does not alter its source or searchable stat ID.
            var rune = item.Modifiers.Single(g=>g.Kind==ModifierKind.Rune);
            var row = rows.Single(r=>r.Key=="mod:0:0");
            Equal(true,CompactFilterPresentation.UsesRuneIcon(row,rune));
            Equal(false,CompactFilterPresentation.UsesRuneIcon(row,item.Modifiers[1]));
            Equal(false,CompactFilterPresentation.UsesRuneIcon(row with { Field=TradeField.PseudoStat },rune));
            var cat = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            Equal("rune.stat_3336890334",CanonicalStatResolver.Resolve(cat,row,rune,item).Id);
        });
        Test("annotated elemental aggregate exposes each type without double counting", () => {
            var item = Parse(Fixture("victory-gutter-weapon-comparison.txt"));
            var d = calculator.Calculate(item);
            Equal<decimal?>(573m,d.Total);
            Equal<decimal?>(420m,d.Elemental);
            Equal("Physical,Fire,Cold,Lightning",string.Join(",",d.Breakdown.Select(b=>b.Type)));
            Equal("153 Phys + 57 Fire + 178.5 Cold + 184.5 Lightning",
                string.Join(" + ",CompactFilterPresentation.DpsParts(d).Select(p=>p.Text)));
            Equal(573m,d.Breakdown.Sum(b=>b.Dps));
            var mixed = Calc("Elemental Damage: 10-20 (fire), 20-40\nAttacks per Second: 2");
            Equal("90 Elemental",CompactFilterPresentation.DpsParts(mixed).Single().Text);
            var duplicate = Calc("Elemental Damage: 10-20 (fire), 5-10 (fire), 10-20 (cold)\nAttacks per Second: 1");
            Equal("22.5 Fire + 15 Cold",string.Join(" + ",CompactFilterPresentation.DpsParts(duplicate).Select(p=>p.Text)));
            var conflict=Calc("Elemental Damage: 10-30 (fire) (cold)\nAttacks per Second: 1");
            Equal("20 Elemental",CompactFilterPresentation.DpsParts(conflict).Single().Text);
            var typed=Calc("Elemental Damage: 10-30\nFire Damage: 10-20\nCold Damage: 0-10\nAttacks per Second: 2");
            Equal("30 Fire + 10 Cold",string.Join(" + ",CompactFilterPresentation.DpsParts(typed).Select(p=>p.Text)));
        });
        Test("inline DPS excludes zero components and does not create chaos-total trade filters", () => {
            var item=Parse("Item Class: Bows\nRarity: Rare\nName\nBase\n--------\nPhysical Damage: 0-0\nFire Damage: 1-3\nLightning Damage: 0-0\nChaos Damage: 4-6\nAttacks per Second: 2");
            var d=calculator.Calculate(item);
            Equal("4 Fire + 10 Chaos",string.Join(" + ",CompactFilterPresentation.DpsParts(d).Select(p=>p.Text)));
            Equal(false,TradeFilters.Rows(item,d,null,TradeMode.Category).Any(r=>r.Field==TradeField.TotalDps));
            Equal(0,CompactFilterPresentation.DpsParts(Calc("Physical Damage: 10-20")).Count);
        });
        Test("elemental DPS options are derived from real typed rolls and reviewed local stat IDs", () => {
            var item = Parse(Fixture("victory-gutter-weapon-comparison.txt"));
            var d = calculator.Calculate(item);
            var cat = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory, "data", "trade-stats.en.json"));
            var edps = TradeFilters.Rows(item, d, null, TradeMode.Category, catalog: cat).Single(r => r.Field == TradeField.ElementalDps);
            Equal("Any,Fire,Cold,Lightning", string.Join(",", edps.ElementalOptions.Select(o => o.Scope)));
            Equal(420m, edps.ElementalOptions[0].Dps);
            Equal(57m, edps.ElementalOptions[1].Dps);
            Equal(178.5m, edps.ElementalOptions[2].Dps);
            Equal(184.5m, edps.ElementalOptions[3].Dps);
            Equal(0, edps.ElementalOptions[0].ExcludeIds.Count);
            var fire = edps.ElementalOptions.Single(o => o.Scope == ElementalDpsScope.Fire);
            Equal(12, fire.ExcludeIds.Count);
            foreach (var prefix in new[] { "explicit", "fractured", "crafted", "enchant", "rune", "desecrated" }) {
                Equal(true, fire.ExcludeIds.Contains(prefix + ".stat_1037193709"));
                Equal(true, fire.ExcludeIds.Contains(prefix + ".stat_3336890334"));
                Equal(false, fire.ExcludeIds.Contains(prefix + ".stat_709508406"));
            }
            var selected = edps with { Actual = fire.Dps };
            var min = TradeFilters.SuggestedMinimum(selected, 90);
            Equal("51.3", min);
            var q = Query(Link(new TradeFilterChoice(selected, true, min) { ElementalScope = ElementalDpsScope.Fire }));
            Equal(51.3m, PropertyFilter(q, "equipment_filters", "edps").GetProperty("min").GetDecimal());
            var notGroup = q.GetProperty("stats").EnumerateArray().Single(g => g.GetProperty("type").GetString() == "not");
            Equal(true, fire.ExcludeIds.ToHashSet().SetEquals(notGroup.GetProperty("filters").EnumerateArray().Select(f => f.GetProperty("id").GetString()!)));
            var any = Query(Link(new TradeFilterChoice(edps, true, "378")));
            Equal(378m, PropertyFilter(any, "equipment_filters", "edps").GetProperty("min").GetDecimal());
            Equal(false, any.GetProperty("stats").EnumerateArray().Any(g => g.GetProperty("type").GetString() == "not"));
            var coldRow = new TradeFilterRow("mod:cold", TradeField.ExactStat, "Adds Cold Damage", 10, null, "");
            Throws<InvalidDataException>(() => Link(new TradeFilterChoice(selected, true, min) { ElementalScope = ElementalDpsScope.Fire },
                new TradeFilterChoice(coldRow, true, "9", TradeId: "explicit.stat_1037193709")));
            Throws<InvalidDataException>(() => Link(new TradeFilterChoice(edps with { ElementalOptions = [] }, true, min) { ElementalScope = ElementalDpsScope.Fire }));
        });
        Test("elemental scope does not guess missing types or require a catalog for Any", () => {
            var cat = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory, "data", "trade-stats.en.json"));
            var fire = Calc("Fire Damage: 20-45\nAttacks per Second: 2");
            Equal("Any,Fire", string.Join(",", ElementalDpsFilters.Options(fire, cat).Select(o => o.Scope)));
            Equal(65m, ElementalDpsFilters.Options(fire, cat).Single(o => o.Scope == ElementalDpsScope.Fire).Dps);
            Equal(1, ElementalDpsFilters.Options(fire, null).Count);
            var combined = Calc("Elemental Damage: 10-20 (fire), 20-40\nAttacks per Second: 2");
            Equal(1, ElementalDpsFilters.Options(combined, cat).Count);
            Equal(ElementalDpsScope.Any, ElementalDpsFilters.Options(combined, cat).Single().Scope);
            Equal(false, ElementalDpsFilters.ValidExclusions(ElementalDpsScope.Fire, ["explicit.stat_709508406", "explicit.stat_1037193709"]));
        });
        Test("identified unique inspections use exactly the default identity and only one automatic attempt", () => {
            foreach (var fixture in new[] { "unique-evergrasping-ring.txt", "unique-gloomform.txt", "unique-sunken-vessel.txt" })
            {
                var item = Parse(Fixture(fixture));
                var rows = TradeFilters.Rows(item, calculator.Calculate(item), null, TradeMode.Category);
                var draft = new TradeDraft("Example League", "available", "any", rows.Select(r => new TradeFilterChoice(r, r.DefaultSelected, Option: r.Option ?? "")).ToArray());
                var gate = new UniqueInspectionSearch();
                Equal(true, gate.TrySchedule(item, true));
                Equal(false, gate.TrySchedule(item, true));
                Equal(TimeSpan.FromMilliseconds(700), UniqueInspectionSearch.Delay);
                Equal(true, gate.TryConsume(item, draft, true));
                Equal(false, gate.TryConsume(item, draft, true));
                Equal(false, gate.TrySchedule(item, true));
                var link = TradeFilters.Build(draft);
                var q = Query(link);
                Equal(item.Name, q.GetProperty("name").GetString());
                Equal(item.BaseType, q.GetProperty("type").GetString());
                Equal("unique", PropertyFilter(q, "type_filters", "rarity").GetProperty("option").GetString());
                Equal(0, link.Warnings.Count);
                Equal(0, q.GetProperty("stats")[0].GetProperty("filters").GetArrayLength());
            }
        });
        Test("unique automatic search is cancelled or denied rather than queued, broadened or retried", () => {
            var item = Parse(Fixture("unique-gloomform.txt"));
            var rows = TradeFilters.Rows(item, calculator.Calculate(item), null, TradeMode.Category);
            var draft = new TradeDraft("Example League", "available", "any", rows.Select(r => new TradeFilterChoice(r, r.DefaultSelected, Option: r.Option ?? "")).ToArray());
            foreach (var ineligible in new[] { item with { Rarity = "Rare" }, item with { Rarity = "Magic" }, item with { Rarity = "Normal" }, item with { States = ["Unidentified"] }, item with { Name = "" }, item with { Name = item.BaseType } })
                Equal(false, new UniqueInspectionSearch().TrySchedule(ineligible, true));
            Equal(false, new UniqueInspectionSearch().TrySchedule(item, false));
            var cancelled = new UniqueInspectionSearch(); Equal(true, cancelled.TrySchedule(item, true)); cancelled.Cancel();
            Equal(false, cancelled.TryConsume(item, draft, true)); Equal(false, cancelled.TrySchedule(item, true));
            var hidden = new UniqueInspectionSearch(); Equal(true, hidden.TrySchedule(item, true));
            Equal(false, hidden.TryConsume(item, draft, false)); Equal(false, hidden.TryConsume(item, draft, true));
            foreach (var modified in new[] {
                draft with { Choices = draft.Choices.Select(c => c.Row.Field == TradeField.UniqueName ? c with { Selected = false } : c).ToArray() },
                draft with { Choices = draft.Choices.Select(c => c.Row.Field == TradeField.UniqueName ? c with { Option = "Other Unique" } : c).ToArray() },
                draft with { Choices = draft.Choices.Select(c => c.Row.IsStat ? c with { Selected = true } : c).ToArray() },
                draft with { Extra = [new SiteValue("ilvl", "70", "", "")] }
            }) {
                var gate = new UniqueInspectionSearch(); Equal(true, gate.TrySchedule(item, true));
                Equal(false, gate.TryConsume(item, modified, true)); Equal(false, gate.TryConsume(item, draft, true));
            }
        });
        Test("automatic searches and market references default off and support opt-in", () => InTemp(dir => {
            var path = Path.Combine(dir, "price-check-settings.json");
            File.WriteAllText(path, "{\"League\":\"Standard\",\"Mode\":4,\"Listing\":\"available\",\"Corruption\":\"any\",\"ManualMinimumPercent\":90,\"SchemaVersion\":1}");
            var settings = PriceCheckSettings.Load(path, "Standard", out var warning);
            Equal<string?>(null, warning); Equal(false, settings.AutoSearchUniques); Equal(false,settings.AutoSearchCommunity); Equal(false,settings.AutoSearchEndgame); Equal(false,settings.ShowEconomyReferences);
            (settings with { AutoSearchUniques = true }).Save(path);
            Equal(true, PriceCheckSettings.Load(path, "Standard", out warning).AutoSearchUniques);
            Equal<string?>(null, warning);
        }));
    }
}
