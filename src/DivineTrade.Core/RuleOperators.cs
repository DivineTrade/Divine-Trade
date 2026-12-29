// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Nodes;

namespace DivineTrade.Core;

public enum RuleShape { Conditions, Negation, StatGroup, Selectors, IntegerBounds, TradeStat }
public sealed record RuleBounds(bool Integer, decimal Minimum, decimal Maximum);
public sealed record RuleOperator(string Key, string Label, RuleShape Shape)
{
    public RuleBounds? Bounds { get; init; }
    public IReadOnlyList<string> Choices { get; init; } = [];
    public string DefaultSelector { get; init; } = "";
    public bool GroupPicker { get; init; }
    public bool IncludePositiveChildren { get; init; }
    public bool Weighted { get; init; }
    public bool OptionalStats { get; init; }
    public bool IsGroup => Shape is RuleShape.Conditions or RuleShape.Negation or RuleShape.StatGroup;
}

// The expression vocabulary shared by the compiler, draft editor and UI.
// Matching and trade-query translation remain explicit (they are different operations).
public static class RuleOperators
{
    public const int MaxChildren = 16, MaxDepth = 6, MaxNodes = 64, MaxSelectorLength = 100;
    public static RuleBounds NumericBounds { get; } = new(false, -1_000_000, 1_000_000);
    public static RuleBounds TierBounds { get; } = new(true, 1, 100);
    public static IReadOnlyList<string> AffixKinds { get; } = Array.AsReadOnly(new[]
        { "Prefix","Suffix","Implicit","Explicit","Unique","Rune","Enchant","Crafted","Special" });
    public static IReadOnlyList<string> StatSources { get; } = Array.AsReadOnly(new[]
        { "ordinary","crafted","desecrated","implicit","rune","unique","enchant","special" });

    private static RuleBounds LevelBounds { get; } = new(true, 1, 1000);
    private static RuleBounds SocketBounds { get; } = new(true, 0, 12);
    public static IReadOnlyList<RuleOperator> All { get; } = Array.AsReadOnly(new RuleOperator[]
    {
        new("itemClass","Item category",RuleShape.Selectors),
        new("baseType","Exact base",RuleShape.Selectors),
        new("uniqueName","Unique name",RuleShape.Selectors),
        new("rarity","Rarity",RuleShape.Selectors)
            { Choices=Array.AsReadOnly(new[] { "Normal","Magic","Rare","Unique" }), DefaultSelector="Magic" },
        new("itemLevel","Item level",RuleShape.IntegerBounds) { Bounds=LevelBounds },
        new("tabletUses","Tablet uses remaining",RuleShape.IntegerBounds) { Bounds=LevelBounds },
        new("augmentableSockets","Augmentable sockets",RuleShape.IntegerBounds) { Bounds=SocketBounds },
        new("unrevealedModifiers","Unrevealed modifiers",RuleShape.IntegerBounds) { Bounds=SocketBounds },
        new("tradeStat","Modifier",RuleShape.TradeStat) { Bounds=NumericBounds },
        new("state","Item state",RuleShape.Selectors)
            { Choices=Array.AsReadOnly(new[] { "Corrupted","Twice Corrupted","Mirrored","Unmodifiable","Unidentified","Fractured","Sanctified" }), DefaultSelector="Corrupted" },
        new("all","AND",RuleShape.Conditions) { GroupPicker=true, IncludePositiveChildren=true },
        new("any","COUNT ≥ 1",RuleShape.Conditions) { IncludePositiveChildren=true },
        new("none","NOT",RuleShape.StatGroup) { GroupPicker=true },
        new("if","IF",RuleShape.StatGroup) { GroupPicker=true, IncludePositiveChildren=true, OptionalStats=true },
        new("count","COUNT",RuleShape.StatGroup) { GroupPicker=true, IncludePositiveChildren=true, Bounds=new(true,0,MaxChildren) },
        new("weightedSum","WEIGHTED SUM",RuleShape.StatGroup)
            { GroupPicker=true, IncludePositiveChildren=true, Bounds=NumericBounds, Weighted=true },
        new("not","NOT",RuleShape.Negation)
    });
    private static readonly Dictionary<string,RuleOperator> ByKey=All.ToDictionary(o=>o.Key,StringComparer.Ordinal);
    public static RuleOperator? Find(string key) => ByKey.GetValueOrDefault(key);
    public static RuleOperator Get(string key) => Find(key) ?? throw new InvalidDataException("Unknown condition operator: "+key);

    // Weighted children carry a sibling 'weight'; the expression itself remains tradeStat.
    public static RuleOperator Of(JsonObject node) => Get(node.ContainsKey("tradeStat") ? "tradeStat" : node.First().Key);

    public static JsonArray? ChildArray(JsonObject node)
    {
        var op=Of(node);
        return op.Shape switch
        {
            RuleShape.Conditions=>node[op.Key]!.AsArray(),
            RuleShape.StatGroup=>node[op.Key]!["filters"]!.AsArray(),
            _=>null
        };
    }

    public static IEnumerable<JsonObject> Children(JsonObject node)
    {
        var op=Of(node);
        if(op.Shape==RuleShape.Negation) return [node[op.Key]!.AsObject()];
        return ChildArray(node)?.OfType<JsonObject>() ?? [];
    }

    public static RuleOperator? ParentStatGroup(JsonObject node)
    {
        if(node.Parent is JsonArray array && array.Parent is JsonObject group &&
            group["filters"]==array && group.Parent is JsonObject owner)
        {
            var op=Of(owner);
            if(op.Shape==RuleShape.StatGroup) return op;
        }
        return null;
    }

    public static int Height(JsonObject node) => 1+Children(node).Select(Height).DefaultIfEmpty(0).Max();

    // Positive-only traversal is used for descriptive names, never for evaluation.
    public static IEnumerable<JsonObject> Descendants(JsonObject node,bool positiveOnly=false)
    {
        yield return node;
        if(positiveOnly && !Of(node).IncludePositiveChildren) yield break;
        foreach(var child in Children(node))
            foreach(var descendant in Descendants(child,positiveOnly)) yield return descendant;
    }
}
