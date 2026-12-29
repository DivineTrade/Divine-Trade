// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void Endgame()
    {
        Test("EE2-inspired: canonical magic base strips only exact advanced names and validates catalog", () =>
        {
            var bases=CommunityBaseCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","community-bases.en.json"));
            var p=new ItemParser(schema,bases);
            const string text="Item Class: Daggers\nRarity: Magic\nConqueror's Plate Piercer of Fame\n--------\n{ Prefix Modifier \"Conqueror's\" (Tier: 3) }\n61% increased Physical Damage\n+141 to Accuracy Rating\n{ Suffix Modifier \"of Fame\" (Tier: 3) }\n21% increased Attack Speed";
            Equal(true,p.TryParse(text,out var i));
            Equal("Plate Piercer",i!.CanonicalBaseType);
            Equal(true,p.TryParse(text.Replace("Plate Piercer","Exceptional Plate Piercer"),out var exceptional));
            Equal(true,BaseItemSearch.IsExceptional(exceptional!));
            Equal("Plate Piercer",BaseItemSearch.ExactBase(exceptional!));
            Equal(true,p.TryParse(text.Replace("Plate Piercer","Exceptional Unknown Future Base"),out var missing));
            Equal<string?>(null,BaseItemSearch.ExactBase(missing!));
            Equal("Conqueror's Plate Piercer of Fame",i.BaseType);
            Equal("Plate Piercer",TradeFilters.Rows(i,calculator.Calculate(i),null,TradeMode.Exact).Single(r=>r.Key=="base").Option);
            Equal(true,p.TryParse(text.Replace("Item Class: Daggers\n",""),out var recovered));
            Equal("Daggers",recovered!.ItemClass);
            Equal(true,p.TryParse(text.Replace("Plate Piercer","Unknown Future Base"),out var unknown));
            Equal<string?>(null, unknown!.CanonicalBaseType);
            Equal(false,p.TryParse("Rarity: Normal\nUnknown Future Base",out _));
        });
        Test("EE2-inspired: only exact stock skill reminders excluded, other skill effects retained", () =>
        {
            var i=Body("{ Prefix Modifier }\nGrants Skill: Spear Throw\nGrants Skill: Level 17 Shadow Illusion\nCannot be Frozen");
            Equal(2,i.Modifiers.Single().Lines.Count);
            Equal("Grants Skill: Level 17 Shadow Illusion",i.Modifiers[0].Lines[0].Raw);
        });
        Test("EE2-inspired: basic clipboard defaults to explicit trade candidates but unknown advanced header does not", () =>
        {
            var cat=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var i=Body("+42 to maximum Life\n--------\n{ Future Modifier }\n+42 to maximum Life");
            var rows=TradeFilters.Rows(i,calculator.Calculate(i),null,TradeMode.Exact,catalog:cat).Where(r=>r.IsStat).ToArray();
            Equal("explicit.stat_3299347043",CanonicalStatResolver.Resolve(cat,rows[0],i.Modifiers[0],i).Id);
            Equal<string?>(null,CanonicalStatResolver.Resolve(cat,rows[1],i.Modifiers[1],i).Id);
        });

        Test("EE2-inspired: every shipped official template can recover its own ID", () =>
        {
            string path=Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json");
            var cat=TradeStatCatalog.Load(path);
            using var doc=JsonDocument.Parse(File.ReadAllText(path));
            foreach(var group in doc.RootElement.GetProperty("result").EnumerateArray())
            foreach(var entry in group.GetProperty("entries").EnumerateArray())
            {
                string text=entry.GetProperty("text").GetString()!;
                string id=entry.GetProperty("id").GetString()!;
                if (!cat.Candidates(text).Any(s=>s.Id==id)) throw new Exception("Template lost: "+id+" · "+text);
            }
        });
        Test("Gem inspection: exact identity, real sockets and quality, optional level", () =>
        {
            var item=Parse("Item Class: Skill Gems\nRarity: Gem\nHerald of Thunder\n--------\nLevel: 12\nQuality: +20% (augmented)\nSockets: S S S S\n--------\nAttack Damage: 163%\n--------\nSkills can be managed in the Skills Panel.");
            Equal(InspectionKind.Gem,InspectionLayout.Kind(item));
            Equal("Herald of Thunder",InspectionLayout.Title(item));
            var detected=TradeOptions.Detect(item,calculator.Calculate(item));
            Equal("12",detected["gem_level"]); Equal("20",detected["quality"]); Equal("4",detected["gem_sockets"]);
            Equal(false,detected.ContainsKey("rune_sockets"));
            var extra=InspectionLayout.DefaultGemFilters(detected);
            Equal(2,extra.Count);
            var draft=TypedDraft(item,extra);
            Equal(TradeField.BaseType,draft.Choices.Single().Row.Field);
            Equal(true,draft.Choices.Single().Selected);
            var q=Query(TradeFilters.Build(draft));
            Equal("Herald of Thunder",q.GetProperty("type").GetString());
            Equal(4,PropertyFilter(q,"misc_filters","gem_sockets").GetProperty("min").GetInt32());
            Equal(20,PropertyFilter(q,"type_filters","quality").GetProperty("min").GetInt32());
            Equal(false,q.GetProperty("filters").GetProperty("misc_filters").GetProperty("filters").TryGetProperty("gem_level",out _));
            Equal(0,q.GetProperty("stats")[0].GetProperty("filters").GetArrayLength());
            Equal(false,UniqueInspectionSearch.IsEligible(item));
            var numeric=item with {Properties=[new ItemProperty("Sockets","4")]};
            Equal("4",TradeOptions.Detect(numeric,calculator.Calculate(numeric))["gem_sockets"]);
            var conflict=item with {Properties=[new ItemProperty("Sockets","S S S"),new ItemProperty("Gem Sockets","4")]};
            Equal(false,TradeOptions.Detect(conflict,calculator.Calculate(conflict)).ContainsKey("gem_sockets"));
            Equal(0,InspectionLayout.DefaultGemFilters(new Dictionary<string,string>()).Count);
            Equal(InspectionKind.Gem,InspectionLayout.Kind(item with {Rarity="Normal",ItemClass="Support Gems"}));
        });
        Test("Currency inspection: exact type and informational stack, not a mod or rarity constraint", () =>
        {
            var item=Parse("Item Class: Stackable Currency\nRarity: Currency\nGemcutter's Prism\n--------\nStack Size: 15/20\n--------\nImproves the quality of a skill gem.\n--------\nRight click this item to use it.");
            Equal(InspectionKind.Currency,InspectionLayout.Kind(item));
            Equal("Gemcutter's Prism",InspectionLayout.Title(item));
            Equal("15",TradeOptions.Detect(item,calculator.Calculate(item))["stack_size"]);
            var draft=TypedDraft(item);
            Equal(TradeField.BaseType,draft.Choices.Single().Row.Field);
            var q=Query(TradeFilters.Build(draft));
            Equal("Gemcutter's Prism",q.GetProperty("type").GetString());
            Equal(false,q.TryGetProperty("filters",out _));
            Equal(false,UniqueInspectionSearch.IsEligible(item));
        });
        Test("Tablet uses are discrete and map device instructions are not modifiers", () =>
        {
            var cat=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            foreach (var (line, expected) in new[]{("5 uses remaining",5),("10 uses remaining",10),("1 use remaining",1),("12 uses remaining",12),("0 uses remaining",0)})
            {
                var item=Parse($$"""
                    Item Class: Tablet
                    Rarity: Rare
                    Voidtouched Apex
                    Irradiated Tablet
                    --------
                    Item Level: 80
                    --------
                    { Implicit Modifier }
                    Adds Irradiated to a Map
                    {{line}}
                    --------
                    { Prefix Modifier "Collector's" (Tier: 1) }
                    10(8-12)% increased Rarity of Items found in Map
                    { Prefix Modifier "Abounding" (Tier: 1) }
                    Map has 16(15-20)% increased Monster Rarity
                    { Suffix Modifier "of the Cartographer" (Tier: 1) }
                    38(30-40)% increased Quantity of Waystones found in Map
                    { Suffix Modifier "of the Devoted" (Tier: 1) }
                    Map contains an additional Shrine
                    --------
                    Can be used in a personal Map Device to add modifiers to a Map.
                    """);
                Equal(5,item.Modifiers.SelectMany(g=>g.Lines).Count());
                var rows=TradeFilters.Rows(item,calculator.Calculate(item),null,TradeMode.Category,catalog:cat);
                var uses=rows.Single(r=>r.IsStat && r.DefaultSelected);
                Equal(expected.ToString(),TradeFilters.SuggestedMinimum(uses,80));
                var id=CanonicalStatResolver.Resolve(cat,uses,null,item).Id;
                Equal("pseudo.pseudo_number_of_uses_remaining",id);
                var q=Query(TradeFilters.Build(new("Example League","available","any",rows.Select(r=>new TradeFilterChoice(r,r.DefaultSelected,
                    TradeFilters.SuggestedMinimum(r,90),Option:r.Option??"",TradeId:r==uses?id!:"")).ToArray())));
                var bounds=q.GetProperty("stats")[0].GetProperty("filters")[0].GetProperty("value");
                Equal(expected,bounds.GetProperty("min").GetInt32());
                Equal(false,bounds.TryGetProperty("max",out _));
            }
        });
        Test("Endgame tablet keeps exact magic base, rarity, and selectable official mods", () =>
        {
            var cat=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            var bases=CommunityBaseCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","community-bases.en.json"));
            var reader=new ItemParser(schema,bases);
            Equal(true,reader.TryParse("Item Class: Tablet\nRarity: Magic\nBountiful Breach Tablet\n--------\nItem Level: 81\n--------\n{ Prefix Modifier \"Bountiful\" (Tier: 1) }\n30(25-35)% increased Quantity of Breach Splinters dropped by Breach Monsters in Map\n--------\nCan be used in a personal Map Device.",out var parsed));
            var item=parsed!;
            Equal(InspectionKind.Endgame,InspectionLayout.Kind(item));
            Equal("Breach Tablet",item.CanonicalBaseType);
            Equal<string?>(null,BaseItemSearch.ExactBase(item));
            var rows=TradeFilters.Rows(item,calculator.Calculate(item),pseudo.Calculate(item),TradeMode.Category,catalog:cat);
            var mod=rows.Single(r=>r.Label.Contains("Breach Splinters"));
            Equal(false,mod.DefaultSelected);
            var id=CanonicalStatResolver.Resolve(cat,mod,item.Modifiers[0],item).Id;
            Equal("explicit.stat_624534143",id);
            Equal(false,rows.Any(r=>r.Key=="pseudo:tablet-uses"));
            var selected=rows.Select(r=>new TradeFilterChoice(r,r.DefaultSelected,TradeFilters.SuggestedMinimum(r,90),Option:r.Option??"")).ToList();
            var q=Query(TradeFilters.Build(new("Example League","available","any",selected)));
            Equal("Breach Tablet",q.GetProperty("type").GetString());
            Equal("magic",PropertyFilter(q,"type_filters","rarity").GetProperty("option").GetString());

            var draft=new TradeDraft("Example League","available","any",selected);
            var gate=new EndgameInspectionSearch();
            Equal(true,gate.TrySchedule(item,draft,true));
            var modified=draft with { Choices=selected.Select(c=>c.Row.Key==mod.Key?c with {Selected=true,Minimum="27",TradeId=id!}:c).ToArray() };
            Equal(false,gate.TryConsume(modified,true));
            q=Query(TradeFilters.Build(modified));
            var splinter=q.GetProperty("stats")[0].GetProperty("filters").EnumerateArray().Single(f=>f.GetProperty("id").GetString()=="explicit.stat_624534143");
            Equal(27m,splinter.GetProperty("value").GetProperty("min").GetDecimal());
            Equal("PrecursorTablets",EconomyTargets.For(item)?.Category);
        });
        Test("PoE 1.0 waystone tier in header is an exact range, revives and pack size remain editable", () =>
        {
            var item=Parse("Item Class: Waystones\nRarity: Rare\nAbandoned Bearings\nWaystone (Tier 15)\n--------\nMonster Level: 79\nRevives Available: 0 (augmented)\nItem Rarity: +37% (augmented)\nPack Size: +9% (augmented)\nMonster Rarity: +23% (augmented)\nMonster Effectiveness: +44% (augmented)\nWaystone Drop Chance: +125% (augmented)\n--------\nItem Level: 80\n--------\n{ Prefix Modifier \"Tough\" (Tier: 1) }\n25(20-25)% more Monster Life");
            Equal(InspectionKind.Endgame,InspectionLayout.Kind(item));
            var actual=TradeOptions.Detect(item,calculator.Calculate(item));
            Equal("15",actual["map_tier"]); Equal("0",actual["map_revives"]);
            Equal("37",actual["map_iir"]); Equal("9",actual["map_packsize"]);
            Equal("125",actual["map_bonus"]); Equal("44",actual["effectiveness"]);
            var extra=EndgamePricing.DefaultFilters(item,actual);
            Equal(new SiteValue("map_tier","15","15"),extra.Single());
            var draft=TypedDraft(item,extra);
            var q=Query(TradeFilters.Build(draft));
            Equal("map.waystone",PropertyFilter(q,"type_filters","category").GetProperty("option").GetString());
            Equal(15,PropertyFilter(q,"map_filters","map_tier").GetProperty("min").GetInt32());
            Equal(15,PropertyFilter(q,"map_filters","map_tier").GetProperty("max").GetInt32());
            Equal(false,q.TryGetProperty("type",out _));
            var gate=new EndgameInspectionSearch();
            Equal(true,gate.TrySchedule(item,draft,true));
            Equal(true,gate.TryConsume(draft,true));
            Equal(false,gate.TryConsume(draft,true));
            Equal(false,new EndgameInspectionSearch().TrySchedule(item,draft with {Extra=[]},true));
            var conflicting=item with {Properties=item.Properties.Append(new ItemProperty("Waystone Tier","14")).ToArray()};
            Equal<string?>(null,EndgamePricing.WaystoneTier(conflicting));
        });
        Test("Logbooks and fixed fragments use identity; Wombgifts and Relics stay off the exchange path", () =>
        {
            var logbook=Parse("Item Class: Expedition Logbook\nRarity: Normal\nExpedition Logbook");
            Equal(InspectionKind.Currency,InspectionLayout.Kind(logbook));
            Equal("Expedition",EconomyTargets.For(logbook)?.Category);
            Equal("Expedition Logbook",Query(TradeFilters.Build(TypedDraft(logbook))).GetProperty("type").GetString());
            var fragment=Parse("Item Class: Map Fragments\nRarity: Normal\nExample Fragment");
            Equal(InspectionKind.Currency,InspectionLayout.Kind(fragment));
            var wombgift=Parse("Item Class: Wombgifts\nRarity: Currency\nLavish Wombgift\n--------\nItem Level: 80");
            Equal(InspectionKind.Endgame,InspectionLayout.Kind(wombgift));
            Equal<EconomyTarget?>(null,EconomyTargets.For(wombgift));
            var relic=Parse("Item Class: Relics\nRarity: Normal\nUrn Relic\n--------\nItem Level: 80");
            Equal(InspectionKind.Endgame,InspectionLayout.Kind(relic));
            Equal("Urn Relic",Query(TradeFilters.Build(TypedDraft(relic))).GetProperty("type").GetString());
        });
        Test("Lineage support gem uses exact English identity", () =>
        {
            var gem=Parse("Item Class: Support Gems\nRarity: Gem\nAhn's Citadel\n--------\nSupport, Attack");
            Equal("LineageSupportGems",EconomyTargets.For(gem)?.Category);
            Equal("Ahn's Citadel",EconomyTargets.For(gem)?.Name);
            Equal<EconomyTarget?>(null,EconomyTargets.For(gem with {Name="Other",BaseType="Other"}));
        });
        Test("Economy reference is exact by ID, no fuzzy currency match, correct per-stack value", () =>
        {
            var item=Parse("Item Class: Stackable Currency\nRarity: Currency\nOrb of Chance\n--------\nStack Size: 5/20");
            var target=EconomyTargets.For(item)!;
            Equal("Currency",target.Category);
            const string json="""{"core":{"primary":"divine","items":[{"id":"chance","name":"Orb of Chance"},{"id":"other","name":"Greater Orb of Chance"}]},"lines":[{"id":"chance","primaryValue":0.05},{"id":"other","primaryValue":2}]}""";
            var result=PoeNinjaReferenceClient.Match(json,target,PoeNinjaReferenceClient.Primary(json),DateTimeOffset.UtcNow)!;
            Equal(0.05m,result.UnitPrice); Equal<decimal?>(0.25m,result.StackPrice);
            Equal("divine",result.Currency);
            Equal<EconomyReference?>(null,PoeNinjaReferenceClient.Match(json,target with {Name="Chance"}, "divine",DateTimeOffset.UtcNow));
            Equal<EconomyReference?>(null,PoeNinjaReferenceClient.Match(json,target,null,DateTimeOffset.UtcNow));
        });
        Test("Tablet market baseline distinguishes exact rarity, unique name, corruption and duplicate variants", () =>
        {
            var item=Parse("Item Class: Tablet\nRarity: Normal\nBreach Tablet");
            var target=EconomyTargets.For(item)!;
            const string json="""{"lines":[{"name":"Breach Tablet","baseType":"Breach Tablet","variant":"Normal","primaryValue":0.1,"listingCount":100},{"name":"Breach Tablet","baseType":"Breach Tablet","variant":"Magic","primaryValue":0.2,"listingCount":42},{"name":"Breach Tablet","baseType":"Breach Tablet","variant":"Rare","primaryValue":0.3},{"name":"Breach Tablet","baseType":"Breach Tablet","variant":"Magic","corrupted":true,"primaryValue":0.4}]}""";
            var now=DateTimeOffset.UtcNow;
            Equal(0.1m,PoeNinjaReferenceClient.Match(json,target,"divine",now)!.UnitPrice);
            var magic=target with { Rarity="Magic" };
            Equal(0.2m,PoeNinjaReferenceClient.Match(json,magic,"divine",now)!.UnitPrice);
            Equal(0.4m,PoeNinjaReferenceClient.Match(json,magic with {Corrupted=true},"divine",now)!.UnitPrice);
            Equal<EconomyReference?>(null,PoeNinjaReferenceClient.Match(json,magic with {Name="Ritual Tablet"},"divine",now));
            Equal<EconomyReference?>(null,PoeNinjaReferenceClient.Match(json.Replace("\"variant\":\"Rare\"","\"variant\":\"Magic\""),magic,"divine",now));
            var unique=Parse("Item Class: Tablet\nRarity: Unique\nWraeclast Besieged\nBreach Tablet");
            var u=EconomyTargets.For(unique)!;
            Equal("UniqueTablets",u.Category); Equal("Wraeclast Besieged",u.Name);
            const string uniqueJson="""{"lines":[{"name":"Wraeclast Besieged","baseType":"Breach Tablet","primaryValue":1.2,"listingCount":15}]}""";
            Equal(1.2m,PoeNinjaReferenceClient.Match(uniqueJson,u,"divine",now)!.UnitPrice);
        });
    }
}
