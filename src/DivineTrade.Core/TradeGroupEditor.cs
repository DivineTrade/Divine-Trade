// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Nodes;

namespace DivineTrade.Core;

// Direct trade stats share the root AND with item filters. Present only those
// stats as a group, without restructuring the rule simply by opening it.
public sealed class TradeGroupEditor
{
    private readonly List<JsonObject> groups=[];
    public JsonArray Root { get; }
    public IReadOnlyList<JsonObject> Groups=>groups;
    private readonly JsonObject direct=new(){["all"]=new JsonArray()};
    // "any" is also used for alternatives between entire item descriptions.
    // Only stat-only alternatives can be shown as a single COUNT row.
    private static bool StatAlternatives(JsonObject node)=>node["any"] is JsonArray children &&
        children.All(n=>n?["tradeStat"]!=null || n is JsonObject sub && StatAlternatives(sub));
    public static bool IsGroup(JsonObject node)=>StatAlternatives(node) || RuleOperators.Of(node).GroupPicker &&
        RuleOperators.ChildArray(node)!.All(n=>n?["tradeStat"]!=null);

    public TradeGroupEditor(JsonArray root)
    {
        Root=root;
        groups.AddRange(root.OfType<JsonObject>().Where(IsGroup));
        if(groups.Count==0 || root.Any(n=>n?["tradeStat"]!=null))groups.Insert(0,direct);
    }

    public JsonObject[] Filters(JsonObject group)=>group==direct
        ? Root.OfType<JsonObject>().Where(n=>n.ContainsKey("tradeStat")).ToArray()
        : group.ContainsKey("any") ? RuleOperators.Descendants(group).Where(n=>n.ContainsKey("tradeStat")).ToArray()
        : RuleOperators.ChildArray(group)!.OfType<JsonObject>().ToArray();

    public static RuleOperator DisplayType(JsonObject group)=>
        group.ContainsKey("any")?RuleOperators.Get("count"):RuleOperators.Of(group);

    // Keep an untouched OR as alternatives for trade search generation. Only a
    // different threshold requires an actual count group. Keep row references live.
    public void SetGroupBound(JsonObject group,string key,string text)
    {
        var op=DisplayType(group);
        var bounds=op.Bounds??throw new InvalidOperationException("This group has no bounds.");
        if(group.ContainsKey("any"))
        {
            if(key=="min" && text.Trim()=="1" || key=="max" && string.IsNullOrWhiteSpace(text))return;
            var filters=new JsonArray();
            foreach(var filter in Filters(group))
            {
                filter.Parent!.AsArray().Remove(filter);
                filters.Add(filter);
            }
            group.Remove("any");
            group["count"]=new JsonObject{["filters"]=filters,["min"]=1};
        }
        CommunityRuleEditorDraft.SetBound(group[op.Key]!.AsObject(),key,text,bounds.Integer);
    }

    public void AddGroup(string key)
    {
        if(groups.Count>=RuleOperators.MaxChildren)throw new InvalidDataException("Too many stat groups.");
        if(!RuleOperators.Get(key).GroupPicker)throw new ArgumentException(nameof(key));
        var group=CommunityRuleEditorDraft.NewCondition(key);
        RuleOperators.ChildArray(group)!.Clear();
        groups.Add(group);
    }

    public void ClearFirstGroup()
    {
        var first=groups[0];
        foreach(var filter in Filters(first))RemoveFilter(first,filter);
    }

    public void RemoveGroup(JsonObject group)
    {
        if(groups.IndexOf(group)<=0)throw new InvalidOperationException("Keep the first stat group.");
        Root.Remove(group);
        groups.Remove(group);
    }

    public void ChangeType(JsonObject group,string key)
    {
        if(DisplayType(group).Key==key)return;
        var source=group;
        if(group==direct || group.ContainsKey("any"))
        {
            var copies=new JsonArray();
            foreach(var filter in Filters(group))copies.Add(filter.DeepClone());
            source=new JsonObject{["all"]=copies};
        }
        var next=CommunityRuleEditorDraft.ChangeStatGroup(source,key);
        if(group==direct)
        {
            var old=Filters(group);
            if(old.Length>0)
            {
                Root[Root.IndexOf(old[0])]=next;
                foreach(var filter in old.Skip(1))Root.Remove(filter);
            }
        }
        else if(group.Parent==Root)Root[Root.IndexOf(group)]=next;
        groups[groups.IndexOf(group)]=next;
    }

    public void AddFilter(JsonObject group,string id)
    {
        var items=group==direct?Root:RuleOperators.ChildArray(group)!;
        if(items.Count>=RuleOperators.MaxChildren || Filters(group).Length>=RuleOperators.MaxChildren)
            throw new InvalidDataException("This group is full.");
        if(group!=direct && group.Parent==null)
        {
            if(Root.Count>=RuleOperators.MaxChildren)throw new InvalidDataException("The rule is full.");
            var following=groups.Skip(groups.IndexOf(group)+1).FirstOrDefault(n=>n.Parent==Root);
            Root.Insert(following==null?Root.Count:Root.IndexOf(following),group);
        }
        var filter=new JsonObject{["tradeStat"]=new JsonObject{["id"]=id}};
        if(RuleOperators.Of(group).Weighted)filter["weight"]=1;
        items.Add(filter);
    }

    public void RemoveFilter(JsonObject group,JsonObject filter)
    {
        var items=group==direct?Root:RuleOperators.ChildArray(group)!;
        var owner=filter.Parent!.AsArray();
        owner.Remove(filter);
        while(owner!=items && owner.Count==0)
        {
            var empty=owner.Parent!.AsObject();
            owner=empty.Parent!.AsArray();
            owner.Remove(empty);
        }
        if(group!=direct && items.Count==0)Root.Remove(group);
    }
}
