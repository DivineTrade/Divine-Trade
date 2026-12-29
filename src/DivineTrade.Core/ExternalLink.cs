// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;

namespace DivineTrade.Core;

public enum LinkKind { Creator, Guide, Wiki, Proposal, Trade, Economy }
public enum LinkResult { Blocked, Cancelled, Opened, Failed }

// A link's intended use is supplied by the UI. A URL valid for one use cannot opt into another.
public sealed record ExternalLink(LinkKind Kind,string Url,string? Platform=null)
{
    public bool RequiresConfirmation => Kind is LinkKind.Creator or LinkKind.Guide or LinkKind.Wiki or LinkKind.Proposal;

    public string Destination => Kind switch
    {
        LinkKind.Creator => $"{Platform} contributor profile",
        LinkKind.Guide => "strategy guide",
        LinkKind.Wiki => "PoE2 Wiki article",
        LinkKind.Proposal => "GitHub proposal form",
        LinkKind.Trade => "official PoE2 trade search",
        LinkKind.Economy => "poe.ninja economy page",
        _ => "external page"
    };

    public LinkResult Open(Func<ExternalLink,bool> confirm,Action<string> launch)
    {
        if(!Allowed())return LinkResult.Blocked;
        if(RequiresConfirmation && !confirm(this))return LinkResult.Cancelled;
        try { launch(Url);return LinkResult.Opened; }
        catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException
            or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { return LinkResult.Failed; }
    }

    private static bool Https(string? value,out Uri uri)
    {
        uri=null!;
        if(value is not {Length:>0 and <=8192} || !value.StartsWith("https://",StringComparison.OrdinalIgnoreCase) ||
            value.Any(c=>char.IsWhiteSpace(c) || char.IsControl(c) || c is '\\' or '"' or '<' or '>') ||
            !Uri.TryCreate(value,UriKind.Absolute,out var parsed) || parsed.Scheme!=Uri.UriSchemeHttps ||
            !parsed.IsDefaultPort || parsed.UserInfo.Length!=0)return false;
        int end=value.IndexOfAny(['/','?','#'],8);
        var authority=value[8..(end<0?value.Length:end)];
        if(!authority.Equals(parsed.Host,StringComparison.OrdinalIgnoreCase) &&
           !authority.Equals(parsed.Host+":443",StringComparison.OrdinalIgnoreCase))return false;
        uri=parsed;
        return true;
    }

    public bool Allowed()
    {
        if(!Https(Url,out var uri))return false;
        string host=uri.Host;
        string path=uri.AbsolutePath;
        // Check before URI normalization can remove traversal segments.
        var raw=Url[8..].Split('?','#')[0];
        for(int i=0;i<raw.Length;i++)
            if(raw[i]=='%' && !Uri.IsHexEncoding(raw,i))return false;
        var decoded=Uri.UnescapeDataString(raw);
        if(decoded.Any(c=>char.IsControl(c) || c is '\\' or '?' or '#' or '\uFFFD') ||
            decoded.Split('/').Any(s=>s is "." or "..") || decoded.Contains("//") ||
            raw.Contains("%2f",StringComparison.OrdinalIgnoreCase) ||
            Regex.IsMatch(decoded,@"%[a-fA-F0-9]{2}"))return false;
        bool plain=uri.Query.Length==0 && uri.Fragment.Length==0;
        var parts=path.Split('/');
        return Kind switch
        {
            LinkKind.Creator => plain && Url.Length<=200 && CreatorPath(Platform,host,path),
            LinkKind.Wiki => Url.Length<=2048 && host is "www.poe2wiki.net" or "poe2wiki.net" &&
                uri.Query.Length==0 && path.StartsWith("/wiki/",StringComparison.Ordinal) &&
                Article(Uri.UnescapeDataString(path[6..])) && !Uri.UnescapeDataString(uri.Fragment).Any(char.IsControl),
            LinkKind.Guide => Url.Length<=500 && Guide(uri),
            LinkKind.Proposal => host=="github.com" && (uri.Query=="?template=community-rule.yml" ||
                path=="/DivineTrade/Divine-Trade/issues/new" && Regex.IsMatch(uri.Query,@"\A\?template=rule-proposal\.md&title=[A-Za-z0-9._~%-]+&body=[A-Za-z0-9._~%-]+\z")) &&
                uri.Fragment.Length==0 && Regex.IsMatch(path,@"\A/[A-Za-z0-9_-]+/[A-Za-z0-9_.-]+/issues/new\z"),
            LinkKind.Trade => plain && parts.Length==6 && parts[2]=="search" && parts[3]=="poe2" &&
                ((host=="pathofexile2.com" && parts[1]=="trade") ||
                 (host=="www.pathofexile.com" && parts[1]=="trade2")) &&
                TradeLeagueOptions.IsValidName(Uri.UnescapeDataString(parts[4])) &&
                TradePricingClient.ValidSearchId(Uri.UnescapeDataString(parts[5])),
            LinkKind.Economy => plain && host=="poe.ninja" && parts.Length is 5 or 6 &&
                parts[1]=="poe2" && parts[2]=="economy" && TradeLeagueOptions.IsValidName(Uri.UnescapeDataString(parts[3])) &&
                parts.Skip(4).All(p=>p.Length>0 && p.All(c=>char.IsAsciiLetterOrDigit(c)||c=='-')),
            _ => false
        };
    }

    private static bool Article(string title) => !string.IsNullOrWhiteSpace(title) &&
        title.Any(char.IsLetterOrDigit) && !title.Contains(':') && !title.EndsWith('/');

    private static bool Guide(Uri uri)
    {
        string path=uri.AbsolutePath;
        if(Uri.UnescapeDataString(uri.Query+uri.Fragment).Any(char.IsControl))return false;
        return uri.Host switch
        {
            "youtube.com" or "www.youtube.com" => path=="/watch"
                ? uri.Query.TrimStart('?').Split('&').Any(p=>Regex.IsMatch(p,@"\Av=[a-zA-Z0-9_-]+\z"))
                : Regex.IsMatch(path,@"\A/(?:shorts|live|embed)/[a-zA-Z0-9_-]+/?\z"),
            "youtu.be" => Regex.IsMatch(path,@"\A/[a-zA-Z0-9_-]+/?\z"),
            "maxroll.gg" or "www.maxroll.gg" => path.StartsWith("/poe2/",StringComparison.Ordinal) && path.Length>6,
            _ => false
        };
    }

    private static bool CreatorPath(string? platform,string host,string path)
    {
        return platform switch
        {
            "YouTube" when host is "youtube.com" or "www.youtube.com" or "m.youtube.com" =>
                Regex.IsMatch(path,@"\A/(?:@|c/|channel/|user/)[a-zA-Z0-9._-]+/?\z",RegexOptions.CultureInvariant)
                && !path.TrimEnd('/').EndsWith('.'),
            "YouTube" when host=="youtu.be" =>
                Regex.IsMatch(path,@"\A/[a-zA-Z0-9_-]{11}/?\z",RegexOptions.CultureInvariant),
            "Twitch" when host is "twitch.tv" or "www.twitch.tv" or "m.twitch.tv" =>
                Regex.IsMatch(path,@"\A/[a-zA-Z0-9_]+/?\z",RegexOptions.CultureInvariant),
            "X" when host is "x.com" or "www.x.com" or "twitter.com" or "www.twitter.com" =>
                Regex.IsMatch(path,@"\A/[a-zA-Z0-9_]+/?\z",RegexOptions.CultureInvariant),
            "Patreon" when host is "patreon.com" or "www.patreon.com" =>
                Regex.IsMatch(path,@"\A/(?:c/)?[a-zA-Z0-9_-]+/?\z",RegexOptions.CultureInvariant),
            _=>false
        };
    }

}
