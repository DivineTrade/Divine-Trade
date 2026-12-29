// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Text.Json;
using DivineTrade.Core;

namespace DivineTrade.Windows;

// Local search and inspector feedback preferences. Separate from shareable rules and item drafts.
internal sealed record PriceCheckSettings(string League, SmartSearchMode Mode = SmartSearchMode.Category,
    string Listing = "securable", string Corruption = "any", int ManualMinimumPercent = 90)
{
    internal static readonly string[] ListingValues=["available","securable","online","any"];
    internal static readonly string[] ListingLabels=["Instant + in person","Instant Buyout","In person","All listings"];
    internal static string ListingLabel(string value)=>Array.IndexOf(ListingValues,value) is int i && i>=0 ? ListingLabels[i] : value;
    public Guid? ContributorKey { get; init; }
    public bool AutoUpdateApp { get; init; } = true;
    public bool AutoUpdateRules { get; init; } = true;
    public bool SetupComplete { get; init; }
    public string ContributorName { get; init; } = "";
    public int SchemaVersion { get; init; } = 1;
    public bool AutoSearchUniques { get; init; }
    public bool SaveSearchHistory { get; init; }
    public bool AutoSearchCommunity { get; init; }
    public bool AutoSearchEndgame { get; init; }
    public string MarketCurrency { get; init; } = "Auto";
    public bool ShowEconomyReferences { get; init; }
    public bool HighlightAnimation { get; init; } = true;
    public bool HighlightSound { get; init; } = true;
    public int HighlightVolumePercent { get; init; } = 50;
    public string? HighlightSoundPath { get; init; }
    public bool HighlightOncePerItem { get; init; } = true;
    internal static string FilePath => InspectorSettings.Preference("price-check-settings.json");
    internal bool IsValid() => ContributorName is {Length: <=50} && !Array.Exists(ContributorName.ToCharArray(),char.IsControl) && SchemaVersion == 1 && MarketCurrency is ("Auto" or "Exalted" or "Chaos" or "Divine") && TradeLeagueOptions.IsValidName(League) &&
        Enum.IsDefined(Mode) && (Listing is "available" or "securable" or "online" or "any") &&
        (Corruption is "any" or "true" or "false") && ManualMinimumPercent is >= 1 and <= 100 && HighlightVolumePercent is >= 0 and <= 100 &&
        (HighlightSoundPath is null || HighlightSoundPath.Length<=1024 && !Array.Exists(HighlightSoundPath.ToCharArray(),char.IsControl));
    internal static PriceCheckSettings Load(string path, string fallbackLeague, out string? warning)
    {
        warning = null;
        try
        {
            if (!File.Exists(path)) return new(fallbackLeague);
            var value = JsonSerializer.Deserialize<PriceCheckSettings>(File.ReadAllText(path));
            if (value is not null && value.IsValid()) return value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException) { }
        warning = "Invalid price-check settings; defaults active. Existing file was not overwritten.";
        return new(fallbackLeague);
    }
    internal void Save(string path)
    {
        if (!IsValid()) throw new InvalidDataException("Invalid settings. Enter a valid league, minimum percentage (1–100) and volume (0–100).");
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var temp = full + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); File.Move(temp, full, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
