// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DivineTrade.Core;

// A release is one bounded JSON document. Never unpack files or activate a
// partially downloaded catalog. Switch only on startup, outside the hotkey path.
public sealed class CommunityUpdates(HighlightRuleStore store)
{
    private sealed record Release(Version Version,string Text,Dictionary<string,RuleCreator> Profiles);
    private string PathName=>store.LocalPath+".update.json";
    private readonly object _gate=new();
    public string? Warning {get;private set;}
    public static bool Recoverable(Exception ex)=>ex is IOException or InvalidDataException or JsonException or
        ArgumentException or FormatException or InvalidOperationException or UnauthorizedAccessException or
        KeyNotFoundException or NotSupportedException or HttpRequestException or OperationCanceledException or OverflowException;

    private const int Limit=400*1024;
    private static string Read(Stream input)
    {
        using(input)
        {
            byte[] data=new byte[Limit+1];
            int length=input.ReadAtLeast(data,data.Length,false);
            if(length>Limit)throw new InvalidDataException("Community update too large.");
            return new UTF8Encoding(false,true).GetString(data,0,length);
        }
    }

    public static void VerifyFile(string path,string baseline)
    {
        var updates=new CommunityUpdates(new HighlightRuleStore(baseline,baseline+".unused"));
        updates.Validate(Read(File.OpenRead(path)));
    }
    private Release Validate(string json)
    {
        using var doc=JsonDocument.Parse(json,new JsonDocumentOptions { MaxDepth=18 });
        var root=doc.RootElement;
        CommunityRulePack.RejectDuplicateKeys(root);
        if(root.ValueKind!=JsonValueKind.Object || root.EnumerateObject().Count()!=3 ||
            !root.TryGetProperty("format",out var format) || format.ValueKind!=JsonValueKind.Number || !format.TryGetInt32(out int n) || n!=1 ||
            !root.TryGetProperty("profiles",out var profiles) || !root.TryGetProperty("pack",out var pack) ||
            pack.ValueKind!=JsonValueKind.Object || pack.TryGetProperty("deletedRuleIds",out _) || !pack.TryGetProperty("schemaVersion",out var schema) ||
            schema.ValueKind!=JsonValueKind.Number || !schema.TryGetInt32(out int s) || s!=2)
            throw new InvalidDataException("Expected a DivineTrade community release (format 1).");
        string text=pack.GetRawText();
        if(Encoding.UTF8.GetByteCount(text)>HighlightRules.MaxFileBytes || Encoding.UTF8.GetByteCount(profiles.GetRawText())>131072)
            throw new InvalidDataException("Community data exceeds the size limit.");
        var catalog=RuleCreator.Parse(profiles,true);
        using var baseline=JsonDocument.Parse(HighlightRuleStore.ReadBounded(store.DefaultPath));
        if(RuleCreator.BundledIds.Except(catalog.Keys).Any())throw new InvalidDataException("Missing bundled creator.");
        if(catalog.Count==0 || !pack.TryGetProperty("packId",out var id) || id.GetString()!=baseline.RootElement.GetProperty("packId").GetString())
            throw new InvalidDataException("Wrong community pack.");
        var parsed=CommunityRulePack.Parse(pack,catalog);
        if(parsed.GameVersion!=baseline.RootElement.GetProperty("gameVersion").GetString() ||
            !Version.TryParse(parsed.Version,out var version) || version.Revision<0)
            throw new InvalidDataException("Incompatible game or community version.");
        return new(version,text,catalog);
    }

    private Version BundledVersion()
    {
        var version=HighlightRules.Parse(HighlightRuleStore.ReadBounded(store.DefaultPath)).PackVersion;
        if(!Version.TryParse(version,out var parsed) || parsed.Revision<0)
            throw new InvalidDataException("Bundled community-rules.json needs packVersion YYYY.M.D.revision.");
        return parsed;
    }

    private Release? Best()
    {
        var minimum=BundledVersion();
        Release? best=null;
        foreach(var file in new[]{PathName,PathName+".previous"})
        {
            if(!File.Exists(file))continue;
            try
            {
                var item=Validate(Read(File.OpenRead(file)));
                if(item.Version>(best?.Version??minimum))best=item;
            }
            catch(Exception ex) when(Recoverable(ex))
            { Warning="Invalid community update ignored. Using last compatible data."; }
        }
        return best;
    }

    public void LoadInstalled()
    {
        try
        {
            Warning=null;
            var active=Best();
            if(active==null)return;
            RuleCreator.Installed=active.Profiles;
            store.InstalledText=active.Text;
        }
        catch(Exception ex) when(Recoverable(ex)){Warning="Community update unavailable. "+ex.Message;}
    }

    public bool Stage(Stream input)
    {
        string json=Read(input);
        lock(_gate)
        {
            var candidate=Validate(json);
            var prior=Best();
            if(candidate.Version<=(prior?.Version??BundledVersion()))return false;
            if(prior!=null)
            {
                if(prior.Profiles.Keys.Except(candidate.Profiles.Keys).Any())
                    throw new InvalidDataException("Update removed a published creator ID.");
                if(File.Exists(PathName))
                {
                    string? previous=null;
                    try { var raw=Read(File.OpenRead(PathName)); if(Validate(raw).Version==prior.Version)previous=raw; }
                    catch(Exception ex) when(Recoverable(ex)) { }
                    if(previous!=null)HighlightRuleStore.AtomicWrite(PathName+".previous",previous);
                }
            }
            HighlightRuleStore.AtomicWrite(PathName,json);
            return true;
        }
    }

    public async Task<bool> DownloadAsync(string repository,CancellationToken token=default)
    {
        if(!Regex.IsMatch(repository,@"\A[A-Za-z0-9_-]+/[A-Za-z0-9_.-]+\z") || repository.EndsWith("/..") || repository.EndsWith("/."))
            return false;
        using var http=new HttpClient(new HttpClientHandler { UseCookies=false }) { Timeout=TimeSpan.FromSeconds(15),MaxResponseContentBufferSize=Limit };
        var bytes=await http.GetByteArrayAsync($"https://github.com/{repository}/releases/download/community-v1/DivineTrade-community.json",token);
        token.ThrowIfCancellationRequested();
        return Stage(new MemoryStream(bytes));
    }
}
