// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private readonly ClipboardSchema schema;
    private readonly ItemParser parser;
    private readonly WeaponDps calculator;
    private readonly TradeStatCatalog testTradeCatalog;
    private readonly PseudoStats pseudo;
    private readonly ParsedItem tradeItem;
    private readonly DpsResult tradeDps;
    private readonly PseudoResult tradePseudo;
    private int count;

    public RegressionSuite()
    {
        schema = ClipboardSchema.Load(Path.Combine(AppContext.BaseDirectory, "data", "clipboard.en.json"));
        parser = new ItemParser(schema);
        calculator = new WeaponDps(schema);
        testTradeCatalog = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
        pseudo = PseudoStats.Load(Path.Combine(AppContext.BaseDirectory,"data","pseudo-stats.en.json"));
        tradeItem = Parse(Fixture("pseudo-demo.txt"));
        tradeDps = calculator.Calculate(tradeItem);
        tradePseudo = pseudo.Calculate(tradeItem);
    }

    public void Run(string[] args)
    {
        ParserDamage();
        HotkeysOverlay();
        ModifierParsingPresentation();
        CaptureAndPresence();
        RunPseudoStats();
        TradeQueries();
        CommunityMatching();
        InspectorPresentationFeedback();
        CommunityEditorLifecycle();
        CommunityBaseAndRarity();
        TradeMappingAndUniqueParser();
        InspectorFiltersAndQuality();
        AffixDpsAndAutomaticSearch();
        ParserCatalog();
        BaseItem();
        Endgame();
        LayoutAndStatEdgeCases();
        UniqueRulesAndOverrides();
        CommunityActivities();
        RuleConversionAndEditors();
        TradePricingTests.Register(Test);
        SmartDefaultsAndReport(args);
        CanonicalRulePipeline();
        RuleOperatorsAndCatalog();
        TabletRegressions();
        PresetRegressions();
        Console.WriteLine($"{count} checks passed. Exit code: {Environment.ExitCode}");
    }

    private HighlightRules ParseRules(string json)=>HighlightRules.Parse(json,testTradeCatalog);
    private void Test(string name, Action test) { try { test(); count++; Console.WriteLine($"PASS {name}"); } catch (Exception ex) { Console.Error.WriteLine($"FAIL {name}: {ex.Message} {ex.StackTrace} "); Environment.ExitCode = 1; } }
    private void Equal<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}, got {actual}"); }
    // Roll fractions are floating-point presentation values; allow only negligible rounding differences.
    private void NearFraction(double expected, double actual) { const double tolerance = 1e-12; if (!double.IsFinite(expected) || !double.IsFinite(actual) || Math.Abs(expected - actual) > tolerance) throw new Exception($"Expected {expected:R}, got {actual:R} (tolerance {tolerance:R})"); }
    private ParsedItem Parse(string text) => parser.TryParse(text, out var item) && item is not null ? item : throw new Exception("Parse failed");
    private DpsResult Calc(string properties) => calculator.Calculate(Parse("Item Class: Bows\nRarity: Rare\nName\nBase\n--------\n" + properties));
    private string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", name));
    // Advanced format tests: synthetic values, structural grammar from public clipboard examples.
    private ParsedItem Body(string body) => Parse("Item Class: Bows\nRarity: Rare\nName\nBase\n--------\n" + body);
    private void Throws<T>(Action action) where T : Exception { try { action(); } catch (T) { return; } throw new Exception("Expected " + typeof(T).Name); }
    private void InTemp(Action<string> test) { var dir = Path.Combine(Path.GetTempPath(), "DivineTrade-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir); try { test(dir); } finally { Directory.Delete(dir, true); } }
    private ParsedItem AdvancedItem() => Parse(Fixture("advanced-bow.txt"));
    private ModifierGroup SpeedGroup(ParsedItem i) => i.Modifiers.Single(m => m.Name == "Example speed");
    private ModifierGroup ParsedRollGroup(string body) => Parse("Item Class: Bows\nRarity: Rare\nName\nBase\n--------\n{ Prefix Modifier \"Example\" (Tier: 2) }\n"+body).Modifiers.Single();
    private PseudoResult Pseudo(string body, string itemClass="Body Armours", string properties="Armour: 100") => pseudo.Calculate(Parse($"Item Class: {itemClass}\nRarity: Rare\nExample\nExample Base\n--------\n{properties}\n--------\nItem Level: 80\n--------\n{body}"));
    private PseudoStatRow Row(PseudoResult r, string id) => r.Rows.Single(x=>x.Id==id);
    private string Affix(string kind,string name,string text) => $"{{ {kind} Modifier \"{name}\" (Tier: 2) }}\n{text}";
    private IReadOnlyList<TradeFilterRow> FilterRows(TradeMode mode) => TradeFilters.Rows(tradeItem,tradeDps,tradePseudo,mode);
    private TradeFilterRow FilterRow(string key, TradeMode mode = TradeMode.Pseudo) => FilterRows(mode).Single(r=>r.Key==key);
    private TradeFilterChoice Pick(string key, string min="", string max="", string id="") {var row=FilterRow(key, key=="base" ? TradeMode.Exact : TradeMode.Pseudo); return new(row,true,min,max,row.Option??"",id);}
    private TradeLink Link(params TradeFilterChoice[] choices) => TradeFilters.Build(new("Example League","available","any",choices));
    private JsonElement Query(TradeLink link) => JsonSerializer.Deserialize<JsonElement>(link.Json);
    private JsonElement PropertyFilter(JsonElement q, string group, string key) => q.GetProperty("filters").GetProperty(group).GetProperty("filters").GetProperty(key);

    private TradeLink ExtraLink(params SiteValue[] fields) => TradeFilters.Build(new TradeDraft("Example League","available","any",[]) { Extra=fields });
    private TradeFilterChoice[] ResolveExactRows(ParsedItem item)
    {
        var catalog = TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory, "data", "trade-stats.en.json"));
        var rows = TradeFilters.Rows(item, calculator.Calculate(item), null, TradeMode.Exact);
        return rows.Where(r => r.Field == TradeField.ExactStat).Select(row => {
            var group = item.Modifiers[int.Parse(row.Key.Split(':')[1])];
            var match = CanonicalStatResolver.Resolve(catalog, row, group, item);
            if (match.Id is not { } id) throw new Exception(match.Status);
            return new TradeFilterChoice(row, true, TradeFilters.SuggestedMinimum(row, 90), TradeId: id);
        }).ToArray();
    }
    private int StarterCount()=>JsonDocument.Parse(CommunityPackText()).RootElement.GetProperty("rules").GetArrayLength();
    private string CommunityPackText() => File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"data","community-rules.json"));
    private int EnabledStarterCount()=>JsonDocument.Parse(CommunityPackText()).RootElement.GetProperty("rules").EnumerateArray().Count(r=>r.GetProperty("enabled").GetBoolean());
    // Fixed starter for expectations about superseded activation flags, IDs and credits.
    private string DecemberStarter() => Fixture("normalized/starter-2026.12.21.3.json");
    private string PersonalCommunityPack(string when) =>
        """{"schemaVersion":2,"packId":"test-pack","packVersion":"1","title":"Test","gameVersion":"1.0","reviewedAt":"2026-12-17","description":"Test","sources":[],"rules":[{"id":"test","title":"Test","category":"mod-combination","enabled":true,"reviewStatus":"personal","reason":"Test","evidence":[],"reviewNotes":"Test","when":"""
        +when+"}]}";
    private void CheckUniqueFixture(string fixtureName, string[] expectedMods, string flavourLine)
    {
        var raw = Fixture(fixtureName);
        var item = Parse(raw);
        Equal(raw, item.RawText);
        Equal(expectedMods.Length, item.Modifiers.Count);
        Equal(string.Join("\n", expectedMods),
            string.Join("\n", item.Modifiers.SelectMany(m => m.Lines).Select(l => l.Raw)));
        Equal(true, item.OtherSections.SelectMany(s => s.Lines).Contains(flavourLine));
        var rows = TradeFilters.Rows(item, calculator.Calculate(item), null, TradeMode.Exact)
            .Where(r => r.Field == TradeField.ExactStat).ToArray();
        Equal(expectedMods.Length, rows.Length);
        Equal(false, rows.Any(r => r.Label == flavourLine));
    }
    // Local reviewed mappings: synthetic IDs and synthetic league only. Never send these fixtures to the site.
    private TradeMappingRule ExactRule(string key="pure", string? affix="Synthetic pure physical", decimal factor=1m, string reduction="single", string template="{n}% increased Physical Damage", string id="explicit.stat_123") =>
        new(key,"Bows","Prefix",null,affix,template,null,[],id,reduction,factor,"Synthetic review fixture, not a real trade ID");
    private TradeMappingRule PseudoRuleForTest() => new("ele","Bows","Pseudo",null,null,null,"ele-res-sum",["fire-res","all-ele-res"],"pseudo.pseudo_example","single",1m,"Synthetic aggregate fixture");
    private TradeMappingDocument MapDoc(params TradeMappingRule[] rules) => new(1,"en","fixture-review-1",["Example League"],rules);
    private TradeFilterRow Mapped(string key, TradeMappings map, ParsedItem? item=null) => TradeFilters.Rows(item??tradeItem,tradeDps,tradePseudo,TradeMode.Pseudo,map).Single(r=>r.Key==key);
    private JsonElement Stat(TradeLink l, int index=0) => Query(l).GetProperty("stats")[0].GetProperty("filters")[index];
    // Quality projection is deliberately separate from actual DPS and search filters.
    private QualityDpsEstimate? Q20(string properties)
    {
        var item = Parse("Item Class: Two Hand Swords\nRarity: Rare\nExample\nExample Sword\n--------\n" + properties);
        return calculator.EstimateAtTwentyQuality(item, calculator.Calculate(item));
    }
    private TradeFilterChoice[] DefaultChoices(IEnumerable<TradeFilterRow> rows) =>
        rows.Select(r=>new TradeFilterChoice(r,r.DefaultSelected,
            r.IsNumeric ? TradeFilters.SuggestedMinimum(r,90) : "",
            Option:r.Option??"",TradeId:r.Mapping?.Id??"")).ToArray();
    // Type-specific inspector regressions: no UI dependencies or live requests.
    private TradeDraft TypedDraft(ParsedItem item, IReadOnlyList<SiteValue>? extra = null)
    {
        var rows = TradeFilters.Rows(item, calculator.Calculate(item), pseudo.Calculate(item), TradeMode.Category);
        return new("Example League","available","any",rows.Select(r=>new TradeFilterChoice(r,r.DefaultSelected,Option:r.Option??"")).ToArray())
            { Extra=extra??[] };
    }

    // Synthetic copies exercise the exact 1.0 database ranges independently of live trade.
    private ParsedItem UniqueRollItem(string category,string name,string basis,string mods) =>
        Parse($"Item Class: {category}\nRarity: Unique\n{name}\n{basis}\n--------\nItem Level: 80\n--------\n"+mods);
    private string P1Pack(JsonObject condition)
    {
        var pack=JsonNode.Parse(CommunityPackText())!.AsObject();
        pack["rules"]![0]!["when"]=condition.DeepClone();
        return pack.ToJsonString();
    }
}
