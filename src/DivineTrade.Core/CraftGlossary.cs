// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using System.Text.RegularExpressions;
namespace DivineTrade.Core;

public sealed record CraftTerm(string Name,string Group,string Effect,string? MarketCategory=null,string? Icon=null);
public static class CraftGlossary
{
    static readonly Dictionary<string,CraftTerm> Entries=Load();
    static readonly Dictionary<string,CraftTerm[]> Index=Entries.Values
        .SelectMany(t=>t.Name.StartsWith("Omen of ",StringComparison.Ordinal) && t.Name.Split(' ').Length>=4
            ? new[]{t,t with {Name=t.Name[8..]}}:new[]{t})
        .GroupBy(t=>t.Name.Split(' ')[0],StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g=>g.Key,g=>g.OrderByDescending(t=>t.Name.Length).ToArray(),StringComparer.OrdinalIgnoreCase);
    static Dictionary<string,CraftTerm> Load()
    {
        using var input=typeof(CraftGlossary).Assembly.GetManifestResourceStream("crafting-materials.json")!;
        var map=JsonSerializer.Deserialize<CraftTerm[]>(input)!.ToDictionary(t=>t.Name,StringComparer.OrdinalIgnoreCase);
        foreach(var n in GameCatalogs.Default.BundledUniqueNames)map.TryAdd(n,new(n,"Unique",""));
        foreach(var n in GameCatalogs.Default.Bases.Bases())map.TryAdd(n,new(n,"Base",""));
        return map;
    }
    internal static string? MarketCategory(string name)=>Entries.GetValueOrDefault(name)?.MarketCategory;

    public static IEnumerable<CraftTerm> Search(string query)
    {
        var words=query.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        return Entries.Values.Where(t=>words.All(w=>t.Name.Contains(w,StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(t=>t.Name.StartsWith(query,StringComparison.OrdinalIgnoreCase))
            .ThenBy(t=>t.Group is "Base" or "Unique").ThenBy(t=>t.Name.Length).ThenBy(t=>t.Name,StringComparer.Ordinal);
    }
    public static IEnumerable<(int Start,int Length,CraftTerm Term)> Recognize(string value)
    {
        var text=value.Replace('’','\'');
        int end=0;
        foreach(Match m in Regex.Matches(text,@"[\p{L}\p{N}'-]+"))
        {
            if(m.Index<end || !Index.TryGetValue(m.Value,out var choices))continue;
            foreach(var t in choices)
            {
                int next=m.Index+t.Name.Length;
                if(!text.AsSpan(m.Index).StartsWith(t.Name,StringComparison.OrdinalIgnoreCase) ||
                    next<text.Length && char.IsLetterOrDigit(text[next]))continue;
                if(t.Group is "Base" or "Unique" && !t.Name.Contains(' ') && !text.AsSpan(m.Index).StartsWith(t.Name,StringComparison.Ordinal))continue;
                var term=Entries.TryGetValue(t.Name,out var item)?item:Entries["Omen of "+t.Name];
                yield return(m.Index,t.Name.Length,term);
                end=next;
                break;
            }
        }
    }
}
