// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DivineTrade.Core;

public static class RuleText
{
    public const int ExplanationLimit=400;
    public const int RecipeLimit=600;
    // The single-line representation expands each newline to " | ".
    public const int StoredReasonLimit=3*(ExplanationLimit+RecipeLimit)+4;
    public static string? LengthError(string reason,string category)
    {
        var (intro,steps)=Recipe(reason,category);
        if(intro.Length>ExplanationLimit)return $"Explanation exceeds {ExplanationLimit} characters.";
        if(steps.Length>RecipeLimit)return $"Crafting recipe exceeds {RecipeLimit} characters.";
        return null;
    }

    // Keep schema 2 explanations single-line for older clients.
    public static string EditorLines(string reason)=>reason.Replace(" | ","\n");
    public static string StoreLines(string text)=>string.Join(" | ",
        text.ReplaceLineEndings("\n").Replace('\t',' ').Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries));

    public static (string Intro,string Steps) Recipe(string reason,string category)
    {
        var text=EditorLines(reason).ReplaceLineEndings("\n").Trim();
        if(category!="crafting-base")return (text,"");
        if(text.StartsWith("|| ",StringComparison.Ordinal))return ("",text[3..]);
        var parts=text.Split(" || ",2);
        if(parts.Length==2)return (parts[0],parts[1]);
        var first=Regex.Match(text,@"(?m)^\s*1[.)]\s+");
        if(!first.Success)return (text,"");
        var intro=text[..first.Index].Trim();
        if(intro is "Sell as is, or craft at your own risk:" or "Sell as is, or try the following craft." or
            "Sell as is, or if you want to craft the item you may want to try:")intro="";
        return (intro,text[first.Index..].Trim());
    }
    public static string CombineRecipe(string intro,string steps)
    {
        var pasted=Recipe(steps,"crafting-base");
        if(pasted.Intro.Length==0 && pasted.Steps.Length>0)steps=pasted.Steps;
        var a=StoreLines(intro.Trim());
        var b=StoreLines(steps.Trim());
        if(b.Length==0)return a;
        if(a.Length==0)return Regex.IsMatch(b,@"^1[.)]\s+")?b:"|| "+b;
        return a+" || "+b;
    }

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
