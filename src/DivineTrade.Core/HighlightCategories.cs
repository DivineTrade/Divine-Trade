// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DivineTrade.Core;

internal static class BundledConfig
{
    internal static T Read<T>(string file, Func<T,bool> valid) where T:class
    {
        T Parse(Stream input)
        {
            if(input.Length>131072) throw new InvalidDataException(file);
            using var doc=JsonDocument.Parse(input);
            CommunityRulePack.RejectDuplicateKeys(doc.RootElement);
            var data=doc.RootElement.Deserialize<T>(JsonSerializerOptions.Web);
            return data!=null && valid(data) ? data : throw new InvalidDataException(file);
        }
        try
        {
            using var stream=File.OpenRead(Path.Combine(AppContext.BaseDirectory,"data",file));
            return Parse(stream);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            System.Diagnostics.Trace.TraceWarning($"Using embedded {file}: {ex.Message}");
            using var embedded=typeof(BundledConfig).Assembly.GetManifestResourceStream(file)!;
            return Parse(embedded);
        }
    }
}

public sealed record HighlightCategoryDefinition(string Id,string Label,string Glyph,string Color,string Info,int Priority,string Icon)
{
    public string Motion { get; init; } = "pulse";
    public string? Risk {get;init;}
    public bool IdentifiedUniqueOnly {get;init;}
    public string[] ExcludedStates {get;init;}=[];
}
public static class HighlightCategories
{
    public static readonly IReadOnlyDictionary<string,HighlightCategoryDefinition> All=
        BundledConfig.Read<HighlightCategoryDefinition[]>("highlight-categories.json", rows=>
            rows.Length is >0 and <=64 && rows.All(r=>r!=null &&
                Regex.IsMatch(r.Id??"", @"\A[a-z][a-z0-9-]{0,62}\z") &&
                Regex.IsMatch(r.Color??"", @"\A#[a-fA-F0-9]{6}\z") &&
                r.ExcludedStates is {Length:<=12} && r.ExcludedStates.All(s=>s is "Corrupted" or "Twice Corrupted" or "Mirrored" or "Unmodifiable" or "Sanctified" or "Unidentified" or "Fractured") &&
                r.Risk is not {Length:>300} &&
                r.Label is {Length:>0 and <=80} && r.Info is {Length:>0 and <=800} &&
                r.Motion is "forge" or "juice" or "crowned" or "cadiro" or "pulse" or "strike" or "spin" or "shatter" or "assemble" or "roll" or "focus" or "join" &&
                r.Glyph is {Length:>0 and <=8} && r.Icon is "forge" or "juice" or "crowned" or "cadiro" or "target" or "anvil" or "orb" or "tablet" or "star" or "links" or "mask" or "vaal") &&
            rows.Select(r=>r.Id).Distinct().Count()==rows.Length).ToDictionary(r=>r.Id);
    public static HighlightCategoryDefinition? Find(string id)=>All.GetValueOrDefault(id);
}
