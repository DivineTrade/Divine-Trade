// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void CommunityBaseAndRarity()
    {
        Test("offline community base catalog has exact classes and all built-in important bases", () =>
        {
            var catalog=CommunityBaseCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","community-bases.en.json"));
            Equal(true,catalog.Bases("Helmets").Contains("Fierce Greathelm"));
            Equal(true,catalog.Bases("Daggers").Contains("Plate Piercer"));
            Equal(true,catalog.Bases("Body Armours").Contains("Vile Robe"));
            Equal(false,catalog.Bases("Gloves").Contains("Plate Piercer"));
            Equal(true,catalog.Bases().Count>1500);
        });
        Test("rarity pseudo aggregates unconditional mods and builds only known official IDs", () =>
        {
            var item=Parse(Fixture("rarity-pseudo-ring.txt"));
            var result=pseudo.Calculate(item);
            var rarity=Row(result,"item-rarity");
            Equal(45m,rarity.Value);Equal(2,rarity.Contributions.Count);
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var row=TradeFilters.Rows(item,calculator.Calculate(item),result,TradeMode.Category,catalog:catalog).Single(r=>r.Key=="pseudo:item-rarity");
            Equal(true,TradeFilters.HasRarityAggregate(row));
            var choice=new TradeFilterChoice(row,true,"40","60");
            Equal(false,TradeFilters.NeedsTradeId(choice));
            var group=Query(Link(choice)).GetProperty("stats")[0];
            Equal("weight",group.GetProperty("type").GetString());
            Equal(40m,group.GetProperty("value").GetProperty("min").GetDecimal());
            Equal(60m,group.GetProperty("value").GetProperty("max").GetDecimal());
            Equal("explicit.stat_3917489142,implicit.stat_3917489142",string.Join(",",group.GetProperty("filters").EnumerateArray().Select(e=>e.GetProperty("id").GetString())));
            Equal(true,TradeFilters.NeedsTradeId(choice with { Row=row with { AggregateTradeIds=[] } }));
        });
        Test("Single-source rarity prefers the original modifier and builds a simple Boots query", () =>
        {
            var item=Parse(Fixture("rarity-single-boots.txt"));
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),pseudo.Calculate(item),TradeMode.Category,catalog:catalog);
            var sum=rows.Single(r=>r.Key=="pseudo:item-rarity");
            var raw=rows.Single(r=>r.Key=="mod:2:0");
            var speed=rows.Single(r=>r.Key=="mod:1:0");
            Equal<decimal?>(18m, raw.Actual);
            Equal("Item rarity sum",sum.Label);
            Equal(true,TradeFilters.HasRarityAggregate(sum));
            var original=new InspectionRow(raw,item.Modifiers[2],false,false);
            var aggregate=new InspectionRow(sum,null,false,false);
            var hidden=InspectionLayout.HiddenInCompact(InspectionKind.Equipment,[original,aggregate]);
            Equal(true,hidden.Contains(sum.Key));
            Equal(false,hidden.Contains(raw.Key));
            // Keep an unavailable original from displacing the only searchable sum.
            Equal(false,InspectionLayout.HiddenInCompact(InspectionKind.Equipment,[original with {Searchable=false},aggregate]).Contains(sum.Key));
            // Never hide a deliberately selected or highlighted sum.
            Equal(false,InspectionLayout.HiddenInCompact(InspectionKind.Equipment,[original,aggregate with {Selected=true}]).Contains(sum.Key));
            Equal(false,InspectionLayout.HiddenInCompact(InspectionKind.Equipment,[original,aggregate with {Highlighted=true}]).Contains(sum.Key));
            Equal(false,InspectionLayout.HiddenInCompact(InspectionKind.Equipment,[original,aggregate with {Row=sum with {SourceKeys=["mod:2:0","mod:4:0"]}}]).Contains(sum.Key));
            var rarityId=CanonicalStatResolver.Resolve(catalog,raw,item.Modifiers[2],item).Id;
            var speedId=CanonicalStatResolver.Resolve(catalog,speed,item.Modifiers[1],item).Id;
            Equal("explicit.stat_3917489142",rarityId);
            Equal("explicit.stat_2250533757",speedId);
            var choices=rows.Where(r=>r.Field is TradeField.Category or TradeField.Rarity)
                .Select(r=>new TradeFilterChoice(r,true,Option:r.Option!)).Concat([
                new TradeFilterChoice(raw,true,"16",TradeId:rarityId!),
                new TradeFilterChoice(speed,true,"27",TradeId:speedId!),
                new TradeFilterChoice(sum,false,"16")]).ToArray();
            var link=TradeFilters.Build(new("Example League","available","any",choices){Extra=[new SiteValue("es","114")]});
            var query=Query(link);
            Equal("armour.boots",PropertyFilter(query,"type_filters","category").GetProperty("option").GetString());
            Equal("rare",PropertyFilter(query,"type_filters","rarity").GetProperty("option").GetString());
            Equal(114m,PropertyFilter(query,"equipment_filters","es").GetProperty("min").GetDecimal());
            var groups=query.GetProperty("stats");
            Equal(1,groups.GetArrayLength());
            Equal("and",groups[0].GetProperty("type").GetString());
            var filters=groups[0].GetProperty("filters").EnumerateArray().ToDictionary(f=>f.GetProperty("id").GetString()!,f=>f.GetProperty("value").GetProperty("min").GetDecimal());
            Equal(2,filters.Count);Equal(16m,filters[rarityId!]);Equal(27m,filters[speedId!]);
            // The All filters sum still means the complete explicit + implicit total.
            var selectedSum=new TradeFilterChoice(sum,true,"16");
            Equal("weight",Query(Link(selectedSum)).GetProperty("stats")[0].GetProperty("type").GetString());
            Throws<InvalidDataException>(()=>Link(selectedSum,new TradeFilterChoice(raw,true,"16",TradeId:rarityId!)));
        });
        Test("Selected additive rarity lines are one explicit stat, not two identical IDs", () =>
        {
            var row=new TradeFilterRow("mod:0:0",TradeField.ExactStat,"18% increased Rarity of Items found",18,null,"");
            var other=row with {Key="mod:1:0",Actual=12,Label="12% increased Rarity of Items found"};
            var query=Query(Link(new(row,true,"16",TradeId:"explicit.stat_3917489142"),
                new(other,true,"10",TradeId:"explicit.stat_3917489142")));
            var filters=query.GetProperty("stats")[0].GetProperty("filters");
            Equal(1,filters.GetArrayLength());
            Equal(26m,filters[0].GetProperty("value").GetProperty("min").GetDecimal());
        });
        Test("rule hit selects all confirmed affix lines, exact magic base and rule minimum, once only", () =>
        {
            var item=Parse(Fixture("community-dagger-plate-piercer.txt"));
            var hits=ParseRules(CommunityPackText()).Evaluate(item);
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Category,catalog:catalog).ToList();
            rows.Add(new("base",TradeField.BaseType,"Base",null,item.BaseType,""));
            var choices=rows.Select(r=>new TradeFilterChoice(r,r.DefaultSelected,Option:r.Option??"",
                TradeId:r.Field==TradeField.ExactStat?CanonicalStatResolver.Resolve(catalog,r,item.Modifiers[int.Parse(r.Key.Split(':')[1])],item).Id??"":"")).ToArray();
            var applied=CommunitySearchSelection.Apply(choices,hits,90);
            Equal(4,applied.Count(c=>c.Selected&&c.Row.IsStat));
            Equal("Plate Piercer",applied.Single(c=>c.Row.Field==TradeField.BaseType).Option);
            Equal("20",applied.Single(c=>c.Row.Key=="mod:2:0").Minimum);
            Equal(true,CommunitySearchSelection.RequiresUncorrupted(hits));
            var draft=new TradeDraft("Example League","available","false",applied);
            var link=TradeFilters.Build(draft);
            Equal("Plate Piercer",Query(link).GetProperty("type").GetString());
            var gate=new CommunityInspectionSearch();
            Equal(true,gate.TrySchedule(hits,draft,true));Equal(true,gate.TryConsume(draft,true));
            Equal(false,gate.TrySchedule(hits,draft,true));Equal(false,gate.TryConsume(draft,true));
            var changed=new CommunityInspectionSearch();Equal(true,changed.TrySchedule(hits,draft,true));
            Equal(false,changed.TryConsume(draft with { Corrupted="any" },true));
            var cancelled=new CommunityInspectionSearch();Equal(true,cancelled.TrySchedule(hits,draft,true));cancelled.Cancel();
            Equal(false,cancelled.TryConsume(draft,true));
            Equal(false,new CommunityInspectionSearch().TrySchedule(hits,draft,false));
            var blocked=draft with { Choices=applied.Select(c=>c.Row.Key=="mod:2:0"?c with { TradeId="" }:c).ToArray() };
            Equal(false,new CommunityInspectionSearch().TrySchedule(hits,blocked,true));
        });
        Test("community item-level bounds translate into draft without selecting unrelated mods", () =>
        {
            var item=Parse(Fixture("community-dagger-plate-piercer.txt"));
            var hits=ParseRules(PersonalCommunityPack("""{"all":[{"itemLevel":{"min":75,"max":83}},{"tradeStat":{"id":"explicit.stat_210067635","min":20}}]}""")).Evaluate(item);
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Category);
            var result=CommunitySearchSelection.Apply(rows.Select(r=>new TradeFilterChoice(r,r.DefaultSelected,Option:r.Option??"")).ToArray(),hits,90);
            var level=result.Single(c=>c.Row.Field==TradeField.ItemLevel);Equal(true,level.Selected);Equal("75",level.Minimum);Equal("83",level.Maximum);
            Equal(1,result.Count(c=>c.Selected&&c.Row.IsStat));
        });
    }
}
