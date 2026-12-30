// SPDX-License-Identifier: GPL-3.0-only
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace DivineTrade.Core;

public sealed record EconomyTarget(string Category, bool Exchange, string Name, string? BaseType = null,
    string? Rarity = null, bool Corrupted = false, int? Stack = null);
public sealed record EconomyReference(decimal UnitPrice, string Currency, int? Listings, int? Stack,
    DateTimeOffset RetrievedAt, bool Exchange)
{
    public string ItemId { get; init; } = "";
    public string DetailsId { get; init; } = "";
    public string Pair { get; init; } = "";
    public decimal? Volume { get; init; }
    public decimal? Change { get; init; }
    public decimal?[] Samples { get; init; } = [];
    public Dictionary<string,decimal> Rates { get; init; } = new();

    public (decimal Amount,string Id) Quote(decimal amount, string preference)
    {
        decimal Rate(string id) => id == Currency ? 1 : Rates.GetValueOrDefault(id);
        var desired = preference.ToLowerInvariant();
        if (desired == "auto")
            desired = ItemId != "divine" && amount * Rate("divine") >= 1 ? "divine" : "exalted";
        if (desired == ItemId)
            desired = desired == "divine" ? "exalted" : "divine";
        var converted = amount * Rate(desired);
        return converted > 0 ? (converted,desired) : (amount,Currency);
    }
    public decimal? StackPrice => Stack is > 1 ? UnitPrice * Stack.Value : null;
}

// Reference data only: normal trade searches always use the inspected draft.
// Category hints choose a single documented overview; only an exact response
// match establishes that a commodity actually appears on the exchange.
public static class EconomyTargets
{
    // English LineageSupportGems identities from EE2 and poe.ninja exchange metadata.
    // Clipboard text often lacks the Lineage tag. Only an exact live match establishes a price.
    private static readonly HashSet<string> Lineage = new(StringComparer.OrdinalIgnoreCase)
    {
        "Ahn's Citadel",
        "Ailith's Chimes",
        "Amanamu's Tithe",
        "Arakaali's Lust",
        "Arbiter's Ignition",
        "Arbiter's Reach",
        "Arjun's Medal",
        "Atalui's Bloodletting",
        "Atziri's Allure",
        "Atziri's Communion",
        "Atziri's Impatience",
        "Bhatair's Vengeance",
        "Breachlord's Amalgam",
        "Breachlord's Rift",
        "Brutus' Brain",
        "Cirel's Cultivation",
        "Daresso's Passion",
        "Darktongue's Reproach",
        "Dialla's Desire",
        "Doedre's Undoing",
        "Dominus' Grasp",
        "Einhar's Beastrite",
        "Eonyr's Thunder",
        "Esh's Prowess",
        "Esh's Radiance",
        "Garukhan's Resolve",
        "Greatwolf's Bane",
        "Guatelitzi's Ablation",
        "Hayoxi's Fulmination",
        "Helbrym's Hide",
        "Her Declaration",
        "Hyrri's Draw",
        "Ixchel's Torment",
        "Kalisa's Crescendo",
        "Kaom's Madness",
        "Khatal's Rejuvenation",
        "Kulemak's Dominion",
        "Kurgal's Leash",
        "Lundara's Gale",
        "Medved's Felling",
        "Meginord's Pride",
        "Morgana's Tempest",
        "Mórrigan's Insight",
        "Ngamahu's Fire",
        "Oisín's Oath",
        "Olroth's Conviction",
        "Olroth's Hubris",
        "Paquate's Pact",
        "Prototype Seventeen",
        "Rakiata's Flow",
        "Ratha's Assault",
        "Rigwald's Ferocity",
        "Romira's Requital",
        "Seraph's Heart",
        "Sevira's Devotion",
        "Sevira's Malice",
        "Silas' Hunger",
        "Sione's Temper",
        "Solerai's Spite",
        "Styrn's Ferocity",
        "Styrn's Mountain",
        "Tacati's Ire",
        "Tangmazu's Thurible",
        "Tasalio's Rhythm",
        "Tawhoa's Tending",
        "Tecrod's Revenge",
        "Trickster's Shard",
        "Tul's Avalanche",
        "Tul's Stillness",
        "Uhtred's Augury",
        "Uhtred's Constellation",
        "Uhtred's Exodus",
        "Uhtred's Omen",
        "Uhtred's Rite",
        "Uruk's Smelting",
        "Uul-Netol's Embrace",
        "Varashta's Blessing",
        "Vilenta's Propulsion",
        "Viridi's Lead",
        "Vorana's Siege",
        "Vruun's Aftermath",
        "Vruun's Inevitability",
        "Xibaqua's Rending",
        "Xoph's Pyre",
        "Zarokh's Refrain",
        "Zarokh's Revolt",
        "Zerphi's Infamy"
    };
    static bool EqualsText(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
    public static EconomyTarget? For(ParsedItem item)
    {
        if (EndgamePricing.IsTablet(item))
        {
            string? baseType = EndgamePricing.ExactBase(item);
            if (string.IsNullOrWhiteSpace(baseType) || item.States.Contains("Unidentified", StringComparer.OrdinalIgnoreCase)) return null;
            bool unique = EqualsText(item.Rarity, "Unique");
            if (!unique && item.Rarity is not ("Normal" or "Magic" or "Rare")) return null;
            return new(unique ? "UniqueTablets" : "PrecursorTablets", false, unique ? item.Name : baseType,
                baseType, item.Rarity, item.States.Contains("Corrupted", StringComparer.OrdinalIgnoreCase));
        }
        if (item.ItemClass.Contains("Gem",StringComparison.OrdinalIgnoreCase) || item.Rarity == "Gem")
        {
            var gem = Lineage.Contains(item.Name) ? item.Name : item.BaseType;
            if (Lineage.Contains(gem) || item.ItemClass.Contains("Lineage",StringComparison.OrdinalIgnoreCase)
                || item.RawText.Split('\n',',').Any(tag => tag.Trim().Equals("Lineage",StringComparison.OrdinalIgnoreCase)))
                return new("LineageSupportGems", true, gem);
        }
        // Uncut gems are standardized, whereas cut gems have level/quality rolls.
        bool uncut = item.BaseType.StartsWith("Uncut ", StringComparison.OrdinalIgnoreCase) &&
            item.BaseType.Contains("Gem", StringComparison.OrdinalIgnoreCase);
        if (!uncut && InspectionLayout.Kind(item) != InspectionKind.Currency) return null;
        string name = item.BaseType, cls = item.ItemClass;
        string category = uncut ? "UncutGems" : EndgamePricing.IsLogbook(item) ? "Expedition" :
            Classify(cls, name);
        // Uncut gems with levels are not interchangeable. The overview's exact
        // metadata name must include the grade; do not guess a variant.
        if (uncut)
        {
            var levels = item.Properties.Where(p => p.Label is "Level" or "Gem Level").ToArray();
            if (levels.Length == 1 && int.TryParse(levels[0].Value, out var level) && level > 0) name += " (Level " + level + ")";
            else return null;
        }
        int? stack = null;
        var stocks = item.Properties.Where(p => p.Label == "Stack Size").ToArray();
        if (stocks.Length == 1 && int.TryParse(stocks[0].Value.Split('/')[0].Trim(), out var n) && n is > 0 and <= 1_000_000) stack = n;
        return new(category, true, name, Stack: stack);
    }

    internal static string Classify(string cls, string name)
    {
        if(CraftGlossary.MarketCategory(name) is {} exact)return exact;
        bool Has(string text) => name.Contains(text, StringComparison.OrdinalIgnoreCase) ||
            cls.Contains(text, StringComparison.OrdinalIgnoreCase);
        if (Has("Essence")) return "Essences";
        if (Has("Omen")) return "Ritual";
        if (Has("Catalyst")) return "Breach";
        if (Has("Soul Core")) return "SoulCores";
        if (Has("Rune")) return "Runes";
        if (Has("Idol")) return "Idols";
        if (Has("Forgemark") || Has("Bloodmark")) return "Forgemarks";
        if (Has("Verisium")) return "Verisium";
        if (Has("Distilled") || Has("Liquid") || Has("Emotion")) return "Delirium";
        if (Has("Artifact") || Has("Expedition") || Has("Exotic Coinage")) return "Expedition";
        if (Has("Bone") || Has("Jawbone") || name.EndsWith(" Rib",StringComparison.OrdinalIgnoreCase) || Has("Cranium") || Has("Vertebrae")) return "Abyss";
        if (Has("Fragment") || Has("Breachstone") || Has("Simulacrum") || Has("Splinter") || Has("Boss Key")) return "Fragments";
        return "Currency";
    }
}

// One app-wide request cache. No credentials, startup fetch, polling or
// automatic retries. Visible crafting materials share the same league snapshots.
public sealed class PoeNinjaReferenceClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly TimeProvider _clock;
    private readonly SemaphoreSlim _gate = new(1,1);
    private static readonly TimeSpan MinimumLifetime = TimeSpan.FromHours(6);
    private static TimeSpan CacheLifetime(TimeSpan requested) =>
        requested < MinimumLifetime ? MinimumLifetime : requested;

    private sealed record Cached(string Json, DateTimeOffset At, DateTimeOffset Until, EntityTagHeaderValue? Etag);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string,Cached> _cache = new(StringComparer.Ordinal);
    private DateTimeOffset _nextRequest;
    private DateTimeOffset _pausedUntil;
    public PoeNinjaReferenceClient() : this(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli
    }, TimeProvider.System, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DivineTrade","Economy")) { }
    public PoeNinjaReferenceClient(HttpMessageHandler handler, TimeProvider clock, string? cacheDir = null)
    {
        _directory = cacheDir;
        _clock = clock;
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("DivineTrade/0.6.3 (local PoE2 price-check overlay)");
    }

    // Hover never queues behind a live trade request or refreshes a snapshot.
    public async Task<EconomyReference?> CachedPriceAsync(string name,string league)
    {
        if(!TradeLeagueOptions.IsValidName(league))return null;
        try
        {
            var category=EconomyTargets.Classify("",name);
            var path="exchange/current/overview?league="+Uri.EscapeDataString(league)+"&type="+category;
            _cache.TryGetValue(path,out var hit);
            return await Task.Run(()=>{
                var now=_clock.GetUtcNow();
                var data=hit??ReadSnapshot(path,now);
                if(data==null || data.At>now || data.Until<=now)return null;
                return Match(data.Json,new EconomyTarget(category,true,name),Primary(data.Json),data.At,data.Json);
            }).ConfigureAwait(false);
        }
        catch(Exception ex) when(ex is JsonException or InvalidOperationException or ArgumentException or IOException){return null;}
    }

    public async Task<EconomyReference?> FindAsync(ParsedItem item, string league, CancellationToken token = default)
    {
        return await FindTargetAsync(EconomyTargets.For(item),league,token).ConfigureAwait(false);
    }

    public Task<EconomyReference?> CraftPriceAsync(string name,string league,CancellationToken token=default)
    {
        var category=CraftGlossary.MarketCategory(name);
        return FindTargetAsync(category==null?null:new EconomyTarget(category,true,name),league,token);
    }

    private async Task<EconomyReference?> FindTargetAsync(EconomyTarget? target,string league,CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        if (target is null || !TradeLeagueOptions.IsValidName(league)) return null;
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            string query = "?league=" + Uri.EscapeDataString(league) + "&type=";
            const string exchange = "exchange/current/overview";
            const string stash = "stash/current/item/overview";
            var data = await GetAsync((target.Exchange ? exchange : stash) + query + target.Category, timeout.Token).ConfigureAwait(false);
            if (data is null) return null;
            // Stash overviews quote the primary currency of the same league.
            // If not present on the response, read it from the currency overview.
            string? primary = Primary(data.Json);
            var ratesJson = data.Json;
            if (!target.Exchange && primary is null)
            {
                var currencies = await GetAsync(exchange + query + "Currency", timeout.Token).ConfigureAwait(false);
                if (currencies != null) ratesJson = currencies.Json;
                primary = currencies is null ? null : Primary(currencies.Json);
            }
            return Match(data.Json, target, primary, data.At, ratesJson);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        { _pausedUntil = _clock.GetUtcNow().AddMinutes(1); return null; }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException or InvalidOperationException or ArgumentException)
        { _pausedUntil = _clock.GetUtcNow().AddMinutes(1); return null; }
        finally { _gate.Release(); }
    }

    private readonly string? _directory;
    private sealed record Snapshot(string Key,string Json,DateTimeOffset At,DateTimeOffset Until,string? Tag);
    private string CacheFile(string key) => Path.Combine(_directory!,Convert.ToHexString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)))+".market");
    private Cached? ReadSnapshot(string key,DateTimeOffset now)
    {
        if (_directory is null) return null;
        try
        {
            var file = new FileInfo(CacheFile(key));
            if (!file.Exists || file.Length > 12*1024*1024) return null;
            var entry = JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(file.FullName));
            if (entry is null || entry.Key != key || entry.At > now || entry.Json is null ||
                entry.Until <= entry.At || entry.Until-entry.At > TimeSpan.FromDays(7)) return null;
            using var doc = JsonDocument.Parse(entry.Json);
            if (Property(doc.RootElement,"lines").ValueKind != JsonValueKind.Array) return null;
            EntityTagHeaderValue.TryParse(entry.Tag,out var tag);
            // Apply the same minimum to snapshots written by earlier versions.
            return new(entry.Json,entry.At,entry.At + CacheLifetime(entry.Until-entry.At),tag);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
    private void SaveSnapshot(string key,Cached data)
    {
        if (_directory is null) return;
        try
        {
            var dir = Directory.CreateDirectory(_directory);
            var file = CacheFile(key);
            var temp = file + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp,JsonSerializer.Serialize(new Snapshot(key,data.Json,data.At,data.Until,data.Etag?.ToString())));
                File.Move(temp,file,true);
            }
            finally { File.Delete(temp); }
            foreach (var old in dir.GetFiles("*.market").OrderByDescending(f=>f.LastWriteTimeUtc).Skip(48)) old.Delete();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private async Task<Cached?> GetAsync(string path, CancellationToken token)
    {
        var now = _clock.GetUtcNow();
        if (!_cache.TryGetValue(path, out var existing) && _directory is not null)
        {
            existing = await Task.Run(()=>ReadSnapshot(path,now),token).ConfigureAwait(false);
            if (existing != null && _cache.Count < 48) _cache[path] = existing;
        }
        if (existing is not null && now < existing.Until) return existing;
        if (now < _pausedUntil) return null;
        if (now < _nextRequest) await Task.Delay(_nextRequest - now, token).ConfigureAwait(false);
        _nextRequest = _clock.GetUtcNow().AddSeconds(3);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://poe.ninja/poe2/api/economy/" + path);
        if (existing?.Etag is { } etag) request.Headers.IfNoneMatch.Add(etag);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        now = _clock.GetUtcNow();
        var lifetime = CacheLifetime(response.Headers.CacheControl?.MaxAge ?? TimeSpan.Zero);
        if (response.StatusCode == HttpStatusCode.NotModified && existing is not null)
        {
            var refreshed = existing with { At = now, Until = now + lifetime };
            _cache[path] = refreshed; SaveSnapshot(path,refreshed); return refreshed;
        }
        if (!response.IsSuccessStatusCode)
        {
            var retry = response.Headers.RetryAfter?.Date ?? now + (response.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(1));
            _pausedUntil = retry > now.AddMinutes(1) ? retry : now.AddMinutes(1);
            return null;
        }
        const int maxBytes = 4 * 1024 * 1024;
        if (response.Content.Headers.ContentLength > maxBytes) return null;
        using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        while (true)
        {
            int read = await stream.ReadAsync(chunk.AsMemory(), token).ConfigureAwait(false);
            if (read == 0) break;
            if (buffer.Length + read > maxBytes) return null;
            buffer.Write(chunk, 0, read);
        }
        var json = System.Text.Encoding.UTF8.GetString(buffer.ToArray());
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("lines", out var lines) ||
            lines.ValueKind != JsonValueKind.Array) return null;
        if (_cache.Count >= 48) _cache.TryRemove(_cache.MinBy(kv => kv.Value.At).Key,out _);
        var cached = new Cached(json, now, now + lifetime, response.Headers.ETag);
        _cache[path] = cached; SaveSnapshot(path,cached);
        return cached;
    }

    private static JsonElement Property(JsonElement obj, string key) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var value) ? value : default;
    private static string Text(JsonElement obj, string key) => Property(obj, key) is { ValueKind: JsonValueKind.String } value ? value.GetString() ?? "" : "";
    private static JsonElement[] ArrayOf(JsonElement obj, string key) => Property(obj,key) is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray().ToArray() : [];
    public static string? Primary(string json)
    {
        using var doc = JsonDocument.Parse(json);
        string currency = Text(Property(doc.RootElement, "core"), "primary");
        return currency is "divine" or "chaos" or "exalted" or "mirror" ? currency : null;
    }
    public static EconomyReference? Match(string json, EconomyTarget target, string? currency, DateTimeOffset at, string? ratesJson = null)
    {
        if (currency is not ("divine" or "chaos" or "exalted" or "mirror")) return null;
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var lines = ArrayOf(root, "lines");
        bool Same(string a, string? b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
        using var extra = ratesJson != null && ratesJson != json ? JsonDocument.Parse(ratesJson) : null;
        var core = Property(extra?.RootElement ?? root,"core");
        var rates = new Dictionary<string,decimal>();
        static decimal? Number(JsonElement e) => e.ValueKind == JsonValueKind.Number && e.TryGetDecimal(out var n)
            && n is >= -1000000000000000m and <= 1000000000000000m ? n : null;
        foreach (var key in new[]{"exalted","chaos","divine"})
            if (Number(Property(Property(core,"rates"),key)) is > 0 and <= 1000000000m and decimal rate)
                rates[key] = rate;
        string itemId = "", details = "";
        JsonElement[] matches;
        if (target.Exchange)
        {
            var items = ArrayOf(root,"items").Concat(ArrayOf(core,"items"))
                .Where(x => Same(Text(x,"name"),target.Name)).DistinctBy(x => Text(x,"id")).ToArray();
            if (items.Length != 1 || string.IsNullOrEmpty(Text(items[0],"id"))) return null;
            string id = itemId = Text(items[0],"id");
            details = Text(items[0],"detailsId");
            matches = lines.Where(x => Text(x,"id") == id).ToArray();
            // The primary currency may not have a self-pair line.
            if (matches.Length == 0 && id == currency)
                return new(1m, currency, null, target.Stack, at, true) { Rates=rates, ItemId=id, DetailsId=details };
        }
        else
        {
            bool unique = target.Rarity == "Unique";
            matches = lines.Where(x =>
            {
                if (!Same(Text(x,"name"), target.Name)) return false;
                string baseType = Text(x,"baseType");
                if ((unique || baseType.Length > 0) && !Same(baseType, target.BaseType)) return false;
                var corrupted = Property(x,"corrupted");
                if ((corrupted.ValueKind == JsonValueKind.True) != target.Corrupted) return false;
                if (unique) return true;
                string variant = Text(x,"variant");
                string slug = Text(x,"detailsId");
                return Same(variant, target.Rarity) ||
                    (variant.Length == 0 && slug.EndsWith("-" + target.Rarity, StringComparison.OrdinalIgnoreCase));
            }).ToArray();
        }
        if (matches.Length != 1) return null;
        var price = Property(matches[0],"primaryValue");
        if (price.ValueKind != JsonValueKind.Number || !price.TryGetDecimal(out var value) || value is <= 0 or > 1_000_000_000m) return null;
        var count = Property(matches[0],"listingCount");
        int? listings = count.ValueKind == JsonValueKind.Number && count.TryGetInt32(out int n) && n >= 0 ? n : null;
        var line = matches[0];
        var trend = Property(line,"sparkline");
        var pair = Text(line,"maxVolumeCurrency");
        return new(value, currency, target.Exchange ? null : listings, target.Stack, at, target.Exchange)
        {
            Rates = rates, ItemId = itemId, DetailsId = target.Exchange ? details : Text(line,"detailsId"),
            Pair = pair.Length <= 64 && pair.All(c=>char.IsAsciiLetterOrDigit(c) || c=='-') ? pair : "",
            Volume = target.Exchange && Number(Property(line,"volumePrimaryValue")) is >= 0 and decimal volume ? volume : null,
            Change = Number(Property(trend,"totalChange")),
            Samples = ArrayOf(trend,"data").TakeLast(128).Select(Number).ToArray()
        };
    }
    public void Dispose() => _http.Dispose();
}
