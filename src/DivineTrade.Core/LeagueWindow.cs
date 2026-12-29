// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.Json;

namespace DivineTrade.Core;

public sealed record LeagueWindow(string League,DateTimeOffset? Start,int? Days)
{
    public bool Applies(string? league,DateTimeOffset now) =>
        string.Equals(League,league,StringComparison.OrdinalIgnoreCase) &&
        (Start is not {} start || (now>=start && (now-start).TotalDays<Days));

    public static LeagueWindow? Read(JsonElement entry)
    {
        if(!entry.TryGetProperty("validity",out var value))return null;
        if(value.ValueKind!=JsonValueKind.Object || value.EnumerateObject().Any(x=>x.Name is not ("league" or "startUtc" or "days")) ||
           !value.TryGetProperty("league",out var name) || name.ValueKind!=JsonValueKind.String ||
           name.GetString() is not {Length:>0 and <=120} league || league.Trim()!=league || league.Any(char.IsControl))
            throw new InvalidDataException("Choose a valid league.");
        if(!value.TryGetProperty("days",out var days) && !value.TryGetProperty("startUtc",out _))return new(league,null,null);
        if(days.ValueKind!=JsonValueKind.Number || !days.TryGetInt32(out int n) || n is <1 or >365 ||
           !value.TryGetProperty("startUtc",out var date) || date.ValueKind!=JsonValueKind.String ||
           !DateTimeOffset.TryParseExact(date.GetString(),"yyyy-MM-dd'T'HH:mm:00'Z'",CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out var start))
            throw new InvalidDataException("Enter league start in UTC (yyyy-MM-dd HH:mm) and 1–365 days.");
        return new(league,start,n);
    }
}
