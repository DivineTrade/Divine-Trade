// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace DivineTrade.Core;


// Declarative preferences, NOT a trade mapping catalog. No identifiers sent to the server,
// scripts, expressions, URLs, absolute stat values or arbitrary matching regexes in a profile.
public sealed record SmartFilterRule(string Category, string Archetype, string Mode, string Selector,
    bool Enabled, string Bound, int? Percent, int Priority, string Reason, int? Threshold = null);
public sealed record SmartFilterProfile(int SchemaVersion, string Language, string Name, string Author,
    string Revision, SmartFilterRule[] Rules);
public sealed record SmartFilterLayers(SmartFilterProfile Official, SmartFilterProfile? Community,
    SmartFilterProfile? Personal, string Warning)
{
    public string Description => Official.Name + (Community is null ? "" : " + " + Community.Name) +
        (Personal is null ? "" : " + personal overrides");
}
public static class SmartProfiles
{
    public const int MaxBytes = 512_000;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false, MaxDepth = 16, WriteIndented = true
    };
    private static readonly Regex Key = new(@"\A(?:pseudo:[a-z0-9-]{1,80}|mapping:[A-Za-z0-9_.-]{1,120})\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    internal static bool ValidSelector(string? s) => s is "pdps" or "edps" or "dps" or "aps" or "ilvl" or "mapped-exact" || s is {Length: <= 128} && Key.IsMatch(s);
    public static SmartFilterProfile Empty(string name) => new(1, "en", name, "Local", "1", []);
    public static SmartFilterProfile Validate(SmartFilterProfile p)
    {
        static bool Text(string? s, int max) => !string.IsNullOrWhiteSpace(s) && s.Length <= max && !s.Any(char.IsControl);
        if (p.SchemaVersion != 1 || p.Language != "en" || !Text(p.Name, 80) || !Text(p.Author, 80) ||
            !Text(p.Revision, 80) || p.Rules is not {Length: <= 1000}) throw new InvalidDataException("Invalid smart filter profile.");
        var keys = new HashSet<(string, string, string, string)>();
        foreach (var r in p.Rules)
        {
            if (r is null || !Text(r.Category, 80) || (r.Category != "*" && r.Category.Contains('*')) ||
                r.Archetype is not ("*" or "physical" or "elemental" or "mixed" or "general") ||
                (r.Mode == "Category"
                    ? !InspectionDefaults.ValidRule(r)
                    : r.Mode is not ("Smart" or "Broad" or "Exact") || !ValidSelector(r.Selector) || r.Threshold != null) ||
                !keys.Add((r.Category, r.Archetype, r.Mode, r.Selector)) || r.Priority is < 0 or > 100 || !Text(r.Reason, 240) ||
                !(r.Bound switch { "automatic" => r.Mode=="Category" && r.Percent is null, "minimumPercent" => r.Percent is >= 1 and <= 100,
                    "minimumExact" or "maximumExact" or "presence" => r.Percent is null, _ => false }) ||
                (r.Selector == "mapped-exact" && (r.Mode != "Exact" || r.Bound != "presence")) ||
                ((r.Selector is "pdps" or "edps" or "dps" or "aps" or "ilvl") && r.Bound == "presence"))
                throw new InvalidDataException("Invalid or duplicate smart filter rule (scope, selector, bounds or priority).");
        }
        return p;
    }
    public static SmartFilterProfile Read(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length is <= 0 or > MaxBytes) throw new InvalidDataException("Invalid profile file size.");
        using var doc = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 16 });
        RejectDuplicateProperties(doc.RootElement);
        return Validate(doc.RootElement.Deserialize<SmartFilterProfile>(Json) ?? throw new InvalidDataException("Missing profile."));
        static void RejectDuplicateProperties(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var member in element.EnumerateObject())
                {
                    if (!names.Add(member.Name)) throw new InvalidDataException("Duplicate JSON property: " + member.Name);
                    RejectDuplicateProperties(member.Value);
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
                foreach (var child in element.EnumerateArray()) RejectDuplicateProperties(child);
        }
    }
    public static void Write(string path, SmartFilterProfile profile)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(Validate(profile), Json);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Profile is too large.");
        string full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string temp = full + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes); stream.Flush(true); }
            File.Move(temp, full, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

// Each layer is a complete local document. Invalid imported documents cannot replace a valid one.
public sealed class SmartProfileStore(string officialPath, string localDirectory)
{
    public string CommunityPath => Path.Combine(localDirectory, "smart-filter-community.json");
    public string PersonalPath => Path.Combine(localDirectory, "smart-filter-overrides.json");
    public SmartFilterLayers Load()
    {
        var warnings = new List<string>();
        SmartFilterProfile? TryRead(string path, string layer, bool required)
        {
            try
            {
                if (!required && !File.Exists(path)) return null;
                return SmartProfiles.Read(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException)
            { warnings.Add(layer + " ignored: " + ex.Message); return null; }
        }
        var official = TryRead(officialPath, "Official defaults", true);
        if (official is null) return new(SmartProfiles.Empty("Safe fallback (identity only)"), null, null, string.Join("\n", warnings));
        var community = TryRead(CommunityPath, "Community profile", false);
        var personal = TryRead(PersonalPath, "Personal overrides", false);
        return new(official, community, personal, string.Join("\n", warnings));
    }
    public void Import(string path, bool personal) => SmartProfiles.Write(personal ? PersonalPath : CommunityPath, SmartProfiles.Read(path));
    public void Clear(bool personal)
    {
        string path = personal ? PersonalPath : CommunityPath;
        if (File.Exists(path)) File.Delete(path);
    }
}

