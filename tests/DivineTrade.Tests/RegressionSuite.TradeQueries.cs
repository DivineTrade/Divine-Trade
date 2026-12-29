// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void TradeQueries()
    {
        Test("Sol Charm resolves global Critical Hit Chance and builds the exact five selected search filters", () =>
        {
            var item=Parse(Fixture("sol-charm-amulet-crit.txt"));
            Equal("Amulets",item.ItemClass);Equal(7,item.Modifiers.Count);
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),pseudo.Calculate(item),TradeMode.Category,catalog:catalog);
            var crit=rows.Single(r=>r.Key=="mod:6:0");
            var group=item.Modifiers[6];
            Equal("of Unmaking",group.Name);Equal(ModifierKind.Suffix,group.Kind);
            Equal(38m,crit.Actual!.Value);Equal("34",TradeFilters.SuggestedMinimum(crit,90));
            Equal(2,catalog.Candidates(crit.Label,ModifierKind.Suffix).Count);
            Equal("explicit.stat_587431675",CanonicalStatResolver.Resolve(catalog,crit,group,item).Id);
            var options=rows.Where(r=>r.Key is "category" or "rarity")
                .Select(r=>new TradeFilterChoice(r,true,Option:r.Option!));
            string[] keys=["mod:1:0","mod:3:0","mod:6:0","pseudo:ele-res-sum","pseudo:attribute-sum"];
            var choices=keys.Select(k=>
            {
                var row=rows.Single(r=>r.Key==k);
                ModifierGroup? source=row.Field==TradeField.ExactStat?item.Modifiers[int.Parse(k.Split(':')[1])]:null;
                var id=CanonicalStatResolver.Resolve(catalog,row,source,item).Id;
                if(id is null)throw new Exception("Unresolved: "+row.Label);
                return new TradeFilterChoice(row,true,TradeFilters.SuggestedMinimum(row,90),TradeId:id);
            }).ToArray();
            Equal(false,choices.Any(TradeFilters.NeedsTradeId));
            var query=Query(Link(options.Concat(choices).ToArray()));
            Equal("accessory.amulet",PropertyFilter(query,"type_filters","category").GetProperty("option").GetString());
            var filters=query.GetProperty("stats")[0].GetProperty("filters").EnumerateArray()
                .ToDictionary(f=>f.GetProperty("id").GetString()!,f=>f.GetProperty("value").GetProperty("min").GetDecimal());
            Equal(5,filters.Count);
            Equal(23m,filters["explicit.stat_2866361420"]);
            Equal(77m,filters["explicit.stat_3299347043"]);
            Equal(34m,filters["explicit.stat_587431675"]);
            Equal(29m,filters["pseudo.pseudo_total_elemental_resistance"]);
            Equal(43m,filters["pseudo.pseudo_total_attributes"]);
            Equal(false,filters.ContainsKey("explicit.stat_2375316951"));
        });
        Test("local weapon critical suffix resolves for every supported weapon class", () => {
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            foreach(var cls in TradeCategories.ItemClasses.Where(c=>TradeCategories.ForItemClass(c)!.Id.StartsWith("weapon.",StringComparison.Ordinal))) {
                var item=Parse($"Item Class: {cls}\nRarity: Magic\nTest Weapon\n--------\nCritical Hit Chance: 24.00%\nAttacks per Second: 1.75\n--------\nItem Level: 81\n--------\n"+
                    Affix("Suffix","of Unmaking","60(57-66)% increased Critical Hit Chance"));
                var row=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Category).Single(r=>r.Field==TradeField.ExactStat);
                var result=CanonicalStatResolver.Resolve(catalog,row,item.Modifiers[0],item);
                Equal("explicit.stat_2375316951",result.Id);
            }
        });
        Test("global critical suffix collision is scoped to reviewed classes and origin", () =>
        {
            var item=Parse(Fixture("sol-charm-amulet-crit.txt"));
            var row=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Category).Single(r=>r.Key=="mod:6:0");
            var group=item.Modifiers[6];
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            foreach(string cls in new[]{"Amulets","Gloves","Helmets"})
                foreach(string rarity in new[]{"Rare","Magic"})
                {
                    var inspected=item with {ItemClass=cls,Rarity=rarity};
                    Equal("explicit.stat_587431675",CanonicalStatResolver.Resolve(catalog,row,group,inspected).Id);
                    Equal("explicit.stat_587431675",CanonicalStatResolver.Resolve(catalog,row,group with {Source="Fractured"},inspected).Id);
                    Equal("fractured.stat_587431675",CanonicalStatResolver.Resolve(catalog,row,group with {Source="Fractured"},inspected,true).Id);
                }
            foreach(string cls in new[]{"Two Hand Swords","Unknown class","Rings"})
                Equal<string?>(null,CanonicalStatResolver.Resolve(catalog,row,group,item with {ItemClass=cls}).Id);
            Equal<string?>(null,CanonicalStatResolver.Resolve(catalog,row,group,item with {Rarity="Unique"}).Id);
            Equal<string?>(null,CanonicalStatResolver.Resolve(catalog,row,group with {RawHeader=null},item).Id);
            Equal<string?>(null,CanonicalStatResolver.Resolve(catalog,row,group with {Tags=["Attack","Critical"]},item).Id);
            Equal<string?>(null,CanonicalStatResolver.Resolve(catalog,row,group).Id);
            // Reverse the catalog order and check that newly introduced IDs or
            // missing global IDs cannot silently become the selected stat.
            TradeStatCatalog Synthetic(params string[] ids)
            {
                var payload=JsonSerializer.SerializeToUtf8Bytes(new {result=new[]{new {label="Explicit",
                    entries=ids.Select(id=>new {id,text="#% increased Critical Hit Chance"}).ToArray()}}});
                using var stream=new MemoryStream(payload);
                return TradeStatCatalog.Load(stream);
            }
            const string global="explicit.stat_587431675", collision="explicit.stat_2375316951";
            Equal(global,CanonicalStatResolver.Resolve(Synthetic(collision,global),row,group,item).Id);
            Equal<string?>(null,CanonicalStatResolver.Resolve(Synthetic(collision),row,group,item).Id);
            Equal<string?>(null,CanonicalStatResolver.Resolve(Synthetic(collision,global,"explicit.stat_123"),row,group,item).Id);
        });
        Test("Victory Gutter builds comparable explicit search with local attack speed and all selected bounds", () => {
            var item = Parse(Fixture("victory-gutter-weapon-comparison.txt"));
            var catalog = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory, "data", "trade-stats.en.json"));
            var dps = calculator.Calculate(item);
            Equal<decimal?>(420m, dps.Elemental);
            Equal<decimal?>(573m, dps.Total);
            Equal(7, item.Modifiers.Count);
            var rows = TradeFilters.Rows(item, dps, null, TradeMode.Category);
            var category = rows.Single(r => r.Key == "category");
            var elemental = rows.Single(r => r.Key == "edps");
            var melee = rows.Single(r => r.Key == "mod:5:0");
            var speed = rows.Single(r => r.Key == "mod:6:0");
            var meleeGroup = item.Modifiers[5];
            var speedGroup = item.Modifiers[6];
            Equal("Desecrated", meleeGroup.Source);
            Equal("Crafted", speedGroup.Source);
            Equal("D4", ModifierVisual.Label(meleeGroup));
            Equal("C2", ModifierVisual.Label(speedGroup));
            Equal("2", TradeFilters.SuggestedMinimum(melee, 90));
            Equal("22", TradeFilters.SuggestedMinimum(speed, 90));
            foreach (bool exact in new[] {false,true})
            {
                string meleeId = exact ? "desecrated.stat_9187492" : "explicit.stat_9187492";
                string speedId = exact ? "crafted.stat_210067635" : "explicit.stat_210067635";
                var m = CanonicalStatResolver.Resolve(catalog, melee, meleeGroup, item, exact);
                var a = CanonicalStatResolver.Resolve(catalog, speed, speedGroup, item, exact);
                Equal(meleeId, m.Id);
                Equal(speedId, a.Id);
                var query = Query(Link(
                    new(category,true,Option:category.Option!),
                    new(elemental,true,TradeFilters.SuggestedMinimum(elemental,90)),
                    new(melee,true,TradeFilters.SuggestedMinimum(melee,90),TradeId:m.Id!),
                    new(speed,true,TradeFilters.SuggestedMinimum(speed,90),TradeId:a.Id!)));
                Equal("weapon.twosword", PropertyFilter(query,"type_filters","category").GetProperty("option").GetString());
                Equal(378m, PropertyFilter(query,"equipment_filters","edps").GetProperty("min").GetDecimal());
                var filters = query.GetProperty("stats")[0].GetProperty("filters");
                Equal(2, filters.GetArrayLength());
                Equal(meleeId, filters[0].GetProperty("id").GetString());
                Equal(2m, filters[0].GetProperty("value").GetProperty("min").GetDecimal());
                Equal(speedId, filters[1].GetProperty("id").GetString());
                Equal(22m, filters[1].GetProperty("value").GetProperty("min").GetDecimal());
                Equal(false, filters[1].GetProperty("value").TryGetProperty("max",out _));
            }
            // A natural, fractured or desecrated version of the same weapon speed
            // modifier resolves to the same explicit LOCAL effect.
            foreach (string? source in new string?[] { null, "Fractured", "Desecrated", "Master Crafted" })
                Equal("explicit.stat_210067635", CanonicalStatResolver.Resolve(catalog,speed,speedGroup with { Source=source },item).Id);
            var glove = Parse(Fixture("kraken-fingers-crafted-desecrated.txt"));
            Equal("explicit.stat_681332047", CanonicalStatResolver.Resolve(catalog,speed,speedGroup,glove).Id);
            Equal("crafted.stat_681332047", CanonicalStatResolver.Resolve(catalog,speed,speedGroup,glove,true).Id);
            var gloveRows = TradeFilters.Rows(glove, calculator.Calculate(glove), null, TradeMode.Category);
            Equal("explicit.stat_53045048", CanonicalStatResolver.Resolve(catalog,gloveRows.Single(r=>r.Key=="mod:0:0"),glove.Modifiers[0],glove).Id);
            Equal("explicit.stat_124859000", CanonicalStatResolver.Resolve(catalog,gloveRows.Single(r=>r.Key=="mod:1:0"),glove.Modifiers[1],glove).Id);
            var rune = speedGroup with { Kind=ModifierKind.Rune, Source="Rune" };
            Equal("rune.stat_681332047", CanonicalStatResolver.Resolve(catalog,speed,rune,glove).Id);
            // Duplicate selected contributions with the same known additive effect
            // must not become two independent filters after origin normalization.
            var other = speed with { Key="mod:7:0",Actual=10m };
            var merged = Query(Link(new(speed,true,"22",TradeId:"explicit.stat_210067635"),
                new(other,true,"9",TradeId:"explicit.stat_210067635"))).GetProperty("stats")[0].GetProperty("filters");
            Equal(1, merged.GetArrayLength());
            Equal(31m, merged[0].GetProperty("value").GetProperty("min").GetDecimal());
        });
        Test("comparable origin matching requires the same official stat identifier and template", () => {
            using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
                {"result":[{"label":"Explicit","entries":[
                    {"id":"explicit.stat_1","text":"#% increased Attack Speed"},
                    {"id":"explicit.stat_2","text":"#% increased Cast Speed"}]},
                    {"label":"Crafted","entries":[
                    {"id":"crafted.stat_2","text":"#% increased Attack Speed"}]}]}
                """));
            var catalog = TradeStatCatalog.Load(stream);
            var item = Parse(Fixture("victory-gutter-weapon-comparison.txt"));
            var group = item.Modifiers[6];
            var row = new TradeFilterRow("mod:6:0",TradeField.ExactStat,"25% increased Attack Speed",25,null,"");
            var resolution = CanonicalStatResolver.Resolve(catalog,row,group);
            Equal("crafted.stat_2",resolution.Id);
            Equal(true,resolution.Status.Contains("no equivalent explicit stat"));
        });
        Test("pinned inspector centers in game client on negative monitor", () =>
            Equal((-1250,340),PresenceLayout.Center(new(-1920,0,0,1080),580,400)));
        Test("changing the panel height keeps the center fixed", () =>
            Equal((450,150),PresenceLayout.Center(new(100,50,1300,850),500,600)));
        foreach(var f in TradeOptions.Fields)
        {
            Test("site field "+f.Section+" / "+f.Key, () => {
                var v=f.Key=="account" ? new SiteValue(f.Key,Option:"Example") :
                    f.Options!=null ? new SiteValue(f.Key,Option:f.Options[0]) : new SiteValue(f.Key,"2","4");
                var node=PropertyFilter(Query(ExtraLink(v)),f.Section+"_filters",f.Key);
                if(f.Key=="account") Equal("Example",node.GetProperty("input").GetString());
                else if(f.Options!=null) Equal(f.Options[0],node.GetProperty("option").GetString());
                else { Equal(2m,node.GetProperty("min").GetDecimal()); Equal(4m,node.GetProperty("max").GetDecimal()); }
            });
        }
        Test("gold, listing and price ranges combine",()=>{
            var q=Query(ExtraLink(new("fee","","100"),new("indexed",Option:"3days"),new("price","1,5","3","divine")));
            var price=PropertyFilter(q,"trade_filters","price");
            Equal("divine",price.GetProperty("option").GetString());
            Equal(1.5m,price.GetProperty("min").GetDecimal());
            Equal(100m,PropertyFilter(q,"trade_filters","fee").GetProperty("max").GetDecimal());
        });
        Test("website rejects invalid, duplicated or unsafe fields",()=>{
            foreach(var v in new SiteValue[]{new("lvl","2.1"),new("ar","5","3"),new("price",Option:"???"),
                new("int","-1"),new("unknown","1"),new("price"),new("account",Option:"bad\nname"),
                new("crafted",Option:"true"),new("indexed",Option:"auto")})
                Throws<InvalidDataException>(()=>ExtraLink(v));
            Throws<InvalidDataException>(()=>ExtraLink(new("ar","1"),new("ar","2")));
        });
        Test("browser reference only takes a single unknown field and checks league",()=>{
            foreach(var f in TradeOptions.TemplateFields)
            {
                var v=f.Options==null ? new SiteValue(f.Key,"1") : new SiteValue(f.Key,Option:"true");
                var link=TradeFilters.Build(new TradeDraft("Example League","online","any",[])
                    { Extra=[v],TemplateKeys=new Dictionary<string,string>{{f.Key,"example_field"}} });
                Equal("example_field",TradeFilters.ReadTemplateKey(link.Url,f,"Example League"));
                Throws<InvalidDataException>(()=>TradeFilters.ReadTemplateKey(link.Url,f,"Other League"));
                Throws<InvalidDataException>(()=>TradeFilters.ReadTemplateKey(ExtraLink(new SiteValue("ar","2")).Url,f,"Example League"));
            }
        });
        Test("equipment prefill reads actual defence, quality and requirements",()=>{
            var i=Parse(Fixture("armour.txt")); var v=TradeOptions.Detect(i,calculator.Calculate(i));
            Equal("900",v["ar"]); Equal("125",v["es"]); Equal("20",v["quality"]);
            Equal("60",v["lvl"]); Equal("90",v["str"]); Equal("40",v["int"]);
        });
        Test("weapon prefill handles socket count and percent",()=>{
            var i=Parse(Fixture("kraken-fang.txt")); var v=TradeOptions.Detect(i,calculator.Calculate(i));
            Equal("2",v["rune_sockets"]); Equal("8.00",v["crit"]); Equal("188",v["str"]);
        });
        Test("different dual critical values stay unset",()=>{
            var i=Parse(Fixture("kraken-fang.txt")) with {Properties=[new ItemProperty("Critical Hit Chance","9%, 12%")]};
            Equal(false,TradeOptions.Detect(i,calculator.Calculate(i)).ContainsKey("crit"));
        });
        Test("requirements do not replace item level",()=>{
            var item=Parse(Fixture("armour.txt")); var d=calculator.Calculate(item);
            var ilvl=TradeFilters.Rows(item,d,null,TradeMode.Category).Single(r=>r.Field==TradeField.ItemLevel);
            var q=Query(TradeFilters.Build(new TradeDraft("Example League","any","any",[new(ilvl,true,"78")]){Extra=[new("lvl","","60")]}));
            Equal(78,PropertyFilter(q,"type_filters","ilvl").GetProperty("min").GetInt32());
            Equal(60,PropertyFilter(q,"req_filters","lvl").GetProperty("max").GetInt32());
        });
        Test("header item level is optional, uses the full actual minimum, and allows edits", () =>
        {
            var item = tradeItem with { Properties = tradeItem.Properties.Where(p => p.Label != "Item Level")
                .Append(new ItemProperty("Item Level", "79")).ToArray() };
            var rows = TradeFilters.Rows(item, tradeDps, null, TradeMode.Category);
            var level = rows.Single(r => r.Field == TradeField.ItemLevel);
            Equal(false, level.DefaultSelected);
            Equal("79", TradeFilters.SuggestedMinimum(level, 90));
            var choice = new TradeFilterChoice(level, false, TradeFilters.SuggestedMinimum(level, 90));
            Throws<InvalidDataException>(()=>Link(choice)); // No active search criteria.
            var initial = PropertyFilter(Query(Link(choice with { Selected = true })), "type_filters", "ilvl");
            Equal(79, initial.GetProperty("min").GetInt32());
            Equal(false, initial.TryGetProperty("max", out _));
            var edited = choice with { Selected = true, Minimum = "72" };
            var bounds = PropertyFilter(Query(Link(edited)), "type_filters", "ilvl");
            Equal(72, bounds.GetProperty("min").GetInt32());
            Equal(false, bounds.TryGetProperty("max", out _));
            Throws<InvalidDataException>(()=>Link(edited with { Selected = false }));
            Throws<InvalidDataException>(() => Link(edited with { Minimum = "" }));
            Throws<InvalidDataException>(() => Link(edited with { Minimum = "72.5" }));
            // Missing or ambiguous clipboard levels must not produce an editable filter.
            var without = item.Properties.Where(p => p.Label != "Item Level").ToArray();
            Equal(false, TradeFilters.Rows(item with { Properties = without }, tradeDps, null, TradeMode.Category)
                .Any(r => r.Field == TradeField.ItemLevel));
            Equal(false, TradeFilters.Rows(item with { Properties = item.Properties.Append(new ItemProperty("Item Level", "80")).ToArray() },
                tradeDps, null, TradeMode.Category).Any(r => r.Field == TradeField.ItemLevel));
        });
        Test("category offers optional pseudo and original stats", () => {Equal(true,FilterRows(TradeMode.Pseudo).Any(r=>r.Field==TradeField.PseudoStat)); Equal(true,FilterRows(TradeMode.Pseudo).Any(r=>r.Field==TradeField.ExactStat)); Equal(false,FilterRows(TradeMode.Exact).Any(r=>r.Field==TradeField.PseudoStat)); var rows=FilterRows(TradeMode.Category);
            Equal(true,rows.Any(r=>r.Field==TradeField.PseudoStat));
            Equal(true,rows.Any(r=>r.Field==TradeField.ExactStat));
            Equal(false,rows.Any(r=>r.IsStat && r.DefaultSelected));});
        Test("trade rare identity uses base not random name", () => {var q=Query(Link(Pick("base"),Pick("rarity"))); Equal("Example Bow",q.GetProperty("type").GetString()); Equal(false,q.TryGetProperty("name",out _)); Equal("rare",PropertyFilter(q,"type_filters","rarity").GetProperty("option").GetString());});
        Test("trade unique gets separate removable unique name", () => {var unique=tradeItem with {Rarity="Unique",Name="Example Unique"}; var rows=TradeFilters.Rows(unique,tradeDps,tradePseudo,TradeMode.Category); var name=rows.Single(r=>r.Field==TradeField.UniqueName); Equal(true,name.DefaultSelected); Equal("Example Unique",Query(Link(new TradeFilterChoice(name,true,Option:name.Option!))).GetProperty("name").GetString());});
        Test("trade magic base not selected without user review", () => {var rows=TradeFilters.Rows(tradeItem with {Rarity="Magic",ItemClass="Unknown class"},tradeDps,null,TradeMode.Category); Equal(false,rows.Single(r=>r.Field==TradeField.BaseType).DefaultSelected);});
        Test("trade property ranges serialize with correct groups", () => {var q=Query(Link(Pick("ilvl","80"),Pick("pdps","216.5","250"),Pick("aps","1,35"))); Equal(80m,PropertyFilter(q,"type_filters","ilvl").GetProperty("min").GetDecimal()); Equal(216.5m,PropertyFilter(q,"equipment_filters","pdps").GetProperty("min").GetDecimal()); Equal(250m,PropertyFilter(q,"equipment_filters","pdps").GetProperty("max").GetDecimal()); Equal(1.35m,PropertyFilter(q,"equipment_filters","aps").GetProperty("min").GetDecimal());});
        Test("trade presets keep small stats exact and do not guess negative lower bounds", () => {var row=FilterRow("mod:0:0"); Equal(80m,row.Actual!.Value); Equal("72",TradeFilters.SuggestedMinimum(row,90)); Equal("2",TradeFilters.SuggestedMinimum(row with {Actual=2m},70)); Equal("",TradeFilters.SuggestedMinimum(row with {Actual=-10m},90)); Equal("80",TradeFilters.SuggestedMinimum(FilterRow("ilvl"),70));});
        Test("trade excludes unchecked rows including invalid input", () => {var q=Query(Link(Pick("base"),Pick("mod:0:0","invalid") with {Selected=false})); Equal(0,q.GetProperty("stats")[0].GetProperty("filters").GetArrayLength()); Equal(false,q.TryGetProperty("filters",out _));});
        Test("trade range validation refuses min above max and malformed numbers", () => {Throws<InvalidDataException>(()=>Link(Pick("pdps","300","200"))); Throws<InvalidDataException>(()=>Link(Pick("pdps","1,234.5"))); Throws<InvalidDataException>(()=>Link(Pick("pdps","NaN"))); Throws<InvalidDataException>(()=>Link(Pick("pdps","-1"))); Throws<InvalidDataException>(()=>Link(Pick("ilvl","80.5")));});
        Test("trade presence filter omits numeric value", () => {var q=Query(Link(Pick("mod:0:0",id:"explicit.stat_123"))); var filter=q.GetProperty("stats")[0].GetProperty("filters")[0]; Equal("explicit.stat_123",filter.GetProperty("id").GetString()); Equal(false,filter.TryGetProperty("value",out _));});
        Test("trade stat requires manually supplied native id and correct family", () => {Throws<InvalidDataException>(()=>Link(Pick("mod:0:0","72"))); Throws<InvalidDataException>(()=>Link(Pick("mod:0:0","72",id:"internal_stat_123"))); Throws<InvalidDataException>(()=>Link(Pick("mod:0:0","72",id:"pseudo.pseudo_example"))); Throws<InvalidDataException>(()=>Link(Pick("pseudo:ele-res-sum","50",id:"explicit.stat_123")));});
        Test("trade native pseudo filter serializes only when explicitly selected and mapped", () => {var q=Query(Link(Pick("pseudo:ele-res-sum","50",id:"pseudo.pseudo_example"))); var filter=q.GetProperty("stats")[0].GetProperty("filters")[0]; Equal("pseudo.pseudo_example",filter.GetProperty("id").GetString()); Equal(50m,filter.GetProperty("value").GetProperty("min").GetDecimal());});
        Test("trade duplicate trade ids never silently sum or duplicate", () => {Throws<InvalidDataException>(()=>Link(Pick("mod:0:0","72",id:"explicit.stat_123"),Pick("mod:1:0","36",id:"explicit.stat_123")));});
    }
}
