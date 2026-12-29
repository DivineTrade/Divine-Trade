// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;

namespace DivineTrade.Core;

// Maintainer-reviewed public league names, not an API response. User preference is separate.
public sealed record TradeLeagueOptions(string DefaultLeague, IReadOnlyList<string> Leagues)
{
    public static TradeLeagueOptions Empty { get; } = new("", Array.Empty<string>());
    public static bool IsValidName(string? name) => name is { Length: > 0 and <= 100 } &&
        name == name.Trim() && name is not ("." or "..") &&
        !name.Any(c => char.IsControl(c) || c is '/' or '\\' or '?' or '#' or '%');

    public static TradeLeagueOptions Load(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        if (root.GetProperty("schemaVersion").GetInt32() != 1)
            throw new InvalidDataException("Unsupported league list schema.");
        var names = root.GetProperty("leagues").EnumerateArray().Select(e => e.GetString() ?? "").ToArray();
        string preferred = root.GetProperty("defaultLeague").GetString() ?? "";
        if (names.Length is < 1 or > 100 || names.Any(n => !IsValidName(n)) ||
            names.Distinct(StringComparer.Ordinal).Count() != names.Length ||
            !names.Contains(preferred, StringComparer.Ordinal))
            throw new InvalidDataException("Invalid league list or default.");
        return new(preferred, Array.AsReadOnly(names));
    }

    public string Select(string? saved) => IsValidName(saved) ? saved! : DefaultLeague;
    public IReadOnlyList<string> Choices(string? saved) => IsValidName(saved) && !Leagues.Contains(saved!, StringComparer.Ordinal)
        ? Leagues.Append(saved!).ToArray() : Leagues;

    public string LoadSelection(string path)
    {
        try { return Select(File.Exists(path) ? File.ReadAllText(path).Trim() : null); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return DefaultLeague; }
    }
}
