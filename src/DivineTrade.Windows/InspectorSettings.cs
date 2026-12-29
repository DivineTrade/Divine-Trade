// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DivineTrade.Windows;

// Local user preferences, not game data. Ctrl+C is reserved for the copy transaction.
internal sealed class InspectorSettings
{
    public int SchemaVersion { get; init; } = 1;
    public string InspectKey { get; init; } = "D";
    public bool AdvancedCopy { get; init; } = true;
    [JsonInclude] public bool ShowRunningIndicator { get; private set; } = true;
    public bool Interactive { get; init; } = true;
    public bool ShowTimings { get; init; } = true;
    public bool EnableLocalLogs { get; init; } = false;
    [JsonIgnore] public string Shortcut => "Ctrl+" + InspectKey.ToUpperInvariant();
    [JsonIgnore] public uint VirtualKey => char.ToUpperInvariant(InspectKey[0]);
    public bool IsValid() => SchemaVersion == 1 && InspectKey is { Length: 1 } &&
        (InspectKey[0] is >= 'A' and <= 'Z' or >= 'a' and <= 'z') &&
        char.ToUpperInvariant(InspectKey[0]) != 'C';
    private static string? _isolatedRoot;
    internal static string RuntimePath => _isolatedRoot is null
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DivineTrade")
        : Path.Combine(_isolatedRoot,"runtime");
    // The WPF smoke executable uses an isolated profile before any settings,
    // rule store or history objects are initialized.
    internal static void UseIsolatedProfile(string root)
    {
        if(Personal.IsValueCreated || _isolatedRoot!=null)throw new InvalidOperationException("Profile already initialized.");
        _isolatedRoot=Path.GetFullPath(root);
    }
    private static readonly Lazy<string> Personal=new(ResolveDirectory);
    internal static string DirectoryPath=>Personal.Value;
    internal static string? PathWarning {get; private set;}
    private static string ResolveDirectory()
    {
        if(_isolatedRoot is not null)return Path.Combine(_isolatedRoot,"personal");
        try
        {
            using var pack=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"data","community-rules.json")));
            var version=pack.RootElement.GetProperty("gameVersion").GetString()??"";
            return PrepareDirectory(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolderOption.DoNotVerify),RuntimePath,version);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException
            or System.Collections.Generic.KeyNotFoundException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            PathWarning="Personal folder unavailable. Using "+RuntimePath+". "+ex.Message;
            return RuntimePath;
        }
    }
    internal static string PrepareDirectory(string documents,string legacy,string version)
    {
        if(!Path.IsPathFullyQualified(documents) || !Version.TryParse(version,out var parsed) || parsed.ToString()!=version)
            throw new InvalidDataException("Invalid Documents folder or game version.");
        var target=Path.Combine(documents,"My Games","Path of Exile 2","Divine Trade",version);
        Directory.CreateDirectory(target);
        // Only the pre-versioned 1.0 release stored preferences in LocalAppData.
        // Mark completion so resetting a personal pack cannot resurrect its old copy.
        var marker=Path.Combine(target,".migration-complete");
        if(version=="1.0" && !File.Exists(marker))
        {
            foreach(var name in new[]{"settings.json","chat-hotkeys.json","price-check-settings.json",
                "community-rules.json","trade-mappings.en.json","trade-league.txt","search-history.json"})
            {
                var old=Path.Combine(legacy,name);
                var dest=Path.Combine(target,name);
                if(!File.Exists(old) || File.Exists(dest))continue;
                var temp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
                try { File.Copy(old,temp); File.Move(temp,dest); }
                finally { if(File.Exists(temp))File.Delete(temp); }
            }
            File.WriteAllText(marker,"1.0");
        }
        return target;
    }
    // The profile root belongs to the player. Only rules and item data depend on the game version.
    private static readonly Lazy<string> Shared=new(() =>
    {
        var versionFolder=DirectoryPath;
        if(versionFolder==RuntimePath)return RuntimePath;
        var root=Path.GetDirectoryName(versionFolder)!;
        try { return PrepareSettings(root); }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {
            PathWarning="Shared settings migration incomplete. "+ex.Message;
            return Path.Combine(root,"Settings");
        }
    });
    internal static string PrepareSettings(string root)
    {
        var shared=Path.Combine(root,"Settings");
        Directory.CreateDirectory(shared);
        // Same-volume moves keep the original bytes. A retry only handles remaining files.
        foreach(var name in new[]{"settings.json","chat-hotkeys.json","price-check-settings.json"})
        {
            var old=Path.Combine(root,"1.0",name);
            var target=Path.Combine(shared,name);
            if(File.Exists(old) && !File.Exists(target))File.Move(old,target);
        }
        return shared;
    }
    internal static string Preference(string name)
    {
        var shared=Shared.Value;
        var target=Path.Combine(shared,name);
        if(shared==RuntimePath || File.Exists(target))return target;
        var old=Path.Combine(Path.GetDirectoryName(shared)!,"1.0",name);
        return File.Exists(old)?old:target;
    }
    internal static string FilePath => Preference("settings.json");
    internal void SaveIndicator(bool visible,string path)
    {
        if (visible==ShowRunningIndicator) return;
        var options=new JsonSerializerOptions {PropertyNameCaseInsensitive=true,WriteIndented=true};
        var json=File.Exists(path) ? File.ReadAllText(path) : JsonSerializer.Serialize(this);
        if (JsonSerializer.Deserialize<InspectorSettings>(json,options)?.IsValid()!=true)
            throw new InvalidDataException("Check settings.json before changing the in-game icon.");
        var node=System.Text.Json.Nodes.JsonNode.Parse(json,
            new System.Text.Json.Nodes.JsonNodeOptions {PropertyNameCaseInsensitive=true})!.AsObject();
        node[nameof(ShowRunningIndicator)]=visible;
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(temp,node.ToJsonString(options));
            File.Move(temp,path,true);
            ShowRunningIndicator=visible;
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
    }

    internal static InspectorSettings Load(out string? warning)
    {
        _ = Shared.Value;
        warning=PathWarning;
        try
        {
            if (!File.Exists(FilePath))
            {
                var defaults = new InspectorSettings();
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(defaults, new JsonSerializerOptions { WriteIndented = true }));
                return defaults;
            }
            var settings = JsonSerializer.Deserialize<InspectorSettings>(File.ReadAllText(FilePath), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (settings is not null && settings.IsValid()) return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException) { }
        warning = "Settings could not be loaded. Defaults are active; your existing file was not overwritten.";
        return new InspectorSettings();
    }
}
