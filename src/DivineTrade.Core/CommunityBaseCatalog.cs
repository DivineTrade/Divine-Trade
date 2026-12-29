// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
namespace DivineTrade.Core;

public sealed class CommunityBaseCatalog
{
    private readonly Dictionary<string,string[]> _classes;
    private CommunityBaseCatalog(Dictionary<string,string[]> classes)=>_classes=classes;
    public static CommunityBaseCatalog Empty { get; }=new(new(StringComparer.OrdinalIgnoreCase));
    public IReadOnlyList<string> Categories => _classes.Keys.Concat(TradeCategories.ItemClasses)
        .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();
    public IReadOnlyList<string> Bases(string? itemClass=null) => (string.IsNullOrEmpty(itemClass)
        ? _classes.Values.SelectMany(x=>x) : _classes.GetValueOrDefault(itemClass,[]))
        .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();
    public static CommunityBaseCatalog Load(string path)
    {
        using var stream=File.OpenRead(path);
        if(stream.Length is <=0 or >1_000_000) throw new InvalidDataException("Invalid Community base catalog size.");
        using var json=JsonDocument.Parse(stream);
        if(json.RootElement.GetProperty("schemaVersion").GetInt32()!=1) throw new InvalidDataException("Unsupported Community base catalog.");
        var classes=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
        foreach(var entry in json.RootElement.GetProperty("classes").EnumerateObject())
        {
            var names=entry.Value.EnumerateArray().Select(v=>v.GetString()??"").ToArray();
            if(string.IsNullOrWhiteSpace(entry.Name) || entry.Name.Length>100 ||
                names.Length>1000 || names.Any(n=>string.IsNullOrWhiteSpace(n)||n.Length>100||n.Any(char.IsControl)) ||
                names.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=names.Length || !classes.TryAdd(entry.Name,names))
                throw new InvalidDataException("Invalid base catalog entry: "+entry.Name);
        }
        if(classes.Count is <1 or >100) throw new InvalidDataException("Invalid base catalog class count.");
        return new(classes);
    }
}
