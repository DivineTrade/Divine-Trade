// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DivineTrade.Core;

// A shareable set of personal preferences. No executable expressions, server IDs,
// automatic search actions, or inferred prices. All conditions in a rule must match.
public sealed record StrategyGuide(string Id,string Title,string Url,string? Author)
{
    public LeagueWindow? Validity {get;init;}
    public string Label=>Author==null?Title:Title+" – "+Author;
    public static StrategyGuide[] ForDisplay(IEnumerable<HighlightMatch> matches) =>
        Sorted(matches.SelectMany(m=>m.Guides)).DistinctBy(g=>g.Url,StringComparer.Ordinal).ToArray();
    public static StrategyGuide[] Sorted(IEnumerable<StrategyGuide> guides)=>guides
        .DistinctBy(g=>g.Id).OrderBy(g=>g.Title,StringComparer.InvariantCultureIgnoreCase)
        .ThenBy(g=>g.Author,StringComparer.InvariantCultureIgnoreCase).ThenBy(g=>g.Id,StringComparer.Ordinal).ToArray();
}

public sealed record HighlightMatch(string Id, string Label, string Color, IReadOnlyList<string> RowKeys)
{
    public IReadOnlyList<MatchDetail> Details { get; init; } = [];
    public string? ConditionsJson { get; init; }
    public RuleCreator? Creator { get; init; }
    public TabletComparison? Comparison { get; init; }
    public string Category { get; init; } = "";
    public string Reason { get; init; } = "";
    public string? Hint { get; init; }
    public StrategyGuide[] Guides { get; init; }=[];
    public string? StrategyTitle { get; init; }
    public bool CompareUnrevealed {get;init;}
    public string? StrategyUrl { get; init; }
    public string Pack { get; init; } = "";
    public bool PlaySound { get; init; }
    public bool PlayAnimation { get; init; } = true;
    public string? ExactBase { get; init; }
    public int? MinimumItemLevel { get; init; }
    public int? MaximumItemLevel { get; init; }
    public bool? Fractured { get; init; }
    public string? RequiredRarity { get; init; }
    public bool RequiresUncorrupted { get; init; }
    public IReadOnlyList<HighlightSearchBound> SearchBounds { get; init; } = [];
}
// Comparisons are display-only. Trade bounds remain tied to their original row keys.
public sealed record MatchDetail(string Label,string Actual,string Required)
{
    public static MatchDetail Number(string label,decimal value,decimal? min,decimal? max,string unit="",string prefix="")
    {
        string Format(decimal n)=>prefix+n.ToString("0.############################",CultureInfo.InvariantCulture)+unit;
        string required=(min,max) switch
        {
            (decimal a,decimal b) when a==b=>Format(a),
            (decimal a,decimal b)=>Format(a)+"–"+Format(b),
            (decimal a,null)=>"≥ "+Format(a),
            (null,decimal b) when prefix=="T"=>Format(b)+" or better",
            (null,decimal b)=>"≤ "+Format(b),
            _=>"Present"
        };
        return new(label,Format(value),required);
    }
}
public sealed record HighlightSearchBound(string Key, decimal? Min, decimal? Max)
{
    // Only exact-origin conditions require replacing the comparable row ID.
    public string? ExactTradeId { get; init; }
}
public sealed class HighlightEvaluation
{
    public static HighlightEvaluation Empty { get; } = new([]);
    public IReadOnlyList<HighlightMatch> Matches { get; }
    private readonly Dictionary<string, IReadOnlyList<HighlightMatch>> _byRow;
    internal HighlightEvaluation(IReadOnlyList<HighlightMatch> matches)
    {
        Matches = matches;
        _byRow = matches.SelectMany(match => match.RowKeys.Select(key => (key, match)))
            .GroupBy(x => x.key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<HighlightMatch>)g.Select(x => x.match).ToArray(), StringComparer.Ordinal);
    }
    public IReadOnlyList<HighlightMatch> ForRow(string key) =>
        _byRow.TryGetValue(key, out var matches) ? matches : [];
}

public sealed class HighlightRules
{
    internal const int MaxFileBytes = 262144;
    // Community schema v2 is the only supported highlight rule format.
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static string Clean(string text) => Spaces.Replace(text.Trim(), " ");
    internal static string StatText(ModifierLine line)
    {
        var text = TradeStatCatalog.WithoutSourceTag(TradeFilters.DisplayText(line));
        const string unscalable = " — Unscalable Value";
        if (text.EndsWith(unscalable, StringComparison.OrdinalIgnoreCase)) text = text[..^unscalable.Length];
        return Clean(text);
    }
    private readonly CommunityRulePack? _community;
    private readonly TradeStatCatalog? _catalog;
    public bool Enabled => _community is not null;
    public int Count => _community?.Count ?? 0;
    public int EnabledCount => _community?.EnabledCount ?? 0;
    public int SchemaVersion => 2;
    public string PackTitle => _community?.Title ?? "Community rules";
    public string PackVersion => _community?.Version ?? "0";
    public string? GameVersion => _community?.GameVersion;
    private HighlightRules(CommunityRulePack? pack, TradeStatCatalog? catalog = null) { _community = pack; _catalog = catalog; }
    public static HighlightRules Empty { get; } = new(null);

    public static HighlightRules Parse(string json, TradeStatCatalog? catalog = null)
    {
        if (Encoding.UTF8.GetByteCount(json) > MaxFileBytes)
            throw new InvalidDataException("Highlight rules exceed 256 KiB.");
        using var root = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        CommunityRulePack.RejectDuplicateKeys(root.RootElement);
        if (root.RootElement.ValueKind != JsonValueKind.Object ||
            !root.RootElement.TryGetProperty("schemaVersion", out var version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int number) || number != 2)
            throw new InvalidDataException("Only canonical community rule schemaVersion 2 is supported.");
        return new(CommunityRulePack.Parse(root.RootElement), catalog);
    }

    // Build an editable suggestion from the actual clipboard line. In particular,
    // a range or unrelated multi-value line must not acquire an invented threshold.
    public static string? CreateSnippet(ParsedItem item, string rowKey,
        TradeStatCatalog? catalog = null, ItemAnalysis? analysis=null)
    {
        var canonical = (analysis?.Canonical ?? CanonicalStatResolver.Observe(item, catalog)).FirstOrDefault(s => s.Key == rowKey);
        if (canonical is null) return null;
        var parts = rowKey.Split(':');
        if (parts.Length != 3 || parts[0] != "mod" ||
            !int.TryParse(parts[1], out var gi) || !int.TryParse(parts[2], out var li) ||
            gi < 0 || gi >= item.Modifiers.Count || li < 0 || li >= item.Modifiers[gi].Lines.Count ||
            item.Modifiers[gi].Lines[li].Rolls.Any(r => !r.IsWithinRange)) return null;
        var display = StatText(item.Modifiers[gi].Lines[li]);
        var title = item.ItemClass + " · " + display;
        return JsonSerializer.Serialize(new {
            id = "rule-" + Guid.NewGuid().ToString("N"),
            createdAt = DateTimeOffset.UtcNow.ToString("O"),
            title = title.Length > 120 ? title[..120].TrimEnd() : title,
            category = item.Rarity.Equals("Magic", StringComparison.OrdinalIgnoreCase) ? "crafting-base" : "mod-combination",
            enabled = true, reviewStatus = "personal", reason = "Personal rule: " + display,
            evidence = Array.Empty<string>(), reviewNotes = "Editable suggestion from an inspected item.",
            when = new { all = new object[] {
                new { itemClass = new[] { item.ItemClass } },
                new { rarity = new[] { item.Rarity } },
                new { tradeStat = new { id = canonical.Id, min = canonical.Value } }
            } }
        }, new JsonSerializerOptions { WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull });
    }

    public HighlightEvaluation Evaluate(ItemAnalysis analysis,string? league=null,DateTimeOffset? now=null) =>
        _community?.Evaluate(analysis.Item,league,now??DateTimeOffset.UtcNow,analysis.Catalog,analysis.Calculator,analysis)
        ?? HighlightEvaluation.Empty;

    public HighlightEvaluation Evaluate(ParsedItem item, string? league = null,
        DateTimeOffset? now = null, TradeStatCatalog? catalog = null, PseudoStats? pseudo = null) =>
        _community?.Evaluate(item, league, now ?? DateTimeOffset.UtcNow, catalog ?? _catalog, pseudo) ?? HighlightEvaluation.Empty;

}

public sealed record HighlightRuleLoad(HighlightRules Rules, string? Warning)
{
    public bool IsPersonal { get; init; }
}

// The bundled default is read-only. Only explicit Save creates a personal file.
// Selection never merges, upgrades or writes rules.
public sealed class HighlightRuleStore(string defaultPath, string localPath)
{
    public string DefaultPath { get; } = defaultPath;
    public string LocalPath { get; } = localPath;
    private string? _defaultText, _activeText;
    private HighlightRules? _defaultRules;
    // Keep one effective pack per store. Compare actual file contents so a same-size
    // edit within the timestamp resolution is visible on the very next inspection.
    private sealed record Resolved(HighlightRules Bundled, string PersonalText, HighlightRuleLoad Result);
    private Resolved? _resolved;

    private static bool SameDocument(string a, string b) =>
        a == b || JsonNode.DeepEquals(JsonNode.Parse(a),JsonNode.Parse(b));

    public static string ReadBounded(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length > HighlightRules.MaxFileBytes) throw new InvalidDataException("Highlight rules exceed 256 KiB.");
        byte[] bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new IOException("Highlight rules changed while reading. Inspect again.");
        return new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
    }
    private static bool Recoverable(Exception ex) => ex is IOException or UnauthorizedAccessException or
        JsonException or InvalidDataException or ArgumentException or NotSupportedException or InvalidOperationException or KeyNotFoundException;

    internal static void AtomicWrite(string path,string text)
    {
        var full=Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string temporary=full+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllText(temporary,text,new UTF8Encoding(false,true));
            File.Move(temporary,full,overwrite:true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private HighlightRules ReadDefault()
    {
        var text=DefaultText();
        if (_defaultRules is null || _defaultText!=text)
        {
            _defaultRules=HighlightRules.Parse(text);
            _defaultText=text;
        }
        return _defaultRules;
    }
    // A personal pack overrides matching rule IDs, but must not hide newly shipped
    // default rules. Merge only in memory; the user's file and export stay untouched.
    private static string WithNewBundledRules(string personalText, string bundledText)
    {
        var personal = JsonNode.Parse(personalText)!.AsObject();
        var bundled = JsonNode.Parse(bundledText)!.AsObject();
        var personalRules = personal["rules"]!.AsArray();
        var known = personalRules.Select(r => (string?)r?["id"])
            .ToHashSet(StringComparer.Ordinal);
        if (personal["deletedRuleIds"] is JsonArray deleted)
            foreach (var entry in deleted) known.Add((string?)entry);
        var additions = bundled["rules"]!.AsArray()
            .Where(r => !known.Contains((string?)r?["id"]))
            .ToArray();
        var existingGuides=(personal["strategies"] as JsonArray)?.Select(g=>(string?)g?["id"]).ToHashSet()??[];
        bool newGuide=bundled["strategies"] is JsonArray guides && guides.Any(g=>!existingGuides.Contains((string?)g?["id"]));
        // A saved copy from the old starter can shadow corrected local weapon IDs.
        // Upgrade only exact old conditions. Keep thresholds, enable flags and deletions personal.
        bool corrected=false;
        if((string?)personal["packId"]=="divinetrade.community-starter" &&
           (string?)personal["packVersion"] is "0.6.0-preview" or "2026.12.21.3")
        {
            foreach(var rule in personalRules)
            {
                var id=(string?)rule?["id"];
                if(id is not ("magic-plate-piercer-phys-speed" or "magic-holy-sword-phys-speed"))continue;
                var shipped=bundled["rules"]!.AsArray().FirstOrDefault(r=>(string?)r?["id"]==id);
                if(shipped?["when"] is not JsonObject condition || condition["all"] is not JsonArray)continue;
                var prior=condition.DeepClone();
                var speed=prior["all"]!.AsArray().Select(c=>c?["tradeStat"])
                    .FirstOrDefault(stat=>(string?)stat?["id"]=="explicit.stat_210067635");
                if(speed is null)continue;
                speed["id"]="explicit.stat_681332047";
                if(!JsonNode.DeepEquals(rule!["when"],prior))continue;
                rule["when"]=condition.DeepClone();
                corrected=true;
            }
        }
        if(additions.Length==0 && !newGuide)return corrected?personal.ToJsonString():personalText;
        var personalSources = personal["sources"]!.AsArray();
        var sourceIds = personalSources.Select(r => (string?)r?["id"]).ToHashSet(StringComparer.Ordinal);
        foreach (var source in bundled["sources"]!.AsArray())
            if (sourceIds.Add((string?)source?["id"])) personalSources.Add(source!.DeepClone());
        var strategies = personal["strategies"] as JsonArray ?? new JsonArray();
        personal["strategies"] = strategies;
        var strategyIds = strategies.Select(r => (string?)r?["id"]).ToHashSet(StringComparer.Ordinal);
        if (bundled["strategies"] is JsonArray bundledStrategies)
            foreach (var strategy in bundledStrategies)
                if (strategyIds.Add((string?)strategy?["id"])) strategies.Add(strategy!.DeepClone());
        foreach (var rule in additions) personalRules.Add(rule!.DeepClone());
        return personal.ToJsonString();
    }

    private static void CheckCompatibility(HighlightRules personal,HighlightRules bundled)
    {
        if(personal.SchemaVersion!=bundled.SchemaVersion ||
           !string.Equals(personal.GameVersion,bundled.GameVersion,StringComparison.Ordinal))
            throw new InvalidDataException($"Config version mismatch: personal game {personal.GameVersion??"unknown"} (schema {personal.SchemaVersion}), expected {bundled.GameVersion??"unknown"} (schema {bundled.SchemaVersion}).");
    }
    public HighlightRules ValidateCompatible(string text)
    {
        var parsed=HighlightRules.Parse(text);
        CheckCompatibility(parsed,ReadDefault());
        return parsed;
    }
    public HighlightRuleLoad Load()
    {
        _activeText=null;
        HighlightRules bundled;
        try { bundled=ReadDefault(); }
        catch(Exception ex) when(Recoverable(ex))
        { return new(HighlightRules.Empty,"Default config unavailable. Highlights disabled. "+ex.Message); }

        _activeText=_defaultText;
        if(!File.Exists(LocalPath)) return new(bundled,null);
        try
        {
            var text=ReadBounded(LocalPath);
            if (_resolved is not { } cached || !ReferenceEquals(cached.Bundled,bundled) || cached.PersonalText != text)
            {
                var result = ResolvePersonal(text,bundled);
                _resolved = new(bundled,text,result);
            }
            if (_resolved.Result.IsPersonal) _activeText=text;
            return _resolved.Result;
        }
        catch(Exception ex) when(Recoverable(ex))
        { return new(bundled,"Personal config not loaded; using default. Personal file retained. "+ex.Message); }
    }

    private HighlightRuleLoad ResolvePersonal(string text, HighlightRules bundled)
    {
        if (text == _defaultText) return new(bundled,null);
        var personal = HighlightRules.Parse(text);
        if (SameDocument(text,_defaultText!)) return new(bundled,null);
        CheckCompatibility(personal,bundled);
        var merged = WithNewBundledRules(text,_defaultText!);
        return new(merged == text ? personal : HighlightRules.Parse(merged),null) { IsPersonal=true };
    }

    // Explicit reset archives the personal file and removes it from selection.
    public HighlightRuleLoad Activate(string text)
    {
        var parsed=ValidateCompatible(text);
        if(SameDocument(text,_defaultText!))
        {
            if(File.Exists(LocalPath)) File.Move(LocalPath,LocalPath+".previous.json",overwrite:true);
            return new(ReadDefault(),null);
        }
        if(File.Exists(LocalPath)) File.Copy(LocalPath,LocalPath+".previous.json",overwrite:true);
        AtomicWrite(LocalPath,text);
        return new(parsed,null) { IsPersonal=true };
    }
    internal string? InstalledText { get; set; }
    public string DefaultText() => InstalledText??ReadBounded(DefaultPath);
    public string EditorText()
    {
        var text=ExportText();
        return text==_defaultText ? text : WithNewBundledRules(text,_defaultText!);
    }
    public string ExportText()
    {
        Load();
        return _activeText ?? throw new InvalidDataException("No valid highlight pack to export.");
    }
}
