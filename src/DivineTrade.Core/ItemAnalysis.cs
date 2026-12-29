namespace DivineTrade.Core;

// Scope is one inspection. Mutable UI choices are never shared with rule matching.
public sealed class ItemAnalysis
{
    public ParsedItem Item { get; }
    public DpsResult Dps { get; }
    public TradeStatCatalog? Catalog { get; }
    public PseudoStats? Calculator { get; }
    public PseudoResult? Pseudo { get; }
    public IReadOnlyList<TradeFilterRow> Rows { get; }
    private readonly Lazy<IReadOnlyList<CanonicalStatResolver.CanonicalObservedStat>> canonical;
    public IReadOnlyList<CanonicalStatResolver.CanonicalObservedStat> Canonical=>canonical.Value;

    public ItemAnalysis(ParsedItem item,DpsResult dps,TradeStatCatalog? catalog,PseudoStats? calculator,TradeMappings? mappings=null)
    {
        Item=item;
        Dps=dps;
        Catalog=catalog;
        Calculator=calculator;
        Pseudo=calculator?.Calculate(item);
        Rows=TradeFilters.Rows(item,dps,Pseudo,TradeMode.Category,mappings,catalog)
            .Select(row=>row.Field==TradeField.ExactStat
                ? row with { InspectionResolution=CanonicalStatResolver.Resolve(catalog,row,CanonicalStatResolver.GroupForKey(item,row.Key),item) }
                : row).ToArray();
        canonical=new(()=>CanonicalStatResolver.Observe(item,catalog,calculator,this));
    }
}
