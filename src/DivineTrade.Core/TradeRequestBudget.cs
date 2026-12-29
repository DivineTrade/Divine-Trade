// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;

namespace DivineTrade.Core;

// One in-flight operation. Persist deadlines and quota counters only.
internal sealed class TradeRequestBudget
{
    private readonly TimeProvider _clock;
    private readonly string? _path;
    private sealed record Settings(int InitialSeconds,int LatencySeconds,int RetryFallbackSeconds,int QueueThresholdMs,
        int DeniedSeconds,int InvalidRequestSeconds,int ServerErrorSeconds);
    private static readonly Settings Limits=BundledConfig.Read<Settings>("trade-rate-limits.json",v=>
        v.InitialSeconds is >=1 and <=60 && v.LatencySeconds is >=0 and <=30 &&
        v.RetryFallbackSeconds is >=1 and <=3600 && v.QueueThresholdMs is >=0 and <=5000 &&
        v.DeniedSeconds is >=1 and <=3600 && v.InvalidRequestSeconds is >=1 and <=3600 && v.ServerErrorSeconds is >=1 and <=3600);
    private DateTimeOffset _lastSearch, _lastFetch, _blockedUntil;
    private bool _search;
    private static int Margin=>Limits.LatencySeconds;
    public static int QueueThresholdMs=>Limits.QueueThresholdMs;
    private readonly List<ServerWindow> _windows = new();
    private const int MaximumWindows = 64, MaximumBatches = 1024;
    public TradeRequestBudget(TimeProvider clock, string? path)
    {
        _clock = clock; _path = path;
        if (path is null) return;
        try
        {
            if (!File.Exists(path)) return;
            if (new FileInfo(path).Length > 262_144) throw new InvalidDataException();
            var state = JsonSerializer.Deserialize<BudgetState>(File.ReadAllText(path)) ?? throw new InvalidDataException();
            _lastSearch = state.LastSearch; _lastFetch = state.LastFetch; _blockedUntil = state.BlockedUntil;
            var windows = state.Windows ?? [];
            if (windows.Length > MaximumWindows ||
                windows.Any(w => w is null) ||
                windows.Select(w => (w.Search, w.Policy, w.Rule, w.Seconds)).Distinct().Count() != windows.Length ||
                windows.Any(w => !ValidHeaderName(w.Policy) || !ValidHeaderName(w.Rule) ||
                    w.Seconds <= 0 || w.Max <= 0 || w.Batches is null ||
                    w.Batches.Count > MaximumBatches || w.Batches.Any(b => b is null || b.Count <= 0 || b.Count > 1_000_000_000_000L)))
                throw new InvalidDataException();
            _windows.AddRange(windows);
            Prune(clock.GetUtcNow());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            // Corrupt local limiter does not silently reset protection.
            _blockedUntil = clock.GetUtcNow().AddMinutes(5);
        }
    }
    private void Prune(DateTimeOffset now)
    {
        foreach (var w in _windows) w.Batches.RemoveAll(b => b.Expires <= now);
    }
    private static bool ValidHeaderName(string? value) => value is { Length: > 0 and <= 80 } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    private static DateTimeOffset Deadline(DateTimeOffset at, long seconds) =>
        TimeSpan.FromSeconds(seconds) >= DateTimeOffset.MaxValue - at ? DateTimeOffset.MaxValue : at.AddSeconds(seconds);
    private static long Used(ServerWindow w) => w.Batches.Sum(b => b.Count);
    private static void Borrow(ServerWindow w, long count, DateTimeOffset expires)
    {
        if (count <= 0) return;
        w.Batches.Add(new(expires, count));
        w.Batches.Sort((a,b) => a.Expires.CompareTo(b.Expires));
        while (w.Batches.Count > MaximumBatches)
        {
            // Coalesce oldest entries using the later expiry: never
            // release an unknown quota slot earlier than it was recorded.
            long combined = w.Batches[0].Count + w.Batches[1].Count;
            w.Batches[1] = w.Batches[1] with { Count = combined };
            w.Batches.RemoveAt(0);
        }
    }
    private DateTimeOffset ServerWaitUntil(DateTimeOffset now,bool search)
    {
        var until = now;
        foreach (var w in _windows)
        {
            if(w.Search!=search) continue;
            long remaining = Used(w), threshold = w.Max;
            if (remaining < threshold) continue;
            foreach (var batch in w.Batches.OrderBy(b => b.Expires))
            {
                remaining -= batch.Count;
                if (remaining < threshold) { until = Max(until, batch.Expires); break; }
            }
        }
        return until;
    }
    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
    public TimeSpan Wait(bool search)
    {
        var now = _clock.GetUtcNow(); Prune(now);
        var until = Max(_blockedUntil, ServerWaitUntil(now,search));
        if (!_windows.Any(w=>w.Search==search))
            until=Max(until,Deadline(search?_lastSearch:_lastFetch,Limits.InitialSeconds));
        return until > now ? until - now : TimeSpan.Zero;
    }
    public void Record(bool search)
    {
        var now = _clock.GetUtcNow(); Prune(now);
        _search=search;
        if (search) _lastSearch = now; else _lastFetch = now;
        foreach (var w in _windows.Where(w=>w.Search==search)) Borrow(w, 1, Deadline(now, (long)w.Seconds + Margin));
        Persist();
    }
    public void Observe(HttpResponseMessage response)
    {
        var now = _clock.GetUtcNow();
        void Block(TimeSpan delay)
        {
            if (delay <= TimeSpan.Zero) return;
            var latest = DateTimeOffset.MaxValue - now;
            _blockedUntil = Max(_blockedUntil, delay >= latest ? DateTimeOffset.MaxValue : now + delay);
        }
        var retry = response.Headers.RetryAfter;
        if (retry?.Delta is { } delta && delta > TimeSpan.Zero) Block(delta > TimeSpan.MaxValue - TimeSpan.FromSeconds(Margin) ? delta : delta + TimeSpan.FromSeconds(Margin));
        if (retry?.Date is { } date && date > now) Block(date - now + TimeSpan.FromSeconds(Margin));
        if ((int)response.StatusCode == 429 && retry?.Delta is not {TotalSeconds:>0} && !(retry?.Date>now)) Block(TimeSpan.FromSeconds(Limits.RetryFallbackSeconds));
        // Stop repeated denied, redirect or server-failure traffic. No challenge bypass.
        if ((int)response.StatusCode is 401 or 403 || (int)response.StatusCode is >= 300 and < 400)
            Block(TimeSpan.FromSeconds(Limits.DeniedSeconds));
        // GGG counts invalid requests (all 4xx) towards a separate threshold.
        // Never free capacity early just because the server returned an error.
        if ((int)response.StatusCode is >= 400 and < 500 and not 429) Block(TimeSpan.FromSeconds(Limits.InvalidRequestSeconds));
        if ((int)response.StatusCode >= 500) Block(TimeSpan.FromSeconds(Limits.ServerErrorSeconds));
        string? Header(string key) => response.Headers.TryGetValues(key, out var values) ? string.Join(",", values) : null;
        Prune(now);
        var rules = Header("X-Rate-Limit-Rules");
        string policy = Header("X-Rate-Limit-Policy")?.Trim().ToLowerInvariant() ?? "unknown";
        if (!ValidHeaderName(policy)) policy = "unknown";
        if (!string.IsNullOrWhiteSpace(rules))
        {
            var active=new HashSet<(string,string,int)>();
            bool complete=true;
            foreach (var rawRule in rules.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(20))
            {
                if (!ValidHeaderName(rawRule)) {complete=false;continue;}
                string rule = rawRule.ToLowerInvariant();
                var limits = Triples(Header("X-Rate-Limit-" + rawRule));
                var states = Triples(Header("X-Rate-Limit-" + rawRule + "-State"));
                if(limits.Count==0 || limits.Any(l=>l.Hits<=0 || !states.Any(s=>s.Window==l.Window)))
                {
                    complete=false;
                    Block(TimeSpan.FromSeconds(Limits.InitialSeconds));
                }
                foreach (var (_, _, penalty) in states)
                    if (penalty > 0) Block(TimeSpan.FromSeconds((long)penalty + Margin));
                foreach (var (max, period, _) in limits.Where(l => l.Hits > 0))
                {
                    active.Add((policy,rule,period));
                    var existing = _windows.FindIndex(w => w.Search==_search && w.Policy == policy && w.Rule == rule && w.Seconds == period);
                    ServerWindow window;
                    if (existing < 0)
                    {
                        if (_windows.Count >= MaximumWindows)
                        {
                            // Too many/unknown policy windows: pause rather than silently drop one.
                            Block(TimeSpan.FromSeconds((long)period + Margin));
                            continue;
                        }
                        window = new(policy, rule, period, max, [], _search);
                        _windows.Add(window);
                    }
                    else
                    {
                        // Retain already borrowed handles when a server changes the maximum.
                        window = _windows[existing] with { Max = max };
                        _windows[existing] = window;
                    }
                    // Server may have observed traffic outside our app. Learn
                    // the difference, but do not release local slots on a lower
                    // server count (clock/network skew).
                    int hits = states.Where(x => x.Window == period).Select(x => x.Hits).DefaultIfEmpty(0).Max();
                    Borrow(window, Math.Max(0, hits - Used(window)), Deadline(now, (long)period + Margin));
                }
            }
            if(complete && active.Count>0)
                _windows.RemoveAll(w=>w.Search==_search && !active.Contains((w.Policy,w.Rule,w.Seconds)));
        }
        Persist();
    }
    private static List<(int Hits, int Window, int Penalty)> Triples(string? value)
    {
        var result = new List<(int, int, int)>();
        if (string.IsNullOrEmpty(value) || value.Length > 4000) return result;
        foreach (var tuple in value.Split(',').Take(30))
        {
            var p = tuple.Trim().Split(':');
            if (p.Length == 3 && int.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out int a) &&
                int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out int b) &&
                int.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out int c) && a >= 0 && b > 0 && c >= 0)
                result.Add((a, b, c));
        }
        return result;
    }
    private void Persist()
    {
        if (_path is null) return;
        try
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(_path))!;
            Directory.CreateDirectory(directory);
            string tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(new BudgetState([], _lastSearch, _blockedUntil) { LastFetch = _lastFetch, Windows = _windows.ToArray() }));
            File.Move(tmp, _path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // The in-memory limit remains active; be more conservative if persistence unavailable.
            _blockedUntil = Max(_blockedUntil, _clock.GetUtcNow().AddMinutes(2));
        }
    }
    private sealed record BorrowedBatch(DateTimeOffset Expires, long Count);
    private sealed record ServerWindow(string Policy, string Rule, int Seconds, int Max, List<BorrowedBatch> Batches, bool Search=true);
    private sealed record BudgetState(DateTimeOffset[] Attempts, DateTimeOffset LastSearch, DateTimeOffset BlockedUntil)
    {
        public DateTimeOffset LastFetch { get; init; }
        public ServerWindow[]? Windows { get; init; }
    }
}
