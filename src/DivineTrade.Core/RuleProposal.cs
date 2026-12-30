// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DivineTrade.Core;

public static class RuleProposal
{
    private const string Marker = "~~~json\n";
    private const string Target = "https://github.com/DivineTrade/Divine-Trade/issues/new?template=rule-proposal.md&title=";

    public static ExternalLink? Create(string shared)
    {
        var pack=JsonNode.Parse(shared)!;
        var rule=pack["rules"]!.AsArray().Single()!;
        string title=(string)rule["title"]!;
        string reason=(string)rule["reason"]!;
        string summary=(title+" — "+reason).ReplaceLineEndings(" ").Replace("~","-");
        using var doc=JsonDocument.Parse(shared);
        string credit=RuleCreator.Read(doc.RootElement).GetValueOrDefault((string?)rule["creatorId"]??"")?.DisplayName??"Anonymous";
        credit=credit.ReplaceLineEndings(" ").Replace("~","-");
        string body="Please review this DivineTrade rule. Contributor attribution is not authenticated.\n\n~~~text\n"+summary+"\nContributor: "+credit+
            "\n~~~\n\n<details><summary>Rule and contributor data</summary>\n\n"+
            Marker+pack.ToJsonString()+"\n~~~\n\n</details>";
        string url=Target+Uri.EscapeDataString("[Rule] "+title.ReplaceLineEndings(" ").Replace("@",""))+
            "&body="+Uri.EscapeDataString(body);
        var link=new ExternalLink(LinkKind.Proposal,url);
        return url.Length<=6000 && link.Allowed() ? link : null;
    }

    public static string ReadBody(string body)
    {
        if(body.Length>65536)throw new InvalidDataException("Proposal too large.");
        var parts=body.ReplaceLineEndings("\n").Split(Marker);
        if(parts.Length!=2)throw new InvalidDataException("Expected one rule attachment.");
        int end=parts[1].IndexOf("\n~~~",StringComparison.Ordinal);
        if(end<=0)throw new InvalidDataException("Incomplete rule attachment.");
        return parts[1][..end];
    }
}
