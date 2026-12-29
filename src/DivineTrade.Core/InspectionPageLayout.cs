// SPDX-License-Identifier: GPL-3.0-only
namespace DivineTrade.Core;

// A presentation profile describes differences in content. Visibility never changes a trade draft.
public sealed record InspectionPageLayout(InspectionKind Kind)
{
    public bool BaseMode { get; private init; }
    public bool HasModeSwitch { get; private init; }
    public bool Tablet { get; private init; }
    public bool ShowCorruption { get; private init; } = true;
    public bool ShowRarity => !InspectionLayout.IdentityOnly(Kind);
    public bool EndgameIdentity { get; private init; }
    public string TitleBrush { get; private init; } = "Gold";
    public IReadOnlyList<double> ColumnWidths { get; private init; } = [2.5,1,1.5];
    public IReadOnlyList<string> Columns => InspectionLayout.ListingColumns(Kind);

    public static InspectionPageLayout For(ParsedItem item)
    {
        var page=new InspectionPageLayout(InspectionLayout.Kind(item))
        {
            Tablet=EndgamePricing.IsTablet(item),
            EndgameIdentity=EndgamePricing.IsEndgame(item)
        };
        return page.Kind switch
        {
            InspectionKind.Equipment => page with { HasModeSwitch=true },
            InspectionKind.Unique => page with { ColumnWidths=[3,1.5], HasModeSwitch=BaseItemSearch.IsUnrevealedUnique(item) },
            InspectionKind.Gem => page with { ColumnWidths=[2.4,.8,1.05,1.1,1.6], TitleBrush="SpecialMod" },
            InspectionKind.Currency => page with { ShowCorruption=false },
            _ => page
        };
    }

    public InspectionPageLayout AsBase() => this with { BaseMode=true };
    public static string ToggleLabel(bool expanded,int hidden) =>
        expanded ? "Compact view" : hidden>0 ? $"All mods · {hidden}" : "All mods";

    public (string Name,string Suffix,string Caption) Header(ParsedItem item)
    {
        var category=TradeCategories.ForItemClass(item.ItemClass)?.Label??item.ItemClass;
        var title=InspectionLayout.Title(item);
        var suffix=" · "+category;
        bool equipment=Kind==InspectionKind.Equipment;
        bool hasSuffix=equipment && title.EndsWith(suffix,StringComparison.Ordinal);
        var name=hasSuffix?title[..^suffix.Length]:title;
        var captions=new List<string>();
        if(equipment && BaseMode)
        {
            var basis=item.CanonicalBaseType??item.BaseType;
            if(!string.IsNullOrEmpty(basis) && basis!=name && basis!=category)captions.Add(basis);
            if(category!=name)captions.Add(category);
        }
        if(equipment || Kind==InspectionKind.Endgame)captions.Add(item.Rarity);
        else if(Kind==InspectionKind.Unique)captions.Add(item.BaseType);
        var state=InspectionLayout.State(item);
        if(state.Length>0)captions.Add(state);
        return (name,hasSuffix && !BaseMode?suffix:"",string.Join(" · ",captions));
    }

    private bool RepeatsHeader(ParsedItem item,InspectionRow choice) =>
        choice.Row.Field==TradeField.BaseType && EndgameIdentity && choice.Selected &&
        (choice.CurrentOption??choice.Row.Option)==InspectionLayout.Title(item);

    private bool KeepInCompact(ParsedItem item,TradeFilterRow row) =>
        BaseMode || (Kind==InspectionKind.Equipment && row.Field==TradeField.ExactStat && row.Key!="exclude-ammo") ||
        (Tablet && (row.Key=="pseudo:tablet-uses" || CommunitySearchSelection.IsTabletAffix(item,row)));

    public static bool CoveredByPseudo(TradeFilterRow row,bool selected,IReadOnlySet<string> covered,ModifierGroup? group) =>
        !selected && row.Field==TradeField.ExactStat && group?.Kind!=ModifierKind.Rune &&
        row.SourceKeys.Count>0 && row.SourceKeys.All(covered.Contains);

    public IReadOnlySet<string> Hidden(ParsedItem item,IReadOnlyList<InspectionRow> rows)
    {
        var hidden=new HashSet<string>(StringComparer.Ordinal);
        if(BaseMode)return hidden;
        var compact=InspectionLayout.HiddenInCompact(Kind,rows);
        var covered=rows.Where(r=>r.Selected && r.Searchable && r.Row.Field==TradeField.PseudoStat)
            .SelectMany(r=>r.Row.SourceKeys).ToHashSet(StringComparer.Ordinal);
        foreach(var entry in rows)
        {
            var row=entry.Row;
            if(RepeatsHeader(item,entry)) { hidden.Add(row.Key); continue; }
            if(entry.Selected || entry.Highlighted || BaseItemSearch.IsAnointment(row,entry.Group) || KeepInCompact(item,row))continue;
            bool redundant=string.IsNullOrWhiteSpace(entry.Group?.Source) &&
                CoveredByPseudo(row,entry.Selected,covered,entry.Group);
            if(redundant || compact.Contains(row.Key) || (Tablet && entry.Group?.Kind==ModifierKind.Implicit))
                hidden.Add(row.Key);
        }
        return hidden;
    }
}
