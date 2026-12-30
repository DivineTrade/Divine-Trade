// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DivineTrade.Core;

public static class RuleText
{
    public static (string Reason,string Context,string Credit) HighlightCopy(HighlightMatch match)
    {
        var category=HighlightCategories.Find(match.Category);
        string reason=match.Reason.Trim();
        if(reason.Length==0)reason=match.Label;
        if(match.Category=="chancing-base" && !reason.Contains("](") && Target(reason) is {Length:>0 and <=100} target)
            reason=Chance(target);
        if(match.Category=="chancing-base")reason=ChanceDescription(reason);
        string context=category==null?"":category.Label+" · "+category.Info;
        // A pack is a source, never evidence of a creator's identity.
        int separator=match.Pack.LastIndexOf(" · ",StringComparison.Ordinal);
        string pack=(separator>0?match.Pack[..separator]:match.Pack).Trim();
        return (reason,context,match.Creator is {} creator?"Attributed to "+creator.Name:pack.Length==0?"":"Rule pack · "+pack);
    }

    private const string ChanceAdvice="Compare the price of selling the base with the cost and risk of chancing it.";
    public static string ChanceDescription(string reason) =>
        string.IsNullOrWhiteSpace(reason) || reason.EndsWith(ChanceAdvice,StringComparison.Ordinal) ||
        (reason.StartsWith(Prefix,StringComparison.OrdinalIgnoreCase) && reason.Contains("). ",StringComparison.Ordinal))
            ? reason : reason.TrimEnd()+"\n"+ChanceAdvice;

    const string Prefix="Chance base for ";
    public static string Chance(string item)=>Prefix+"["+item+"](https://www.poe2wiki.net/wiki/"+
        Uri.EscapeDataString(item.Replace(' ','_'))+")";
    public static string Target(string reason)
    {
        if(!reason.StartsWith(Prefix,StringComparison.OrdinalIgnoreCase))return "";
        var text=reason[Prefix.Length..];
        return text.Split("](")[0].TrimStart('[').Split(" https://")[0].TrimEnd(' ','.');
    }
    public static bool Allowed(string url)=>new ExternalLink(LinkKind.Wiki,url).Allowed();

    public static IEnumerable<(string Text,string? Url,bool Blocked)> ParseLinks(string value)
    {
        int start=0;
        foreach(Match m in Regex.Matches(value,@"\[([^\[\]\r\n]+)\]\(([^()\r\n]*(?:\([^()\r\n]*\)[^()\r\n]*)*)\)",RegexOptions.NonBacktracking))
        {
            if(m.Index>start)yield return(value[start..m.Index],null,false);
            var url=m.Groups[2].Value;
            if(Allowed(url))yield return(m.Groups[1].Value,url,false);
            else yield return(m.Value,null,true);
            start=m.Index+m.Length;
        }
        if(start<value.Length)yield return(value[start..],null,false);
    }

    public static IEnumerable<(string Text,string? Url)> Parts(string value) =>
        ParseLinks(value).Select(p=>(p.Text,p.Url));

    public static string Name(JsonObject rule, TradeStatCatalog? catalog)
    {
        var when=rule["when"] as JsonObject;
        if(when==null)return "";
        var nodes=RuleOperators.Descendants(when,positiveOnly:true).ToArray();
        string Pick(string key)=>nodes.Select(n=>n[key] as JsonArray).FirstOrDefault(a=>a?.Count==1)?[0]?.ToString()??"";
        var basis=new[]{Pick("uniqueName"),Pick("baseType"),Pick("itemClass")}.FirstOrDefault(x=>x.Length>0);
        var head=basis ?? Pick("rarity");
        var mods=nodes.Where(n=>n["tradeStat"] is JsonObject)
            .Select(n=>TradeStatCatalog.DisplayTextForId(catalog,n["tradeStat"]!["id"]?.ToString()??"")+
                (n["tradeStat"]!["min"] is {} min?" ≥ "+min:n["tradeStat"]!["max"] is {} max?" ≤ "+max:""))
            .Where(s=>s.Length>0).Distinct().ToArray();
        var name=head;
        if(mods.Length>0)
            name+=(head.Length>0?" · ":"")+mods[0]+(mods.Length>1?$" +{mods.Length-1}":"");
        if(name.Length==0)
            name=HighlightCategories.Find(rule["category"]?.ToString()??"")?.Label??"New rule";
        return name.Length<=120?name:name[..119].TrimEnd()+"…";
    }
}
