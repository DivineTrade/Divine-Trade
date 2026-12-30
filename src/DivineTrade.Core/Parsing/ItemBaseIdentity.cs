// SPDX-License-Identifier: GPL-3.0-only
namespace DivineTrade.Core;

// Exact base names are independent of the display name. Advanced affix
// names provide stronger evidence than guessing a word within a magic name.
internal static class ItemBaseIdentity
{
    internal static string? AdvancedMagicBase(ParsedItem item)
    {
        if (!item.Rarity.Equals("Magic", StringComparison.OrdinalIgnoreCase) ||
            item.States.Contains("Unidentified", StringComparer.OrdinalIgnoreCase)) return null;
        var affixes = item.Modifiers.Where(g => g.Kind is ModifierKind.Prefix or ModifierKind.Suffix).ToArray();
        if (affixes.Length == 0 || affixes.Count(g => g.Kind == ModifierKind.Prefix) > 1 ||
            affixes.Count(g => g.Kind == ModifierKind.Suffix) > 1 ||
            item.Modifiers.Any(g => g.Kind is ModifierKind.Unknown or ModifierKind.Explicit or ModifierKind.Crafted))
            return null;
        var name = item.Name.Trim();
        foreach (var affix in affixes)
        {
            if (!affix.IsAdvanced || string.IsNullOrWhiteSpace(affix.Name)) return null;
            var affixName = affix.Name.Trim();
            if (affix.Kind == ModifierKind.Prefix)
            {
                var prefix = affixName + " ";
                if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
                name = name[prefix.Length..];
            }
            else
            {
                var suffix = " " + affixName;
                if (!name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return null;
                name = name[..^suffix.Length];
            }
        }
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    internal static string? Resolve(ParsedItem item, CommunityBaseCatalog? catalog)
    {
        bool magic = item.Rarity.Equals("Magic", StringComparison.OrdinalIgnoreCase);
        var candidate = magic ? AdvancedMagicBase(item) : item.BaseType;
        if (magic && catalog is not null && (EndgamePricing.IsTablet(item) || EndgamePricing.IsWaystone(item) || EndgamePricing.IsRelic(item)))
        {
            string category = EndgamePricing.IsTablet(item) ? "Precursor Tablets" : EndgamePricing.IsWaystone(item) ? "Waystones" : item.ItemClass;
            var known = catalog.Bases(category);
            if (candidate is not null && known.Contains(candidate, StringComparer.OrdinalIgnoreCase))
                return known.Single(b => b.Equals(candidate, StringComparison.OrdinalIgnoreCase));
            // Rolled endgame names contain a catalogued full base token.
            // Require one distinct full token, never a partial word or a guess.
            var hits = known.Where(b => System.Text.RegularExpressions.Regex.IsMatch(item.Name,
                @"(?<!\S)" + System.Text.RegularExpressions.Regex.Escape(b) + @"(?!\S)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)).Take(2).ToArray();
            if (hits.Length == 1) return hits[0];
        }
        if (string.IsNullOrWhiteSpace(candidate)) return null;
        // Exact clipboard base, or anchored affix decomposition. If a
        // catalog is installed, also require an exact class/base match for magic.
        if (!magic || catalog is null) return candidate;
        var bases = catalog.Bases(string.IsNullOrEmpty(item.ItemClass) ? null : item.ItemClass);
        var exact = bases.SingleOrDefault(b => b.Equals(candidate, StringComparison.OrdinalIgnoreCase));
        if (exact != null || !candidate.StartsWith(BaseItemSearch.ExceptionalPrefix,StringComparison.OrdinalIgnoreCase))
            return exact;
        // The catalog can list only the underlying family. Preserve the tier for base defaults.
        var family = candidate[BaseItemSearch.ExceptionalPrefix.Length..];
        var knownFamily = bases.SingleOrDefault(b => b.Equals(family,StringComparison.OrdinalIgnoreCase));
        return knownFamily == null ? null : BaseItemSearch.ExceptionalPrefix + knownFamily;
    }

    internal static string? ResolveClass(string baseType, CommunityBaseCatalog catalog)
    {
        var classes = catalog.Categories.Where(c => catalog.Bases(c)
            .Contains(baseType, StringComparer.OrdinalIgnoreCase)).Take(2).ToArray();
        return classes.Length == 1 ? classes[0] : null;
    }
}
