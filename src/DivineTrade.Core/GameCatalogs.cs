// SPDX-License-Identifier: GPL-3.0-only
namespace DivineTrade.Core;

// A process-wide snapshot of offline game data. Each component loads at most
// once, independently, so an unavailable optional catalog cannot disable parsing.
// A separate instance can be constructed for tests or alternate data directories.
public sealed class GameCatalogs
{
    public static GameCatalogs Default { get; } = new(Path.Combine(AppContext.BaseDirectory,"data"));
    private readonly Lazy<ClipboardSchema> _schema;
    private readonly Lazy<ItemParser> _parser;
    private readonly Lazy<WeaponDps> _calculator;
    private readonly Lazy<(TradeStatCatalog? Value,string Status)> _trade;
    private readonly Lazy<(CommunityBaseCatalog? Value,string? Warning)> _bases;
    private readonly Lazy<(PseudoStats? Value,string? Warning)> _pseudo;
    private readonly Lazy<(string[]? Value,string? Warning)> _uniques;

    public GameCatalogs(string dataDirectory)
    {
        dataDirectory=Path.GetFullPath(dataDirectory);
        string PathFor(string name)=>Path.Combine(dataDirectory,name);
        _schema=new(()=>ClipboardSchema.Load(PathFor("clipboard.en.json")));
        _bases=new(()=>Optional(()=>CommunityBaseCatalog.Load(PathFor("community-bases.en.json")),"Base catalog unavailable"));
        _pseudo=new(()=>Optional(()=>PseudoStats.Load(PathFor("pseudo-stats.en.json")),"Pseudo rules unavailable"));
        _uniques=new(()=>Optional(()=>UniqueNameCatalog.LoadBundled(PathFor("unique-names.en.json")),"Unique name catalog unavailable"));
        _trade=new(()=>LoadTrade(PathFor("trade-stats.en.json")));
        _parser=new(()=>new ItemParser(Schema,_bases.Value.Value));
        _calculator=new(()=>new WeaponDps(Schema));
    }

    public ClipboardSchema Schema=>_schema.Value;
    public ItemParser Parser=>_parser.Value;
    public WeaponDps Calculator=>_calculator.Value;
    public TradeStatCatalog? Trade=>_trade.Value.Value;
    public string TradeStatus=>_trade.Value.Status;
    public CommunityBaseCatalog Bases=>_bases.Value.Value??CommunityBaseCatalog.Empty;
    public PseudoStats? Pseudo=>_pseudo.Value.Value;
    public IReadOnlyList<string> BundledUniqueNames=>Array.AsReadOnly(_uniques.Value.Value??[]);
    public string? BaseWarning=>_bases.Value.Warning;
    public string? PseudoWarning=>_pseudo.Value.Warning;
    public string? UniqueWarning=>_uniques.Value.Warning;

    public ItemAnalysis Analyze(ParsedItem item,TradeMappings? mappings=null)
        =>new(item,Calculator.Calculate(item),Trade,Pseudo,mappings);

    private static (T? Value,string? Warning) Optional<T>(Func<T> load,string warning) where T:class
    {
        try { return (load(),null); }
        catch(Exception ex) when(CommunityUpdates.Recoverable(ex))
        { return (null,warning+": "+ex.Message); }
    }

    private static (TradeStatCatalog? Value,string Status) LoadTrade(string path)
    {
        var file=Optional(()=>TradeStatCatalog.Load(path),"File "+path);
        if(file.Value is {} catalog)
            return (catalog,$"Official trade catalog: {catalog.Count:N0} unique IDs (file) · {path}");
        var fallback=Optional(()=>{
            using var stream=typeof(GameCatalogs).Assembly.GetManifestResourceStream("DivineTrade.Core.OfficialTradeStats")
                ?? throw new InvalidDataException("Embedded resource missing.");
            return TradeStatCatalog.Load(stream);
        },"Embedded trade catalog");
        if(fallback.Value is {} embedded)
            return (embedded,$"Official trade catalog: {embedded.Count:N0} unique IDs (embedded fallback) · {file.Warning}");
        return (null,"Official trade catalog unavailable: "+file.Warning+" | "+fallback.Warning);
    }
}
