// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace DivineTrade.Core;

// Shipped, reviewed data. Never downloads mappings or guesses IDs by similarity.
public sealed record TradeTemplateAlias(string ClipboardTemplate, string TradeTemplate);
public sealed record TradeContextRule
{
    public required string Key { get; init; }
    public required string Template { get; init; }
    public string[]? Rarities { get; init; }
    public string[]? Categories { get; init; }
    public string[]? CategoryPrefixes { get; init; }
    public string[]? Kinds { get; init; }
    public string[]? Sources { get; init; }
    public string[]? Tags { get; init; }
    public string? UniqueName { get; init; }
    public string? RequiredProperty { get; init; }
    public bool Advanced { get; init; }
    public bool Local { get; init; }
    public string? PreferredHash { get; init; }
    public string[]? AllowedHashes { get; init; }
    public string[]? FallbackReplacement { get; init; }
    public bool NegativeUnits { get; init; }

    internal bool Applies(TradeFilterRow row, string normalized, ModifierGroup? group, ParsedItem? item, bool rulePreview=false)
    {
        if(row.Field!=TradeField.ExactStat || !Template.Equals(normalized,StringComparison.OrdinalIgnoreCase)) return false;
        if(Advanced && group?.IsAdvanced!=true) return false;
        if(Kinds is not null && !Kinds.Contains(CanonicalStatResolver.CandidateKind(group)?.ToString()??"",StringComparer.Ordinal)) return false;
        if(Sources is not null && (group is null || !Sources.Contains(group.Source?.Trim()??"",StringComparer.OrdinalIgnoreCase))) return false;
        if(Tags is not null && (group is null || group.Tags.Count!=Tags.Length || !group.Tags.SequenceEqual(Tags,StringComparer.OrdinalIgnoreCase))) return false;
        if(Rarities is not null && (item is null || !Rarities.Contains(item.Rarity,StringComparer.OrdinalIgnoreCase))) return false;
        if(UniqueName is not null && item?.Name!=UniqueName) return false;
        var category=item is null?null:TradeCategories.ForItemClass(item.ItemClass)?.Id;
        if(Categories is not null && (category is null || !Categories.Contains(category,StringComparer.Ordinal))) return false;
        if(CategoryPrefixes is not null && (category is null || !CategoryPrefixes.Any(p=>category.StartsWith(p,StringComparison.Ordinal)))) return false;
        // A rule has no inspected properties. Only infer locality for the reviewed category-specific affix.
        bool localByClass=rulePreview && Local && CategoryPrefixes is {Length:>0} && category!=null;
        if(!localByClass && RequiredProperty is not null && (item is null || !item.Properties.Any(p=>p.Label.Equals(RequiredProperty,StringComparison.OrdinalIgnoreCase)))) return false;
        return true;
    }
}

public sealed record AlternativeStat(string Template,string[] Ids,string? UniqueName,string? BaseType);
public sealed record CollisionOption
{
    public required string Hash {get;init;}
    public string? Category {get;init;}
    public string? Rarity {get;init;}
    public string? BaseType {get;init;}
    public string? UniqueName {get;init;}
    public string? Source {get;init;}
    public string? Suffix {get;init;}
    public bool Fallback {get;init;}
    public bool ExcludeUnique {get;init;}
    internal bool Applies(ParsedItem item,ModifierGroup? group)
    {
        var category=TradeCategories.ForItemClass(item.ItemClass)?.Id;
        if(Category!=null && !(Category.EndsWith('.') ? category?.StartsWith(Category,StringComparison.Ordinal)==true : category==Category))return false;
        if(Fallback && category==null)return false;
        if(ExcludeUnique && item.Rarity=="Unique")return false;
        if(Source=="explicit" && group?.Kind is not (ModifierKind.Prefix or ModifierKind.Suffix or ModifierKind.Explicit or ModifierKind.Unique))return false;
        if(Source!=null && Source!="explicit" && !(group?.Kind.ToString().Equals(Source,StringComparison.OrdinalIgnoreCase)==true ||
            string.Equals(group?.Source,Source,StringComparison.OrdinalIgnoreCase)))return false;
        return (Rarity==null || Rarity==item.Rarity) && (UniqueName==null || UniqueName==item.Name && item.Rarity=="Unique") &&
            (BaseType==null || BaseType==(item.CanonicalBaseType??item.BaseType));
    }
}
public sealed record CollisionRule(string Template, CollisionOption[] Options);
public sealed record TradeOverrideDocument(int SchemaVersion,string GameVersion,TradeTemplateAlias[] Aliases,string[] SignedTemplates,
    TradeContextRule[] ContextRules,Dictionary<string,string> PseudoIds,string[] RarityAggregateIds,string[] AdditiveIds,
    Dictionary<string,string> ElementalHashes)
{
    public AlternativeStat[] AlternativeStats {get;init;}=[];
    public CollisionRule[] CollisionRules {get;init;}=[];
    public Dictionary<string,string> BasePrefixes {get;init;}=new();
}

public sealed class TradeStatOverrides
{
    private static readonly JsonSerializerOptions Options=new(JsonSerializerDefaults.Web)
    { UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow, RespectRequiredConstructorParameters=true, MaxDepth=12 };
    private static readonly Lazy<TradeStatOverrides> Current=new(LoadDefault);
    public static TradeStatOverrides Default=>Current.Value;
    public TradeOverrideDocument Document { get; }
    public string? Warning { get; private set; }
    private readonly (Regex Pattern,string Template)[] _aliases;
    private readonly (Regex Pattern,string Template)[] _signed;

    private TradeStatOverrides(TradeOverrideDocument doc)
    {
        Document=doc;
        _aliases=doc.Aliases.Select(a=>(Pattern(a.ClipboardTemplate,false),a.TradeTemplate)).ToArray();
        _signed=doc.SignedTemplates.Select(t=>(Pattern(t,true),t)).ToArray();
    }
    private static Regex Pattern(string template,bool signed)=>new(
        "\\A"+Regex.Escape(template).Replace(@"\#","#").Replace("#",signed?@"(-[0-9]+(?:\.[0-9]+)?)":@"([0-9]+(?:\.[0-9]+)?|#)")+"\\z",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);
    private static bool Text(string? s)=>!string.IsNullOrWhiteSpace(s)&&s.Length<=500&&!s.Any(char.IsControl);
    private static bool Hash(string? s)=>s is {Length:>0 and <=20}&&s.All(c=>c is >= '0' and <= '9');
    private static bool ValidId(string? s,bool pseudo=false)=>TradeFilters.IsSupportedStatId(s,pseudo);
    private static bool Distinct(string[]? a)=>a is not null&&a.All(x=>x is not null)&&a.Distinct(StringComparer.OrdinalIgnoreCase).Count()==a.Length;
    private static bool Optional(string[]? a,bool allowEmpty=false)=>a is null|| (a.Length>0&&Distinct(a)&&a.All(x=>Text(x)||allowEmpty&&x==""));
    public static TradeStatOverrides Parse(string json)
    {
        if(json.Length>262144)throw new InvalidDataException("Trade overrides file too large.");
        using var root=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=12});
        CommunityRulePack.RejectDuplicateKeys(root.RootElement);
        var d=JsonSerializer.Deserialize<TradeOverrideDocument>(json,Options)??throw new InvalidDataException("Missing trade overrides.");
        if(d.SchemaVersion!=1||!Text(d.GameVersion)||d.Aliases is null||d.ContextRules is null||d.ContextRules.Length>500||
           d.PseudoIds is null||d.ElementalHashes is null||!Distinct(d.SignedTemplates)||!Distinct(d.RarityAggregateIds)||!Distinct(d.AdditiveIds))
            throw new InvalidDataException("Invalid trade overrides schema/game version.");
        if(d.Aliases.Length>100||d.Aliases.Any(a=>a is null||!Text(a.ClipboardTemplate)||!Text(a.TradeTemplate)||
           a.ClipboardTemplate.Count(c=>c=='#')!=1||a.TradeTemplate.Count(c=>c=='#')!=1||
           a.ClipboardTemplate.Equals(a.TradeTemplate,StringComparison.OrdinalIgnoreCase))||
           d.Aliases.Select(a=>a.ClipboardTemplate).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=d.Aliases.Length||
           d.SignedTemplates.Any(t=>!Text(t)||t.Count(c=>c=='#')!=1))
            throw new InvalidDataException("Invalid trade template aliases.");
        if(d.AlternativeStats is null || d.AlternativeStats.Any(a=>a==null || !Text(a.Template) || !Distinct(a.Ids) ||
            a.Ids.Length is <2 or >12 || a.Ids.Any(id=>!ValidId(id))) ||
            d.BasePrefixes is null || d.BasePrefixes.Any(p=>!Text(p.Key)||!Text(p.Value)) ||
            d.CollisionRules is null || d.CollisionRules.Any(r=>r==null || !Text(r.Template) || r.Options==null ||
                r.Options.Length is <2 or >32 || r.Options.Any(o=>o==null || !Hash(o.Hash) || o.Suffix!=null && !Text(o.Suffix)) ||
                r.Options.Count(o=>o.Fallback)>1) ||
            d.CollisionRules.Select(r=>r.Template).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=d.CollisionRules.Length)
            throw new InvalidDataException("Invalid collision or alternative-stat configuration.");
        var keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var r in d.ContextRules)
        {
            if(r is null||!Text(r.Key)||!keys.Add(r.Key)||!Text(r.Template)||!Optional(r.Rarities)||!Optional(r.Categories)||
               !Optional(r.CategoryPrefixes)||!Optional(r.Kinds)||!Optional(r.Sources,true)||!Optional(r.Tags)||
               (r.Kinds is not null&&r.Kinds.Any(k=>!Enum.TryParse<ModifierKind>(k,out var kind)||kind.ToString()!=k))||
               (r.PreferredHash is null)||
               (r.PreferredHash is not null&&(!Hash(r.PreferredHash)||!Distinct(r.AllowedHashes)||!r.AllowedHashes!.All(Hash)||!r.AllowedHashes.Contains(r.PreferredHash)))||
               (r.FallbackReplacement is not null&&(r.FallbackReplacement.Length!=2||r.FallbackReplacement.Any(string.IsNullOrEmpty)||
                !r.Template.Contains(r.FallbackReplacement[0],StringComparison.OrdinalIgnoreCase)||r.Local))||
               (r.NegativeUnits&&(r.FallbackReplacement is null||r.AllowedHashes?.Length!=1||r.Advanced||r.Rarities is not null||r.Categories is not null||r.CategoryPrefixes is not null||r.Kinds is not null||r.Sources is not null||r.Tags is not null||r.UniqueName is not null||r.RequiredProperty is not null)))
                throw new InvalidDataException("Invalid context mapping: "+r?.Key);
        }
        // Identical selectors with different actions are never an ordering rule.
        var selectors=d.ContextRules.Select(r=>JsonSerializer.Serialize(r with {Key="",Local=false,PreferredHash=null,AllowedHashes=null,FallbackReplacement=null,NegativeUnits=false},Options));
        if(selectors.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=d.ContextRules.Length)
            throw new InvalidDataException("Duplicate context mapping selectors.");
        if(d.PseudoIds.Any(p=>!p.Key.StartsWith("pseudo:",StringComparison.Ordinal)||!ValidId(p.Value,true))||
           d.RarityAggregateIds.Length!=2||d.RarityAggregateIds.Any(id=>!ValidId(id))||
           d.AdditiveIds.Any(id=>!ValidId(id)||!id.StartsWith("explicit.",StringComparison.Ordinal))||
           d.ElementalHashes.Count!=3||new[]{"Fire","Cold","Lightning"}.Any(k=>!d.ElementalHashes.TryGetValue(k,out var hash)||!Hash(hash)))
            throw new InvalidDataException("Invalid aggregate or pseudo mapping IDs.");
        return new(d);
    }
    private static TradeStatOverrides LoadDefault()
    {
        using var stream=typeof(TradeStatOverrides).Assembly.GetManifestResourceStream("DivineTrade.Core.TradeStatOverrides")
            ??throw new InvalidDataException("Missing embedded trade overrides.");
        using var reader=new StreamReader(stream);
        var bundled=Parse(reader.ReadToEnd());
        string path=Path.Combine(AppContext.BaseDirectory,"data","trade-stat-overrides.json");
        if(File.Exists(path))
        {
            try
            {
                if(new FileInfo(path).Length>262144)throw new InvalidDataException("Trade overrides file too large.");
                var loose=Parse(File.ReadAllText(path));
                if(loose.Document.GameVersion!=bundled.Document.GameVersion)
                    throw new InvalidDataException("Trade overrides game version differs from the bundled version.");
                return loose;
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or InvalidOperationException)
            { bundled.Warning="Trade overrides rejected; bundled defaults used. "+ex.Message; }
        }
        return bundled;
    }
    internal string ApplyAlias(string text)
    {
        var matched=_aliases.Select(a=>(Match:a.Pattern.Match(text),a.Template)).Where(a=>a.Match.Success).ToArray();
        return matched.Length==1?matched[0].Template.Replace("#",matched[0].Match.Groups[1].Value):text;
    }
    internal string? SignedShape(string text)=>_signed.FirstOrDefault(a=>a.Pattern.IsMatch(text)).Template;
    internal bool IsSigned(string template)=>Document.SignedTemplates.Contains(template,StringComparer.OrdinalIgnoreCase);
    internal static bool HasHash(string id,string hash)=>id.EndsWith(".stat_"+hash,StringComparison.Ordinal);
    internal bool NegativeUnits(TradeFilterRow row,string id)=>row.Field==TradeField.ExactStat&&
        Document.ContextRules.Any(r=>r.NegativeUnits&&r.Template.Equals(TradeStatCatalog.Normalize(row.Label),StringComparison.OrdinalIgnoreCase)&&HasHash(id,r.PreferredHash!));
    // Report stale IDs at startup; runtime resolution independently checks source/template/candidate identity.
    public string[] MissingIds(TradeStatCatalog catalog)=>Document.PseudoIds.Values.Concat(Document.RarityAggregateIds)
        .Concat(Document.AlternativeStats.SelectMany(a=>a.Ids))
        .Concat(Document.CollisionRules.SelectMany(r=>r.Options).Select(o=>"explicit.stat_"+o.Hash))
        .Concat(Document.AdditiveIds).Concat(Document.ElementalHashes.Values.Select(h=>"explicit.stat_"+h))
        .Concat(Document.ContextRules.Where(r=>r.PreferredHash is not null).SelectMany(r=>r.AllowedHashes!).Select(h=>"explicit.stat_"+h))
        .Distinct(StringComparer.Ordinal).Where(id=>!catalog.ContainsId(id)).ToArray();
}
