// SPDX-License-Identifier: GPL-3.0-only
namespace DivineTrade.Core;

// Deterministic offline resolution. Never guess between different official stat IDs.
public sealed record ModifierTradeResolution(string? Id, string Status, IReadOnlyList<string> Candidates)
{
    public bool Resolved => Id is not null;
}

public static class CanonicalStatResolver
{
    // Catalogs belong to the caller; no process-wide mutable catalog state.

    public sealed record CanonicalObservedStat(string Id, decimal? Value, string Key, ModifierKind Kind, string? Source, int? Tier)
    {
        internal TradeFilterRow? Row { get; init; }
        internal string[] Keys { get; init; } = [Key];
    }

    public static IReadOnlyList<CanonicalObservedStat> Observe(ParsedItem item, TradeStatCatalog? catalog, PseudoStats? pseudo = null, ItemAnalysis? analysis=null)
    {
        if (catalog is null) return [];
        var result = new List<CanonicalObservedStat>();
        var rows = analysis?.Rows ?? TradeFilters.Rows(item, new DpsResult(null,null,null,null,null,[],[]), null, TradeMode.Exact, catalog: catalog);
        foreach (var row in rows.Where(r => r.Field == TradeField.ExactStat))
        {
            var group = GroupForKey(item, row.Key);
            if (group is null) continue;
            var resolution = row.InspectionResolution ?? Resolve(catalog, row, group, item);
            var keys = group.IsAdvanced && group.Kind is (ModifierKind.Prefix or ModifierKind.Suffix)
                ? group.Lines.Select((_,i)=>row.Key[..(row.Key.LastIndexOf(':')+1)]+i).ToArray()
                : row.SourceKeys.ToArray();
            if(group.Lines.Any(l=>l.Rolls.Any(r=>!r.IsWithinRange))) continue;
            void Add(string id, TradeFilterRow observedRow) =>
                result.Add(new(id, observedRow.Actual is decimal value ? ToCanonicalValue(observedRow,id,value) : null,
                    row.Key, group.Kind, CommunityRulePack.Source(group), group.Tier) { Row=observedRow, Keys=keys });
            if (resolution.Id is string id) Add(id,row);
            // A comparable explicit ID remains useful to ordinary rules. A
            // source-specific rule made from Base item must also match the
            // observed fracture/craft/desecration, not an ordinary lookalike.
            if (TradeStatCatalog.SourcePrefix(CandidateKind(group),group.Source,item) is "fractured." or "crafted." or "desecrated.")
            {
                var exactRow=row with { Mapping=null };
                var exact=Resolve(catalog,exactRow,group,item,matchExactSource:true);
                if (exact.Id is string exactId && exactId!=resolution.Id) Add(exactId,exactRow);
            }
        }
        foreach(var row in DerivedTradeStats.Observe(item,rows))
            if(TradeStatOverrides.Default.Document.PseudoIds.TryGetValue(row.Key,out var derivedId) && catalog.ContainsId(derivedId))
                result.Add(new(derivedId,row.Actual,row.Key,ModifierKind.Unknown,null,null));
        // Pseudo values are calculated from the complete item, not from individual affix lines.
        // Only reviewed mappings from the official catalog may become canonical pseudo IDs.
        if (pseudo is not null)
        {
            var calculated = analysis?.Pseudo ?? pseudo.Calculate(item);
            if (calculated.Warning is null)
            {
                var mappings = TradeStatOverrides.Default.Document.PseudoIds;
                foreach (var row in calculated.Rows)
                {
                    if (!mappings.TryGetValue("pseudo:" + row.Id, out var id) ||
                        !TradeFilters.IsSupportedStatId(id, true) || !catalog.ContainsId(id)) continue;
                    result.Add(new(id, row.Value, "pseudo:" + row.Id, ModifierKind.Unknown, null, null));
                }
            }
        }
        return result;
    }

    internal static ModifierGroup? GroupForKey(ParsedItem item, string key)
    {
        var parts = key.Split(':');
        return parts.Length >= 3 && parts[0] == "mod" &&
            int.TryParse(parts[1], out var index) && index >= 0 && index < item.Modifiers.Count
            ? item.Modifiers[index] : null;
    }

    // Source is presentation metadata for comparable explicit affixes by default.
    // Keep exact-source filtering available without changing parsing or displayed tiers.
    public static ModifierTradeResolution Resolve(TradeStatCatalog? catalog, TradeFilterRow row, ModifierGroup? group,
        ParsedItem? item = null, bool matchExactSource = false, bool rulePreview = false)
    {
        if (!row.IsStat) return new(null, "Not a stat filter", []);
        // The text is the passive name. The catalog supplies the complete
        // option ID, including its suffix. Never fall back to an explicit roll.
        if(BaseItemSearch.IsAnointment(row,group))
        {
            var idsForPassive=catalog?.Candidates(row.Label,ModifierKind.Enchant)
                .Where(s=>BaseItemSearch.IsAnointmentId(s.Id) &&
                    string.Equals(s.Text,TradeStatCatalog.WithoutSourceTag(row.Label),StringComparison.OrdinalIgnoreCase))
                .Select(s=>s.Id).Distinct().ToArray()??[];
            return idsForPassive.Length==1
                ?new(idsForPassive[0],"Official anointment",idsForPassive)
                :new(null,"No unique enchant ID for "+row.Label,idsForPassive);
        }
        if (row.Mapping is { } reviewed && TradeFilters.IsSupportedStatId(reviewed.Id, row.Field == TradeField.PseudoStat))
            return new(reviewed.Id, "Reviewed mapping", [reviewed.Id]);
        if (catalog is null) return new(null, "Official trade catalog not loaded", []);
        if(row.Key=="exclude-ammo" && catalog.ContainsId("implicit.stat_3663551379"))
            return new("implicit.stat_3663551379","Exclude this implicit",["implicit.stat_3663551379"]);
        // Local pseudo labels are abbreviated (e.g. "Elemental res. sum"), while
        // the official trade API uses full English templates. Only map known,
        // semantically equivalent aggregate IDs; never infer IDs by fuzzy text.
        if (TradeFilters.HasAlternatives(row))
            return new(null, "Configured equivalent trade stats", row.Alternative!.Ids);
        if (TradeFilters.HasRarityAggregate(row))
            return new(null,"Official rarity IDs: local aggregate (sum filter)",row.AggregateTradeIds);
        if (row.Field == TradeField.PseudoStat)
        {
            string? officialId = TradeStatOverrides.Default.Document.PseudoIds.GetValueOrDefault(row.Key);
            if (officialId is not null && catalog.ContainsId(officialId))
                return new(officialId, "Official catalog: verified pseudo mapping", [officialId]);
        }
        var normalized=TradeStatCatalog.Normalize(row.Label);
        var rules=TradeStatOverrides.Default.Document.ContextRules.Where(r=>r.Applies(row,normalized,group,item,rulePreview)).ToArray();
        if(rules.Length>1)return new(null,"Conflicting reviewed trade overrides",[]);
        var rule=rules.SingleOrDefault();
        string template=row.Label;
        if(rule?.Local==true)
        {
            // Do not fall back to a global stat if a reviewed local ID disappears.
            template=TradeStatCatalog.WithoutSourceTag(template)+" (Local)";
        }
        // Unknown advanced headers must never be treated as ordinary explicit.
        if (row.Field == TradeField.ExactStat && group is { IsAdvanced: true, Kind: ModifierKind.Unknown })
            return new(null, "Unknown advanced modifier header", catalog.Candidates(template).Select(s => s.Id).Distinct().ToArray());
        // EE2 select, only-type and with-ref. Narrow the verified official
        // candidates, never synthesize an ID from the mapping alone.
        if(rule==null && item!=null && row.Field==TradeField.ExactStat)
        {
            var collision=TradeStatOverrides.Default.Document.CollisionRules.FirstOrDefault(r=>
                r.Template.Equals(normalized,StringComparison.OrdinalIgnoreCase));
            if(collision!=null)
            {
                var options=collision.Options.Where(o=>o.Applies(item,group)).ToArray();
                var exact=options.Where(o=>!o.Fallback).ToArray();
                if(exact.Length>0)options=exact;
                if(options.Length!=1 && !collision.Options.All(o=>o.Source!=null))
                    return new(null,"No unique context for this stat",catalog.Candidates(template,CandidateKind(group),group?.Source,item).Select(s=>s.Id).ToArray());
                if(options.Length==1)
                {
                    var option=options[0];
                    if(option.Suffix!=null)template=TradeStatCatalog.WithoutSourceTag(template)+option.Suffix;
                    rule=new TradeContextRule {Key="context: "+collision.Template,Template=normalized,PreferredHash=option.Hash,
                        AllowedHashes=collision.Options.Select(o=>o.Hash).ToArray()};
                }
            }
        }
        var candidates=catalog.Candidates(template,CandidateKind(group),group?.Source,item);
        bool appliedFallback=false;
        if(rule?.FallbackReplacement is { Length:2 } replacement && candidates.Count==0)
        {
            template=TradeStatCatalog.WithoutSourceTag(template).Replace(replacement[0],replacement[1],StringComparison.OrdinalIgnoreCase);
            candidates=catalog.Candidates(template,CandidateKind(group),group?.Source,item);
            appliedFallback=true;
        }
        var matches=candidates.Where(s=>TradeFilters.IsSupportedStatId(s.Id,row.Field==TradeField.PseudoStat))
            .Select(s=>s.Id).Distinct(StringComparer.Ordinal).ToArray();
        if(rule?.PreferredHash is { } preferred && (rule.FallbackReplacement is null||appliedFallback) && (matches.Length>0||appliedFallback))
        {
            if(matches.Any(id=>!rule.AllowedHashes!.Any(h=>TradeStatOverrides.HasHash(id,h))))
                return new(null,"Unverified modifier: "+row.Label,matches);
            var verified=matches.Where(id=>TradeStatOverrides.HasHash(id,preferred)).ToArray();
            if(verified.Length!=1)return new(null,"Reviewed modifier unavailable: "+row.Label,matches);
            matches=verified;
        }
        if (matches.Length == 1)
        {
            string sourceId = matches[0];
            // The namespace describes the origin; the stat_<number> identifies
            // the effect. Require BOTH the same stat identifier and exact
            // normalized template in the official explicit group. A similar
            // label alone must never cause a different stat to be substituted.
            if (!matchExactSource && row.Field == TradeField.ExactStat &&
                (sourceId.StartsWith("crafted.", StringComparison.Ordinal) ||
                 sourceId.StartsWith("desecrated.", StringComparison.Ordinal) ||
                 sourceId.StartsWith("fractured.", StringComparison.Ordinal)))
            {
                string explicitId = "explicit." + sourceId[(sourceId.IndexOf('.') + 1)..];
                if (catalog.Candidates(template, ModifierKind.Explicit).Any(s => s.Id == explicitId))
                    return new(explicitId, "Official catalog: comparable explicit stat (origin " + TradeStatCatalog.DisplayTextForId(catalog,sourceId) + ")", [explicitId, sourceId]);
                return new(sourceId, "Official catalog: no equivalent explicit stat; exact source retained", matches);
            }
            return new(sourceId,rule is null?"Official catalog: exact template and source":"Official catalog: reviewed modifier",matches);
        }
        if (matches.Length > 1) return new(null, "Multiple modifiers match this description", matches);
        var textMatches = catalog.Candidates(template);
        var ids = textMatches.Select(s => s.Id).Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length > 0) return new(null, "Text matched but modifier source excluded all candidates (kind=" +
            (group?.Kind.ToString() ?? "none") + ", source=" + (group?.Source ?? "none") + ")", ids);
        return new(null, "No matching official stat template for: " + template, []);
    }

    internal static ModifierKind? CandidateKind(ModifierGroup? group) =>
        group is { IsAdvanced: false, Kind: ModifierKind.Unknown, Source: null } ? ModifierKind.Explicit : group?.Kind;

    internal static bool UsesNegativeTradeUnits(TradeFilterRow row,string id) =>
        TradeStatOverrides.Default.NegativeUnits(row,id);

    // The trade API's numeric coordinate system is the canonical one.  A
    // clipboard value and a trade filter must pass through the same mapping.
    public static decimal ToCanonicalValue(TradeFilterRow row, string statId, decimal clipboardValue)
    {
        var factor = row.Key.StartsWith("canonical:", StringComparison.Ordinal) ? 1m :
            row.Mapping?.Factor ?? (UsesNegativeTradeUnits(row,statId) ? -1m : 1m);
        if (factor == 0) throw new InvalidDataException("Non-invertible stat mapping: " + row.Label);
        return checked(clipboardValue * factor);
    }

    public static decimal FromCanonicalValue(TradeFilterRow row, string statId, decimal tradeValue)
    {
        var factor = row.Key.StartsWith("canonical:", StringComparison.Ordinal) ? 1m :
            row.Mapping?.Factor ?? (UsesNegativeTradeUnits(row,statId) ? -1m : 1m);
        if (factor == 0) throw new InvalidDataException("Non-invertible stat mapping: " + row.Label);
        return tradeValue / factor;
    }

    public static Dictionary<string,decimal> ToCanonicalBounds(TradeFilterRow row, string statId,
        IReadOnlyDictionary<string,decimal> bounds)
    {
        var factor = row.Key.StartsWith("canonical:", StringComparison.Ordinal) ? 1m :
            row.Mapping?.Factor ?? (UsesNegativeTradeUnits(row,statId) ? -1m : 1m);
        if (factor == 0) throw new InvalidDataException("Non-invertible stat mapping: " + row.Label);
        return bounds.ToDictionary(p => factor < 0 ? (p.Key == "min" ? "max" : "min") : p.Key,
            p => ToCanonicalValue(row,statId,p.Value));
    }

    public static Dictionary<string,decimal> FromCanonicalBounds(TradeFilterRow row, string statId,
        IReadOnlyDictionary<string,decimal> bounds)
    {
        var factor = row.Key.StartsWith("canonical:", StringComparison.Ordinal) ? 1m :
            row.Mapping?.Factor ?? (UsesNegativeTradeUnits(row,statId) ? -1m : 1m);
        if (factor == 0) throw new InvalidDataException("Non-invertible stat mapping: " + row.Label);
        return bounds.ToDictionary(p => factor < 0 ? (p.Key == "min" ? "max" : "min") : p.Key,
            p => FromCanonicalValue(row,statId,p.Value));
    }
}
