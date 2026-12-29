// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void LayoutAndStatEdgeCases()
    {

        Test("Three-socket exceptional cuirass is a crafting base only with matching base, level and sockets", () =>
        {
            var raw="Item Class: Body Armours\nRarity: Normal\nExceptional Abyssal Cuirass\n--------\nArmour: 570\n--------\nSockets: S S S\n--------\nItem Level: 80";
            var rules=ParseRules(CommunityPackText());
            Equal("crafting-base",rules.Evaluate(Parse(raw)).Matches.Single(m=>m.Id=="normal-exceptional-abyssal-cuirass-3-sockets").Category);
            Equal(false,rules.Evaluate(Parse(raw.Replace("Sockets: S S S","Sockets: S S"))).Matches.Any(m=>m.Id=="normal-exceptional-abyssal-cuirass-3-sockets"));
            Equal(false,rules.Evaluate(Parse(raw.Replace("Item Level: 80","Item Level: 79"))).Matches.Any(m=>m.Id=="normal-exceptional-abyssal-cuirass-3-sockets"));
            Equal(false,rules.Evaluate(Parse(raw.Replace("Exceptional Abyssal Cuirass","Exceptional Other Cuirass"))).Matches.Any(m=>m.Id=="normal-exceptional-abyssal-cuirass-3-sockets"));
        });
        Test("Equipment header shows original base before category without changing search identity", () =>
        {
            var item=Parse("Item Class: Body Armours\nRarity: Normal\nExceptional Abyssal Cuirass\n--------\nArmour: 570\n--------\nSockets: S S S\n--------\nItem Level: 80");
            Equal("Exceptional Abyssal Cuirass · Body Armour",InspectionLayout.Title(item));
            Equal("Exceptional Abyssal Cuirass",item.BaseType);
        });
        Test("Equipment and unique retain category and exact unique identity", () =>
        {
            var rare=Parse(Fixture("kraken-fang.txt"));
            Equal(InspectionKind.Equipment,InspectionLayout.Kind(rare));
            Equal(InspectionKind.Equipment,InspectionLayout.Kind(rare with {Rarity="Magic"}));
            Equal(InspectionKind.Equipment,InspectionLayout.Kind(rare with {Rarity="Normal"}));
            var unique=Parse(Fixture("unique-evergrasping-ring.txt"));
            Equal(InspectionKind.Unique,InspectionLayout.Kind(unique));
            Equal("Evergrasping Ring",InspectionLayout.Title(unique));
            Equal(3,TypedDraft(unique).Choices.Count(c=>c.Selected));
            var rollrow=TypedDraft(unique).Choices.Single(c=>c.Row.Key=="mod:1:0").Row;
            var roll=InspectionLayout.UniqueRoll(InspectionKind.Unique,rollrow,unique.Modifiers[1]);
            Equal<decimal?>(83,roll?.Actual); Equal<decimal?>(60,roll?.Min); Equal<decimal?>(100,roll?.Max);
            Equal<ModifierRoll?>(null,InspectionLayout.UniqueRoll(InspectionKind.Equipment,rollrow,unique.Modifiers[1]));
        });
        Test("Compact inspection hides redundancies but not selected, highlighted or crafted originals", () =>
        {
            var group=new ModifierGroup(1,ModifierKind.Suffix,null,null,1,[],"{ Suffix Modifier }",[new ModifierLine("+31 to Strength",[])]);
            var raw=new InspectionRow(new TradeFilterRow("mod:0:0",TradeField.ExactStat,"Strength",31,null,""){SourceKeys=["mod:0:0"]},group,false,false);
            var strength=new InspectionRow(new TradeFilterRow("pseudo:strength",TradeField.PseudoStat,"Strength sum",31,null,""){SourceKeys=["mod:0:0"]},null,false,false);
            var sum=strength with {Row=strength.Row with {Key="pseudo:attribute-sum"}};
            var physical=new InspectionRow(new TradeFilterRow("pdps",TradeField.PhysicalDps,"Physical DPS",100,null,""),null,false,false);
            var total=physical with {Row=physical.Row with {Key="dps",Field=TradeField.TotalDps}};
            var hidden=InspectionLayout.HiddenInCompact(InspectionKind.Equipment,[raw,strength,sum,physical,total]);
            Equal(true,hidden.Contains(raw.Row.Key)); Equal(true,hidden.Contains(sum.Row.Key)); Equal(true,hidden.Contains(total.Row.Key));
            Equal(false,hidden.Contains(strength.Row.Key));
            foreach(var original in new[]{raw with {Selected=true},raw with {Highlighted=true},raw with {Group=group with {Source="Crafted"}}})
                Equal(false,InspectionLayout.HiddenInCompact(InspectionKind.Equipment,[original,strength]).Contains(raw.Row.Key));
            Equal(false,InspectionLayout.HiddenInCompact(InspectionKind.Equipment,[raw,strength with {Searchable=false}]).Contains(raw.Row.Key));
            Equal(false,InspectionLayout.HiddenInCompact(InspectionKind.Equipment,[physical,total with {Selected=true}]).Contains("dps"));
            Equal(false,InspectionLayout.HiddenInCompact(InspectionKind.Equipment,[physical,total with {Row=total.Row with {Actual=150}}]).Contains("dps"));
        });
        Test("Typed results show only reported properties and never substitute item level for gem level", () =>
        {
            var listing=new PricingListing("x","","Herald of Thunder",1,"divine","",81,
                ["Level: 12","Quality: +20%","Gem Sockets: 4"],[],"~price");
            Equal("PRICE,LEVEL,SOCKETS,QUALITY,LISTED",string.Join(",",InspectionLayout.ListingColumns(InspectionKind.Gem)));
            Equal("12,4,20%",string.Join(",",InspectionLayout.ListingDetails(InspectionKind.Gem,listing)));
            Equal("—,3,—",string.Join(",",InspectionLayout.ListingDetails(InspectionKind.Gem,listing with {Properties=[],SocketCount=3})));
            Equal("15",InspectionLayout.ListingDetails(InspectionKind.Currency,listing with {StackSize=15}).Single());
            Equal("—",InspectionLayout.ListingDetails(InspectionKind.Currency,listing).Single());
            Equal(0,InspectionLayout.ListingDetails(InspectionKind.Unique,listing).Count);
            Equal("81",InspectionLayout.ListingDetails(InspectionKind.Equipment,listing).Single());
        });
        Test("Q20 comparison is explicit, uses actual quality, and leaves original stats alone", () =>
        {
            var item=Parse("Item Class: Bows\nRarity: Rare\nExample\nBase\n--------\nQuality: +5%\nPhysical Damage: 42-63\nAttacks per Second: 2");
            var actual=calculator.Calculate(item);
            var estimate=calculator.EstimateAtTwentyQuality(item,actual);
            Equal<decimal?>(120m,QualityComparison.WeaponValue(item,actual,estimate,TradeField.PhysicalDps));
            Equal<decimal?>(105m,actual.Physical);
            Equal<decimal?>(null,QualityComparison.WeaponValue(item,actual,estimate,TradeField.ElementalDps));
            Equal<decimal?>(null,QualityComparison.WeaponValue(item with {States=["Corrupted"]},actual,estimate,TradeField.PhysicalDps));
            var armour=Parse("Item Class: Body Armours\nRarity: Rare\nTest\nBase\n--------\nQuality: +5%\nArmour: 105\nEvasion Rating: 210");
            Equal<decimal?>(120m,QualityComparison.DefenceValue(armour,"ar","105"));
            Equal<decimal?>(240m,QualityComparison.DefenceValue(armour,"ev","210"));
            Equal<decimal?>(null,QualityComparison.DefenceValue(armour,"block","25"));
            Equal<decimal?>(null,QualityComparison.DefenceValue(armour with {Properties=[new ItemProperty("Quality","+20%")]},"ar","105"));
            Equal<decimal?>(null,QualityComparison.DefenceValue(armour with {ItemClass="Rings"},"ar","105"));
            var row=new TradeFilterRow("pdps",TradeField.PhysicalDps,"Physical DPS",120,null,"");
            var q=Query(TradeFilters.Build(new("Example League","available","any",[new(row,true,TradeFilters.SuggestedMinimum(row,90))])));
            Equal(108m,PropertyFilter(q,"equipment_filters","pdps").GetProperty("min").GetDecimal());
            Equal(false,q.GetProperty("filters").TryGetProperty("type_filters",out _));
        });
        Test("currency snapshots are league bound, expire, and do not invent missing rates",()=>{
            var now=new DateTimeOffset(2026,12,17,12,0,0,TimeSpan.Zero);
            string json=JsonSerializer.Serialize(new{league="Example League",observedAtUtc=now,source="Test sample",exaltedPerCurrency=new Dictionary<string,decimal>{{"divine",200m},{"chaos",5m}}});
            var rates=CurrencyRateSnapshot.Parse(json,"Example League",now);
            var listing=new PricingListing("x","","Base",2m,"divine","",null,[],[],"");
            Equal<decimal?>(400m,rates.ConvertToExalted(listing,"Example League",now));
            Equal<decimal?>(null,rates.ConvertToExalted(listing with {Currency="mirror"},"Example League",now));
            Equal<decimal?>(null,rates.ConvertToExalted(listing,"Standard",now));
            Equal<decimal?>(null,rates.ConvertToExalted(listing,"Example League",now.AddHours(25)));
            Throws<InvalidDataException>(()=>CurrencyRateSnapshot.Parse(json,"Standard",now));
            Throws<InvalidDataException>(()=>CurrencyRateSnapshot.Parse(json,"Example League",now.AddHours(25)));
            Throws<InvalidDataException>(()=>CurrencyRateSnapshot.Parse(json.Replace("200","-200"),"Example League",now));
        });
        Test("listing origin and availability use explicit evidence, not negotiable price type",()=>{
            Equal(ListingPriceOrigin.Stash,ListingIndicators.Origin("","~price 2 divine",2,"divine"));
            Equal(ListingPriceOrigin.Individual,ListingIndicators.Origin("~price 2 divine","~price 2 divine",2,"divine"));
            Equal(ListingPriceOrigin.Unknown,ListingIndicators.Origin("","~price 3 divine",2,"divine"));
            Equal(ListingPriceOrigin.Unknown,ListingIndicators.Origin("special note","~price 2 divine",2,"divine"));
            Equal(ListingPriceOrigin.Unknown,ListingIndicators.Origin("","dump",2,"divine"));
            Equal(ListingAvailability.Afk,ListingIndicators.Availability("afk"));
            Equal(ListingAvailability.Offline,ListingIndicators.Availability("offline"));
            Equal(ListingAvailability.Unknown,ListingIndicators.Availability(""));
        });

        Test("Grip of Kulemak uses either explicit Spirit ID with the same bounds and exact name", () =>
        {
            var cat = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory, "data", "trade-stats.en.json"));
            var item = Parse("Item Class: Rings\nRarity: Unique\nGrip of Kulemak\nAbyssal Signet\n--------\nItem Level: 81\n--------\n{ Unique Modifier }\n6(6-10)% increased Spirit");
            var rows = TradeFilters.Rows(item, calculator.Calculate(item), null, TradeMode.Category, catalog: cat);
            var name = new TradeFilterChoice(rows.Single(r => r.Field == TradeField.UniqueName), true, Option:item.Name);
            var spirit = new TradeFilterChoice(rows.Single(r => r.IsStat), true, "6", "9");
            Equal(false, TradeFilters.NeedsTradeId(spirit));
            var group = Query(Link(name, spirit)).GetProperty("stats")[0];
            Equal("count", group.GetProperty("type").GetString());
            Equal(1, group.GetProperty("value").GetProperty("min").GetInt32());
            var filters = group.GetProperty("filters").EnumerateArray().ToArray();
            Equal(2, filters.Length);
            Equal(true, filters.Select(f => f.GetProperty("id").GetString()).ToHashSet()
                .SetEquals(new[] { "explicit.stat_3984865854", "explicit.stat_1416406066" }));
            foreach (var filter in filters)
            {
                Equal(6m, filter.GetProperty("value").GetProperty("min").GetDecimal());
                Equal(9m, filter.GetProperty("value").GetProperty("max").GetDecimal());
            }
            Throws<InvalidDataException>(() => Link(spirit));
            Throws<InvalidDataException>(() => Link(name with { Option = "Other" }, spirit));
            var other = item with { Name = "Other" };
            var otherRow = TradeFilters.Rows(other, calculator.Calculate(other), null, TradeMode.Category, catalog: cat).Single(r => r.IsStat);
            Equal(true, TradeFilters.NeedsTradeId(new TradeFilterChoice(otherRow, true)));
            Equal<string?>(null, CanonicalStatResolver.Resolve(cat, otherRow, other.Modifiers.Single(), other).Id);
        });

        Test("descending reduced roll displays actual and uses signed official trade bound", () =>
        {
            var cat = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory, "data", "trade-stats.en.json"));
            var item = Parse("Item Class: Amulets\nRarity: Rare\nSample\nSample Amulet\n--------\nItem Level: 80\n--------\n{ Implicit Modifier }\n22(30-20)% reduced Slowing Potency of Debuffs on You\n--------\n{ Prefix Modifier \"Marchioness'\" (Tier: 5) }\n+43(43-46) to Spirit");
            var roll = item.Modifiers[0].Lines[0].Rolls.Single();
            Equal(22m, roll.Actual); Equal(20m, roll.Min); Equal(30m, roll.Max); Equal(true, roll.IsWithinRange);
            var rows = TradeFilters.Rows(item, calculator.Calculate(item), null, TradeMode.Exact, catalog: cat);
            var slow = rows.Single(r => r.Key == "mod:0:0");
            var spirit = rows.Single(r => r.Key == "mod:1:0");
            Equal("22% reduced Slowing Potency of Debuffs on You", slow.Label);
            Equal<decimal?>(22m, slow.Actual); Equal("19", TradeFilters.SuggestedMinimum(slow, 90));
            Equal<decimal?>(43m, spirit.Actual); Equal("38", TradeFilters.SuggestedMinimum(spirit, 90));
            var slowId = CanonicalStatResolver.Resolve(cat, slow, item.Modifiers[0], item).Id;
            var spiritId = CanonicalStatResolver.Resolve(cat, spirit, item.Modifiers[1], item).Id;
            Equal("implicit.stat_924253255", slowId);
            Equal("explicit.stat_3981240776", spiritId);
            var filters = Query(Link(new TradeFilterChoice(slow, true, "19", "26", TradeId:slowId!),
                new TradeFilterChoice(spirit, true, "38", TradeId:spiritId!))).GetProperty("stats")[0].GetProperty("filters")
                .EnumerateArray().ToDictionary(f => f.GetProperty("id").GetString()!, f => f.GetProperty("value"));
            Equal(-26m, filters[slowId!].GetProperty("min").GetDecimal());
            Equal(-19m, filters[slowId!].GetProperty("max").GetDecimal());
            Equal(38m, filters[spiritId!].GetProperty("min").GetDecimal());
            var slowOnly = Query(Link(new TradeFilterChoice(slow, true, "19", TradeId:slowId!)))
                .GetProperty("stats")[0].GetProperty("filters")[0].GetProperty("value");
            Equal(false, slowOnly.TryGetProperty("min", out _)); Equal(-19m, slowOnly.GetProperty("max").GetDecimal());
            Equal(spiritId, CanonicalStatResolver.Resolve(cat, spirit, item.Modifiers[1], item with { ItemClass = "Body Armours" }).Id);
            Equal<string?>(null, CanonicalStatResolver.Resolve(cat, spirit, item.Modifiers[1], item with { ItemClass = "Sceptres" }).Id);
            Equal<string?>(null, CanonicalStatResolver.Resolve(cat, spirit, item.Modifiers[1], item with { Rarity = "Unique" }).Id);
            Equal("explicit.stat_3981240776", CanonicalStatResolver.Resolve(cat, spirit, item.Modifiers[1] with { Source = "Fractured" }, item).Id);
            Equal("fractured.stat_3981240776", CanonicalStatResolver.Resolve(cat, spirit, item.Modifiers[1] with { Source = "Fractured" }, item, true).Id);
        });
        Test("descending lower-effect range still checks bounds and never sanitizes malformed rolls", () =>
        {
            var valid = Body("{ Implicit Modifier }\n5(10-1)% less example").Modifiers[0].Lines[0];
            Equal(1m, valid.Rolls.Single().Min); Equal(10m, valid.Rolls.Single().Max);
            Equal("5% less example", TradeFilters.DisplayText(valid));
            var invalid = Body("{ Implicit Modifier }\n35(30-20)% reduced Slowing Potency of Debuffs on You").Modifiers[0].Lines[0];
            Equal(false, invalid.Rolls.Single().IsWithinRange);
            Equal(invalid.Raw, TradeFilters.DisplayText(invalid));
        });
        Test("descending roll grammar covers reduced, less, fewer without accepting invalid ranges", () =>
        {
            foreach (var phrase in new[] {
                "22(30-20)% reduced Slowing Potency of Debuffs on You",
                "22(30-20)% less Damage Taken",
                "4(4-2) fewer enemies to be Surrounded" })
            {
                var line = Body("{ Unique Modifier }\n" + phrase).Modifiers[0].Lines[0];
                Equal(1, line.Rolls.Count);
                Equal(true, line.Rolls[0].Min <= line.Rolls[0].Max);
            }
            Equal(0, Body("{ Unique Modifier }\n22(30-20)% increased Damage").Modifiers[0].Lines[0].Rolls.Count);
        });
        Test("Constricting Command descending fewer-enemies roll maps to signed trade stat", () =>
        {
            var cat = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory, "data", "trade-stats.en.json"));
            var item = Parse("Item Class: Helmets\nRarity: Unique\nConstricting Command\nViper Cap\n--------\nItem Level: 82\n--------\n{ Unique Modifier }\nRequire 4(4-2) fewer enemies to be Surrounded");
            var line = item.Modifiers.Single().Lines.Single();
            Equal(4m, line.Rolls.Single().Actual);
            Equal(2m, line.Rolls.Single().Min);
            Equal(4m, line.Rolls.Single().Max);
            Equal("Require 4 fewer enemies to be Surrounded", TradeFilters.DisplayText(line));
            var row = TradeFilters.Rows(item, calculator.Calculate(item), null, TradeMode.Exact, catalog: cat).Single(r => r.IsStat);
            Equal<decimal?>(4m, row.Actual);
            var resolved = CanonicalStatResolver.Resolve(cat, row, item.Modifiers.Single(), item);
            Equal("explicit.stat_2267564181", resolved.Id);
            Equal(-4m, CanonicalStatResolver.ToCanonicalValue(row, resolved.Id!, 4m));
        });
        Test("positive slowing potency retains positive trade bounds", () =>
        {
            var cat = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory, "data", "trade-stats.en.json"));
            var item = Body("{ Implicit Modifier }\n22(20-30)% increased Slowing Potency of Debuffs on You");
            var row = TradeFilters.Rows(item, calculator.Calculate(item), null, TradeMode.Exact, catalog: cat).Single(r => r.IsStat);
            var id = CanonicalStatResolver.Resolve(cat, row, item.Modifiers[0], item).Id;
            Equal("implicit.stat_924253255", id);
            var value = Query(Link(new TradeFilterChoice(row,true,"19",TradeId:id!))).GetProperty("stats")[0].GetProperty("filters")[0].GetProperty("value");
            Equal(19m, value.GetProperty("min").GetDecimal()); Equal(false, value.TryGetProperty("max",out _));
        });

        Test("block chance base property, aliases, ambiguity, and trade bounds", () =>
        {
            var raw = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "brimstone-tower-vaal-crest-shield.txt"));
            void Check(bool ok, string description) { if (!ok) throw new Exception(description); }
            Dictionary<string,string> Detect(string text)
            {
                if (!parser.TryParse(text, out var item) || item is null)
                    throw new Exception("Fixture parsing failed.");
                return TradeOptions.Detect(item, calculator.Calculate(item));
            }
            foreach (string label in new[] { "Block chance", "Block Chance", "Chance to Block", "BLOCK CHANCE" })
            {
                var values = Detect(raw.Replace("Block chance:", label + ":"));
                Check(values.GetValueOrDefault("block") == "29", label + " => actual 29, not affix 19");
                Check(values.GetValueOrDefault("ar") == "169" && values.GetValueOrDefault("es") == "47", "Other defenses preserved.");
                var field = TradeOptions.RelevantFields(values, "Crest Shields").Single(f => f.Key == "block");
                Check(field.Section == "equipment" && field.Options is null, "Numeric equipment filter available.");
            }
            var missing = Detect(raw.Replace("Block chance: 29% (augmented)", ""));
            Check(!missing.ContainsKey("block"), "An increased block affix alone is not a base stat.");
            var duplicate = Detect(raw.Replace("Block chance: 29% (augmented)", "Block chance: 29% (augmented)\nBlock Chance: 30%"));
            Check(!duplicate.ContainsKey("block"), "Ambiguous base-stat labels fail closed.");
            var link = TradeFilters.Build(new TradeDraft("Example League", "available", "any", [])
            {
                Extra = [new("block", "26.1", "30")]
            });
            using var json = JsonDocument.Parse(link.Json);
            var block = json.RootElement.GetProperty("filters").GetProperty("equipment_filters").GetProperty("filters").GetProperty("block");
            Check(block.GetProperty("min").GetDecimal() == 26.1m && block.GetProperty("max").GetDecimal() == 30m, "Block min/max serialized as equipment filter.");
            Check(json.RootElement.GetProperty("stats").EnumerateArray().All(g => g.GetProperty("filters").GetArrayLength() == 0), "No modifier ID needed.");
        });
    }
}
