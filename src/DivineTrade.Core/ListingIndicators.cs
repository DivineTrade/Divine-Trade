// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.RegularExpressions;

namespace DivineTrade.Core;

public enum ListingAvailability { Unknown, Online, Afk, Offline }
public enum ListingPriceOrigin { Unknown, Individual, Stash }

public static class ListingIndicators
{
    public static ListingAvailability Availability(string status) => status.ToLowerInvariant() switch
    {
        "online"=>ListingAvailability.Online,"afk"=>ListingAvailability.Afk,"offline"=>ListingAvailability.Offline,
        _=>ListingAvailability.Unknown
    };
    // Only mark a stash price if the actual returned stash price tag agrees
    // with the returned amount/currency, and the item has no individual note.
    // ~price by itself is not evidence that the listing came from a dump tab.
    public static ListingPriceOrigin Origin(string note,string stashName,decimal amount,string currency)
    {
        bool Matches(string text)
        {
            var m=Regex.Match(text.Trim(),@"^~(?:price|b/o) ([0-9]+(?:\.[0-9]+)?) ([a-z0-9_-]+)$",
                RegexOptions.CultureInvariant|RegexOptions.IgnoreCase);
            return m.Success&&decimal.TryParse(m.Groups[1].Value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var n)
                &&n==amount&&m.Groups[2].Value.Equals(currency,StringComparison.OrdinalIgnoreCase);
        }
        if(Matches(note))return ListingPriceOrigin.Individual;
        if(note.Length==0&&Matches(stashName))return ListingPriceOrigin.Stash;
        return ListingPriceOrigin.Unknown;
    }
}
