// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.Json;

namespace DivineTrade.Core;

// Local, manually imported, league-specific comparison data. No external
// service access, credentials, background refresh or guessed exchange rates.
public sealed record CurrencyRateSnapshot(string League,DateTimeOffset ObservedAtUtc,string Source,
    IReadOnlyDictionary<string,decimal> ExaltedPerCurrency)
{
    public static readonly TimeSpan MaximumAge=TimeSpan.FromHours(24);
    private static readonly HashSet<string> Allowed=new(StringComparer.Ordinal)
        {"exalted","divine","chaos","regal","transmute","augmentation","alchemy","annul","mirror","vaal","chance","regret"};

    public static CurrencyRateSnapshot Parse(string json,string league,DateTimeOffset now)
    {
        if(json.Length>64_000) throw new InvalidDataException("Currency snapshot too large.");
        using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=8});
        var root=doc.RootElement;
        if(root.ValueKind!=JsonValueKind.Object || root.EnumerateObject().Select(p=>p.Name).Distinct().Count()!=root.EnumerateObject().Count())
            throw new InvalidDataException("Invalid snapshot.");
        if(!root.TryGetProperty("league",out var l)||l.ValueKind!=JsonValueKind.String||l.GetString()!=league)
            throw new InvalidDataException("Snapshot belongs to another league.");
        if(!root.TryGetProperty("observedAtUtc",out var t)||t.ValueKind!=JsonValueKind.String||
            !t.TryGetDateTimeOffset(out var observed)||observed>now||now-observed>MaximumAge)
            throw new InvalidDataException("Snapshot missing, stale or future-dated (maximum age 24 h).");
        if(!root.TryGetProperty("source",out var s)||s.ValueKind!=JsonValueKind.String||
            s.GetString() is not {Length:>0 and <=120} source||source.Any(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==UnicodeCategory.Format))
            throw new InvalidDataException("Snapshot source required.");
        if(!root.TryGetProperty("exaltedPerCurrency",out var values)||values.ValueKind!=JsonValueKind.Object)
            throw new InvalidDataException("Missing currency rates.");
        var rates=new Dictionary<string,decimal>(StringComparer.Ordinal){{"exalted",1m}};
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var p in values.EnumerateObject())
        {
            if(!Allowed.Contains(p.Name)||!seen.Add(p.Name)||p.Value.ValueKind!=JsonValueKind.Number||
                !p.Value.TryGetDecimal(out var rate)||rate is <=0 or >1_000_000_000m||
                p.Name=="exalted"&&rate!=1m) throw new InvalidDataException("Invalid or duplicate currency rate.");
            rates[p.Name]=rate;
        }
        if(rates.Count<2)throw new InvalidDataException("At least one comparison rate required.");
        return new(league,observed,source,rates);
    }
    public decimal? ConvertToExalted(PricingListing listing,string league,DateTimeOffset now)
    {
        if(League!=league||ObservedAtUtc>now||now-ObservedAtUtc>MaximumAge||
            !ExaltedPerCurrency.TryGetValue(listing.Currency,out var rate)||rate<=0||listing.Amount<=0) return null;
        try { return listing.Amount*rate; } catch(OverflowException){return null;}
    }
    public string Description => Source+" · "+ObservedAtUtc.ToLocalTime().ToString("g",CultureInfo.CurrentCulture)+" · "+League;
}
