// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DivineTrade.Core;

public enum PricingStatus { Success, NoResults, Partial, QueryTooComplex, Busy, Cooldown, Denied, Unavailable, InvalidQuery }
public sealed record PricingListing(string Id, string Name, string BaseType, decimal Amount, string Currency,
    string Seller, int? ItemLevel, IReadOnlyList<string> Properties, IReadOnlyList<string> Mods, string ListingType)
{
    public DateTimeOffset? ListedAt { get; init; }
    public int? StackSize { get; init; }
    public int? SocketCount { get; init; }
    public ListingAvailability Availability { get; init; }
    public ListingPriceOrigin PriceOrigin { get; init; }
}
public sealed record PricingResult(PricingStatus Status, string Message, int Total, IReadOnlyList<PricingListing> Listings,
    string? BrowserUrl = null, DateTimeOffset? ObservedAt = null, bool Cached = false)
{
    public DateTimeOffset? RetryNotBefore { get; init; }
}

// Independent, deliberately bounded experimental client. No startup or background traffic.
// A single instance per application owns the cache and limiter across all items.
public sealed class TradePricingClient : IDisposable
{
    public const int MaximumListings = 10;
    private const int MaxBodyBytes = 2 * 1024 * 1024;
    private const string Origin = "https://www.pathofexile.com";
    private readonly HttpClient _http;
    private readonly TimeProvider _clock;
    private readonly TradeRequestBudget _budget;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _sync = new();
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(5);
    private const int CacheCapacity = 64;
    private readonly List<(string Key, PricingResult Result)> _cache = new();
    // Separate search-ID cache: a paused or failed detail fetch does not
    // require another search POST for the same query.
    private sealed record SearchSnapshot(string Id, int Total, string[] Ids, string Url, DateTimeOffset At);
    private readonly List<(string Key, SearchSnapshot Snapshot)> _searchCache = new();
    private bool _disposed;

    public TradePricingClient(string? budgetPath = null) : this(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false, UseProxy = false,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli
    }, TimeProvider.System, budgetPath) { }

    // Injection for offline tests only; the app always uses the hardened constructor above.
    public TradePricingClient(HttpMessageHandler handler, TimeProvider clock, string? budgetPath = null)
    {
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(18) };
        _clock = clock; _budget = new TradeRequestBudget(clock, budgetPath);
    }
    private bool Active() { lock (_sync) return !_disposed; }
    private static PricingResult Fail(PricingStatus status, string message, int total = 0, string? url = null) => new(status, message, total, Array.Empty<PricingListing>(), url);

    public async Task<PricingResult> SearchAsync(TradeDraft draft, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        TradeLink link;
        try { link = TradeFilters.Build(draft); }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException)
        { return Fail(PricingStatus.InvalidQuery, "Invalid selected filters. Review the search preview."); }
        // Do not run broad or empty searches accidentally. Existing browser link stays available.
        if (!draft.Choices.Any(c => c.Selected) && draft.Extra.Count == 0)
            return Fail(PricingStatus.InvalidQuery, "Select at least one item or stat filter.");
        if (!await _gate.WaitAsync(0, cancellationToken).ConfigureAwait(false)) return Fail(PricingStatus.Busy, "Another search is still running.");
        string? browserUrl = null;
        var total = 0;
        try
        {
            string key = draft.League + "\n" + CanonicalQuery(link.Json);
            SearchSnapshot? snapshot;
            lock (_sync)
            {
                if (_disposed) return Fail(PricingStatus.Unavailable, "Trade client is closed.");
                var now = _clock.GetUtcNow();
                _cache.RemoveAll(e => e.Result.ObservedAt is not { } at || !Fresh(at, now));
                _searchCache.RemoveAll(e => !Fresh(e.Snapshot.At, now));
                var hit = _cache.FirstOrDefault(e => e.Key == key);
                if (hit.Result is not null)
                {
                    _cache.Remove(hit); _cache.Insert(0, hit);
                    return hit.Result with { Cached = true };
                }
                var existing = _searchCache.FirstOrDefault(e => e.Key == key);
                snapshot = existing.Snapshot;
                if (snapshot is not null) { _searchCache.Remove(existing); _searchCache.Insert(0, existing); }
            }
            bool reusedSearch = snapshot is not null;
            string league = Uri.EscapeDataString(draft.League);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            if (snapshot is null)
            {
                var searchWait = new[]{_budget.Wait(true),_budget.Wait(false)}.Max();
                if(searchWait.TotalMilliseconds is >0 && searchWait.TotalMilliseconds<TradeRequestBudget.QueueThresholdMs && _clock==TimeProvider.System)
                {
                    await Task.Delay(searchWait,timeout.Token).ConfigureAwait(false);
                    searchWait=new[]{_budget.Wait(true),_budget.Wait(false)}.Max();
                }
                if (searchWait > TimeSpan.Zero) return Cooldown(searchWait);
                string payload = "{\"query\":" + link.Json + ",\"sort\":{\"price\":\"asc\"}}";
                using var search = await SendAsync(HttpMethod.Post, $"/api/trade2/search/poe2/{league}", payload, true, timeout.Token).ConfigureAwait(false);
                var searchError = await CheckResponseAsync(search, timeout.Token).ConfigureAwait(false);
                if (searchError is not null) return searchError;
                using var result = await ReadJsonAsync(search, timeout.Token).ConfigureAwait(false);
                var root = result.RootElement;
                string searchId = GetString(root, "id", 6001);
                if (!ValidSearchId(searchId) || !Property(root, "total").TryGetInt32Safe(out total) || total < 0 || Property(root, "result").ValueKind != JsonValueKind.Array)
                    return Fail(PricingStatus.Unavailable, "Unexpected search response. Use Trade ↗.");
                browserUrl = Origin + "/trade2/search/poe2/" + league + "/" + Uri.EscapeDataString(searchId);
                var searchIds = Property(root, "result").EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String)
                    .Select(e => e.GetString() ?? "").Where(ValidId).Distinct(StringComparer.Ordinal).Take(MaximumListings).ToArray();
                if (total == 0) return Remember(key, new(PricingStatus.NoResults, "No matching listings.", total, [], browserUrl, _clock.GetUtcNow()));
                if (searchIds.Length == 0) return Fail(PricingStatus.Partial, "Search returned no usable listing IDs. Open the search in your browser.", total, browserUrl);
                timeout.Token.ThrowIfCancellationRequested();
                snapshot = new(searchId, total, searchIds, browserUrl, _clock.GetUtcNow());
                lock (_sync)
                {
                    if (!Active()) return Fail(PricingStatus.Unavailable, "Trade client is closed.");
                    _searchCache.RemoveAll(e => e.Key == key);
                    _searchCache.Insert(0, (key, snapshot));
                    if (_searchCache.Count > CacheCapacity) _searchCache.RemoveAt(_searchCache.Count - 1);
                }
            }
            browserUrl = snapshot.Url;
            total = snapshot.Total;
            string id = snapshot.Id;
            var ids = snapshot.Ids;
            timeout.Token.ThrowIfCancellationRequested();
            if (!Active()) return Fail(PricingStatus.Unavailable, "Trade client is closed.");
            var wait = _budget.Wait(search: false);
            if (wait > TimeSpan.Zero) return reusedSearch
                ? Cooldown(wait) with { Total = total, BrowserUrl = browserUrl }
                : Fail(PricingStatus.Partial, $"Search found listings; details paused by rate limit ({Seconds(wait)} s).", total, browserUrl)
                    with { RetryNotBefore = RetryDeadline(wait) };
            using var fetch = await SendAsync(HttpMethod.Get, "/api/trade2/fetch/" + string.Join(",", ids) + "?query=" + Uri.EscapeDataString(id) + "&realm=poe2", null, false, timeout.Token).ConfigureAwait(false);
            var error = await CheckResponseAsync(fetch, timeout.Token).ConfigureAwait(false);
            if (error is not null)
            {
                if (fetch.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound)
                    lock (_sync) { if (Active()) _searchCache.RemoveAll(e => e.Key == key); }
                return error with { Total = total, BrowserUrl = browserUrl };
            }
            using var details = await ReadJsonAsync(fetch, timeout.Token).ConfigureAwait(false);
            if (Property(details.RootElement, "result").ValueKind != JsonValueKind.Array)
                return Fail(PricingStatus.Partial, "Could not read listing details. Use the existing browser search.", total, browserUrl);
            var listings = ReadListings(details.RootElement, ids);
            timeout.Token.ThrowIfCancellationRequested();
            if (!Active()) return Fail(PricingStatus.Unavailable, "Trade client is closed.");
            if (listings.Count == 0)
                return Remember(key, new(PricingStatus.Partial, "No priced listings available in this batch (possibly sold).", total, [], browserUrl, snapshot.At));
            return Remember(key, new(PricingStatus.Success, $"{listings.Count} priced listings from the first {ids.Length} results · price ascending", total, listings, browserUrl, snapshot.At));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { return Fail(browserUrl is null ? PricingStatus.Unavailable : PricingStatus.Partial, "Request cancelled or timed out. No automatic retry.", total, browserUrl); }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or InvalidDataException or ArgumentException or ObjectDisposedException)
        { return Fail(browserUrl is null ? PricingStatus.Unavailable : PricingStatus.Partial, "Trade service unavailable or response invalid. Use Trade ↗; no automatic retry.", total, browserUrl); }
        finally { _gate.Release(); }
    }

    private static bool Fresh(DateTimeOffset at, DateTimeOffset now) => at <= now && now - at < CacheLifetime;

    // Like EE2's object-keyed cache, ignore serialization order of JSON
    // properties. Preserve array ordering and every query value.
    public static string CanonicalQuery(string json)
    {
        using var doc = JsonDocument.Parse(json);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer)) Write(doc.RootElement, writer);
        return Encoding.UTF8.GetString(buffer.ToArray());

        static void Write(JsonElement element, Utf8JsonWriter writer)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                writer.WriteStartObject();
                foreach (var field in element.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                { writer.WritePropertyName(field.Name); Write(field.Value, writer); }
                writer.WriteEndObject();
            }
            else if (element.ValueKind == JsonValueKind.Array)
            {
                writer.WriteStartArray();
                foreach (var child in element.EnumerateArray()) Write(child, writer);
                writer.WriteEndArray();
            }
            else element.WriteTo(writer);
        }
    }

    private PricingResult Remember(string key, PricingResult result)
    {
        lock (_sync)
        {
            if (!Active()) return Fail(PricingStatus.Unavailable, "Trade client is closed.");
            _cache.RemoveAll(e => e.Key == key);
            _cache.Insert(0, (key, result));
            if (_cache.Count > CacheCapacity) _cache.RemoveAt(_cache.Count - 1);
        }
        return result;
    }
    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? body, bool search, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Active()) throw new OperationCanceledException();
        // Validated/escaped trade paths; no redirect following.
        using var request = new HttpRequestMessage(method, Origin + path);
        request.Headers.UserAgent.ParseAdd("DivineTrade/0.6.3.43 (local experimental trade client)");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (body is not null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        _budget.Record(search); // Count every attempt, including failures and cancelled requests.
        var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        // Process headers before reading the potentially invalid or oversized body.
        _budget.Observe(response);
        return response;
    }
    private async Task<PricingResult?> CheckResponseAsync(HttpResponseMessage response, CancellationToken token)
    {
        if (response.IsSuccessStatusCode) return null;
        if ((int)response.StatusCode == 429) return Cooldown(_budget.Wait(search: true));
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            return Fail(PricingStatus.Denied, "Guest access unavailable. Open Trade ↗ in your browser.");
        }
        if (response.StatusCode == HttpStatusCode.Forbidden)
        {
            return Fail(PricingStatus.Denied, "Trade access denied. No automatic retry or identity switch. Use the official trade site or try later.");
        }
        if ((int)response.StatusCode is >= 300 and < 400)
        {
            return Fail(PricingStatus.Denied, "Unexpected redirect refused. Use the official browser trade site.");
        }
        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            // Recognise the documented EE2 guest-complexity case, not arbitrary
            // server error strings. Never echo a remote body or automatically retry.
            try
            {
                using var json = await ReadJsonAsync(response, token).ConfigureAwait(false);
                var message = GetString(Property(json.RootElement, "error"), "message", 512);
                if (message.Contains("query is too complex", StringComparison.OrdinalIgnoreCase))
                    return Fail(PricingStatus.QueryTooComplex, "Query too complex. Reduce filters or open Trade ↗ in your browser.");
            }
            catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException) { }
        }
        return Fail(PricingStatus.Unavailable, $"Trade service returned HTTP {(int)response.StatusCode}. No automatic retry.");
    }
    private static int Seconds(TimeSpan time) => (int)Math.Clamp(Math.Ceiling(time.TotalSeconds), 1, int.MaxValue);
    private DateTimeOffset RetryDeadline(TimeSpan delay)
    {
        var now = _clock.GetUtcNow();
        return delay >= DateTimeOffset.MaxValue - now ? DateTimeOffset.MaxValue : now + delay;
    }
    private PricingResult Cooldown(TimeSpan delay) =>
        Fail(PricingStatus.Cooldown, $"Rate limit / local cooldown: wait {Seconds(delay)} s, then click Search again. No automatic retry.")
        with { RetryNotBefore = RetryDeadline(delay) };
    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response, CancellationToken token)
    {
        if (response.Content.Headers.ContentLength > MaxBodyBytes || response.Content.Headers.ContentType?.MediaType is not ("application/json" or "application/problem+json"))
            throw new InvalidDataException("Invalid response type or size");
        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var memory = new MemoryStream(); var buffer = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false)) > 0)
        {
            if (memory.Length + read > MaxBodyBytes) throw new InvalidDataException("Response too large");
            memory.Write(buffer, 0, read);
        }
        memory.Position = 0;
        return await JsonDocument.ParseAsync(memory, new JsonDocumentOptions { MaxDepth = 48 }, token).ConfigureAwait(false);
    }
    internal static bool ValidSearchId(string s) => s.Length is > 0 and <= 6000 && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '=');
    private static bool ValidId(string s) => s.Length is > 0 and <= 128 && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
    private static JsonElement Property(JsonElement e, string key) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var value) ? value : default;
    private static string GetString(JsonElement e, string key, int limit) => Clean(Property(e, key), limit);
    private static string Clean(JsonElement e, int limit)
    {
        if (e.ValueKind != JsonValueKind.String) return "";
        string s = e.GetString() ?? "";
        // Render data as plain text, never markup, links, or commands. Strip controls/bidi override.
        return new string(s.Where(c => !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format).Take(limit).ToArray());
    }
    private static IReadOnlyList<PricingListing> ReadListings(JsonElement root, string[] ids)
    {
        var seen = new Dictionary<string, PricingListing>(StringComparer.Ordinal);
        foreach (var e in Property(root, "result").EnumerateArray().Take(100))
        {
            string id = GetString(e, "id", 128);
            if (!ids.Contains(id, StringComparer.Ordinal) || seen.ContainsKey(id)) continue;
            var listing = Property(e, "listing"); var item = Property(e, "item"); var price = Property(listing, "price");
            var amount = Property(price, "amount"); string currency = GetString(price, "currency", 40);
            if (amount.ValueKind != JsonValueKind.Number || !amount.TryGetDecimal(out var value) || value <= 0 || currency.Length == 0 || item.ValueKind != JsonValueKind.Object) continue;
            string name = GetString(item, "name", 100); string baseType = GetString(item, "typeLine", 120);
            if (baseType.Length == 0) baseType = GetString(item, "baseType", 120);
            if (name.Length + baseType.Length == 0) continue;
            int? ilvl = Property(item, "ilvl").TryGetInt32Safe(out var level) && level > 0 ? level : null;
            var props = new List<string>();
            // Some trade responses provide already-calculated weapon DPS in extended.
            // Never fabricate a value when the server omits it.
            var extended = Property(item, "extended");
            foreach (var (field, label) in new[] { ("dps", "DPS"), ("pdps", "Physical DPS"), ("edps", "Elemental DPS") })
            {
                var stat = Property(extended, field);
                if (stat.ValueKind == JsonValueKind.Number && stat.TryGetDecimal(out var dps) && dps > 0)
                    props.Add(label + ": " + dps.ToString("0.##", CultureInfo.InvariantCulture));
            }
            var properties = Property(item, "properties");
            if (properties.ValueKind == JsonValueKind.Array)
                foreach (var prop in properties.EnumerateArray().Take(24))
                {
                    string label = GetString(prop, "name", 64); var values = Property(prop, "values");
                    if (label.Length == 0 || values.ValueKind != JsonValueKind.Array) continue;
                    var parts = values.EnumerateArray().Take(8).Where(v => v.ValueKind == JsonValueKind.Array && v.GetArrayLength() > 0).Select(v => Clean(v[0], 80)).Where(s => s.Length > 0);
                    var formatted = string.Join(" / ", parts);
                    if (formatted.Length > 0) props.Add(label + ": " + formatted);
                }
            var mods = new List<string>();
            foreach (string field in new[] { "implicitMods", "runeMods", "enchantMods", "explicitMods", "desecratedMods", "craftedMods", "fracturedMods" })
            {
                var arr = Property(item, field);
                if (arr.ValueKind == JsonValueKind.Array) mods.AddRange(arr.EnumerateArray().Take(16).Select(m => Clean(m, 240)).Where(s => s.Length > 0));
            }
            var account=Property(listing,"account");
            string seller = GetString(account, "name", 80);
            var availability=ListingIndicators.Availability(GetString(Property(account,"online"),"status",32));
            var origin=ListingIndicators.Origin(GetString(item,"note",240),GetString(Property(listing,"stash"),"name",240),value,currency);
            var indexed = Property(listing, "indexed");
            DateTimeOffset? listedAt = indexed.ValueKind == JsonValueKind.String && indexed.TryGetDateTimeOffset(out var timestamp) ? timestamp : null;
            int? stackSize = Property(item, "stackSize").TryGetInt32Safe(out var stack) && stack > 0 ? stack : null;
            var sockets = Property(item, "sockets");
            int? socketCount = sockets.ValueKind == JsonValueKind.Array && sockets.GetArrayLength() is > 0 and <= 12
                ? sockets.GetArrayLength() : null;
            seen[id] = new(id, name, baseType, value, currency, seller, ilvl, props, mods.Take(24).ToArray(), GetString(price, "type", 32))
                { ListedAt = listedAt, StackSize = stackSize, SocketCount = socketCount, Availability=availability, PriceOrigin=origin };
        }
        // Preserve the server's price sort even if detail rows arrive in another order. No invented exchange rate.
        return ids.Where(seen.ContainsKey).Select(id => seen[id]).ToArray();
    }
    public void Dispose() { lock (_sync) { if (_disposed) return; _cache.Clear(); _searchCache.Clear(); _disposed = true; _http.Dispose(); } }
}

internal static class PricingJsonExtensions
{
    public static bool TryGetInt32Safe(this JsonElement e, out int value)
    { value = 0; return e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out value); }
}
