// SPDX-License-Identifier: GPL-3.0-only
namespace DivineTrade.Core;

public enum ElementalDpsScope { Any, Fire, Cold, Lightning }

public sealed record ElementalDpsOption(ElementalDpsScope Scope, decimal Dps, IReadOnlyList<string> ExcludeIds);

// Element-specific trade comparisons use the existing aggregate eDPS field
// plus a NOT group for local flat damage modifiers of the other elements.
// This is a comparable-mod search, not a server-side per-element DPS filter.
public static class ElementalDpsFilters
{
    private static readonly ElementalDpsScope[] Elements =
        [ElementalDpsScope.Fire, ElementalDpsScope.Cold, ElementalDpsScope.Lightning];

    // These are the local flat-damage hashes reviewed against the bundled
    // official PoE 2 stat catalog. Never derive new IDs by concatenation.
    private static string Hash(ElementalDpsScope element) =>
        TradeStatOverrides.Default.Document.ElementalHashes.TryGetValue(element.ToString(),out var hash)?"stat_"+hash:"";

    private static bool IsElementId(string id, ElementalDpsScope element) =>
        TradeFilters.IsSupportedStatId(id, false) && id.EndsWith("." + Hash(element), StringComparison.Ordinal);

    public static IReadOnlyList<ElementalDpsOption> Options(DpsResult dps, TradeStatCatalog? catalog)
    {
        if (dps.Elemental is not > 0 || dps.Warnings.Count != 0) return [];
        var result = new List<ElementalDpsOption> { new(ElementalDpsScope.Any, dps.Elemental.Value, []) };
        if (catalog is null) return result;
        var typed = Elements.ToDictionary(element => element,
            element => dps.Breakdown.Where(b => b.Type == element.ToString()).Sum(b => b.Dps));
        // A combined/unlabelled or inconsistent property does not establish a
        // typed roll. Do not infer the missing elements from modifiers.
        if (typed.Values.Sum() != dps.Elemental.Value ||
            dps.Breakdown.Any(b => b.Type == "Elemental (combined)")) return result;

        var ids = Elements.ToDictionary(element => element, element => catalog
            .Candidates($"Adds # to # {element} Damage")
            .Where(s => IsElementId(s.Id, element))
            .Select(s => s.Id).Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal).ToArray());
        foreach (var element in Elements.Where(element => typed[element] > 0))
        {
            var excluded = Elements.Where(other => other != element).SelectMany(other => ids[other])
                .Distinct(StringComparer.Ordinal).ToArray();
            if (ValidExclusions(element, excluded))
                result.Add(new(element, typed[element], excluded));
        }
        return result;
    }

    public static bool ValidExclusions(ElementalDpsScope scope, IReadOnlyList<string> ids)
    {
        if (scope == ElementalDpsScope.Any) return ids.Count == 0;
        if (!Elements.Contains(scope) || ids.Count is < 2 or > 24 ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Count) return false;
        var others = Elements.Where(element => element != scope).ToArray();
        return ids.All(id => others.Any(element => IsElementId(id, element))) &&
            others.All(element => ids.Any(id => id == "explicit." + Hash(element)));
    }
}
