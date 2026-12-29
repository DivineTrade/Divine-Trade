// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DivineTrade.Core;

public sealed record RuleCreator(string Id,string Name,IReadOnlyDictionary<string,string> Links)
{
    public string? Credential { get; init; }
    public string? AuthorName => Name.Length>0 ? Name : null;
    public string DisplayName => Name.Length>0 ? Name : Credential ?? Links.Values.FirstOrDefault() ?? "Anonymous";
    public static readonly string[] Platforms=["YouTube","Twitch","X","Patreon"];
    public static bool Allowed(string platform,string link) =>
        new ExternalLink(LinkKind.Creator,link,platform).Allowed();

    private static readonly Lazy<Dictionary<string,RuleCreator>> Catalog=new(()=>
    {
        Dictionary<string,RuleCreator>? parsed=null;
        BundledConfig.Read<System.Text.Json.Nodes.JsonArray>("creators.json", rows=>
        {
            using var doc=JsonDocument.Parse(rows.ToJsonString());
            parsed=Parse(doc.RootElement,true);
            return parsed.Count>0;
        });
        return parsed!;
    });

    internal static IEnumerable<string> BundledIds=>Catalog.Value.Keys;
    internal static Dictionary<string,RuleCreator>? Installed { get; set; }
    internal static Dictionary<string,RuleCreator> Read(JsonElement pack,Dictionary<string,RuleCreator>? catalog=null)
    {
        // A later catalog may add a creator already present in an older local pack.
        // Keep both identities so an update never silently changes existing credits.
        var result=new Dictionary<string,RuleCreator>(catalog??Installed??Catalog.Value);
        if(pack.TryGetProperty("creators",out var list))
            foreach(var pair in Parse(list,false))result.Add(pair.Key,pair.Value);
        return result;
    }

    internal static Dictionary<string,RuleCreator> Parse(JsonElement list,bool bundled)
    {
        var result=new Dictionary<string,RuleCreator>();
        string pattern=bundled ? @"\A(?!local-)[a-z0-9][a-z0-9.-]{0,79}\z" : @"\Alocal-[a-f0-9]{32}\z";
        if(list.ValueKind!=JsonValueKind.Array || list.GetArrayLength()>(bundled?500:100))
            throw new InvalidDataException("Invalid creator list.");
        foreach(var entry in list.EnumerateArray())
        {
            if(entry.ValueKind!=JsonValueKind.Object || entry.EnumerateObject().Any(p=>p.Name is not ("id" or "name" or "links" or "credential")) ||
                !entry.TryGetProperty("id",out var key) || key.ValueKind!=JsonValueKind.String ||
                !Regex.IsMatch(key.GetString()!,pattern) ||
                (entry.TryGetProperty("name",out var label) && label.ValueKind!=JsonValueKind.String) ||
                (entry.TryGetProperty("links",out var socials) && socials.ValueKind!=JsonValueKind.Object) ||
                (entry.TryGetProperty("credential",out var role) && role.ValueKind!=JsonValueKind.String))
                throw new InvalidDataException("Invalid creator profile.");
            string name=label.ValueKind==JsonValueKind.String?label.GetString()!:"",id=key.GetString()!;
            string? credential=role.ValueKind==JsonValueKind.String?role.GetString():null;
            if(credential!=null && (credential.Length is 0 or >100 || credential.Trim()!=credential || credential.Any(char.IsControl)))
                throw new InvalidDataException("Use up to 100 characters for the credential.");
            if(name.Length>50 || name.Trim()!=name || name.Any(char.IsControl) ||
                (name.Length>0 && result.Values.Any(c=>c.Name.Equals(name,StringComparison.OrdinalIgnoreCase))) || result.ContainsKey(id))
                throw new InvalidDataException("Use a unique creator name of up to 50 characters.");
            var links=new Dictionary<string,string>();
            if(socials.ValueKind==JsonValueKind.Object)
            foreach(var social in socials.EnumerateObject())
            {
                if(social.Value.ValueKind!=JsonValueKind.String || !Allowed(social.Name,social.Value.GetString()!))
                    throw new InvalidDataException("Enter a valid HTTPS profile URL for "+social.Name+".");
                string url=social.Value.GetString()!.TrimEnd('/');
                if(result.Values.Any(c=>c.Links.Values.Contains(url)))
                    throw new InvalidDataException("That profile is already listed. Select the existing creator.");
                links.Add(social.Name,url);
            }
            result.Add(id,new(id,name,links){Credential=credential});
        }
        return result;
    }
}
