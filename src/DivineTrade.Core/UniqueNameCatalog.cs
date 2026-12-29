// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;

namespace DivineTrade.Core;

public static class UniqueNameCatalog
{
    private static bool ValidName(string? name)=>name is { Length: >0 and <=100 } &&
        name==name.Trim() && !name.Any(char.IsControl);
    private static string[] Sorted(IEnumerable<string> names)=>names.Where(ValidName)
        .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n=>n,StringComparer.OrdinalIgnoreCase).ToArray();

    public static string[] LoadBundled(string path)
    {
        using var stream=File.OpenRead(path);
        if(stream.Length>524288)throw new InvalidDataException("Unique list too large.");
        using var doc=JsonDocument.Parse(stream);
        if(doc.RootElement.GetProperty("schemaVersion").GetInt32()!=1)throw new InvalidDataException("Invalid unique list version.");
        var names=doc.RootElement.GetProperty("names").EnumerateArray().Select(n=>n.GetString()??"").ToArray();
        if(names.Length is <400 or >5000 || names.Any(n=>!ValidName(n)))throw new InvalidDataException("Invalid unique list.");
        return Sorted(names);
    }
}
