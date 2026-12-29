// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;
namespace DivineTrade.Core;

internal sealed record ParsedBody(IReadOnlyList<ItemProperty> Properties, IReadOnlyList<ItemSection> OtherSections, IReadOnlyList<string> States);
internal sealed class PropertyParser(ClipboardSchema schema)
{
    private readonly HashSet<string> _labels = new(schema.PropertyLabels.Concat(schema.Roles.Values.SelectMany(x => x)), StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _states = new(schema.StateLines, StringComparer.OrdinalIgnoreCase);
    // Flask properties have no colon. Match the entire line only before the
    // modifier area and preserve both the locale and the augmented marker.
    private const string Amount=@"[0-9]+(?:[.,][0-9]+)?(?: \(augmented\))?";
    private static readonly Regex FlaskProperty=new(
        @"^(?:Recovers "+Amount+@" (?:Life|Mana) over "+Amount+@" Seconds?|Consumes "+Amount+
        @" of "+Amount+@" Charges? on use|Currently has "+Amount+@" Charges?)$",
        RegexOptions.IgnoreCase|RegexOptions.NonBacktracking|RegexOptions.CultureInvariant);

    internal ParsedBody Parse(IEnumerable<ItemSection> sections,string itemClass)
    {
        var properties = new List<ItemProperty>();
        var other = new List<ItemSection>();
        var states = new List<string>();
        bool advancedBodyStarted = false;
        foreach (var section in sections)
        {
            if (section.Lines.Count == 0) continue;
            if (section.Lines.All(_states.Contains)) { states.AddRange(section.Lines); continue; }
            // An unknown block alone is not proof that the property area ended.
            // A brace header is a stronger boundary: never promote its body to properties.
            if (section.Lines.Any(ModifierParser.IsHeader)) advancedBodyStarted = true;
            var lines=section.Lines;
            if(!advancedBodyStarted && itemClass is ("Life Flasks" or "Mana Flasks"))
            {
                var remaining=new List<string>();
                foreach(var line in lines)
                {
                    if(!FlaskProperty.IsMatch(line)){remaining.Add(line);continue;}
                    int split=line.StartsWith("Currently has ",StringComparison.OrdinalIgnoreCase)?13:line.IndexOf(' ');
                    properties.Add(new(line[..split],line[(split+1)..]));
                }
                lines=remaining;
                if(lines.Count==0)continue;
            }
            var parsed = lines.Select(ClipboardTokenizer.SplitProperty).ToArray();
            bool propertyBlock = !advancedBodyStarted && parsed.Any(p => p is not null && _labels.Contains(p.Label));
            if (!propertyBlock) { other.Add(section with { Lines=lines }); continue; }
            var unclassified = new List<string>();
            for (int i = 0; i < lines.Count; i++)
            {
                if (parsed[i] is { } p) properties.Add(p); // preserve new labels within known blocks
                else if (_states.Contains(lines[i])) states.Add(lines[i]);
                else unclassified.Add(lines[i]);
            }
            if (unclassified.Count > 0) other.Add(new(section.Number, unclassified));
        }
        return new(properties.ToArray(), other.ToArray(), states.ToArray());
    }
}
