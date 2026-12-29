// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DivineTrade.Core;

namespace DivineTrade.Windows;

internal sealed partial class CommunityRulesWindow : Window
{
    private ComboBox GroupPicker(Action<string> add)
    {
        ComboBox? picker=null;
        picker=ChoiceField(GroupTypes.Prepend(new Choice("","+ Stat group")).ToArray(),"",kind=>{
            if(kind.Length==0)return;
            picker!.SelectedValue="";
            Run(()=>add(kind));
        });
        picker.Width=154;picker.Margin=new Thickness(5,0,0,4);
        return picker;
    }

    // Editable stat name with an anchored suggestion popup. Only selecting an entry
    // changes the canonical ID; typing never stores a display string as a stat ID.
    private TextBox StatSearchField(JsonObject stat)
    {
        var currentId = String(stat["id"]);
        var field = TextField(TradeStatCatalog.DisplayTextForId(_catalog,currentId), 400, _ => { });
        field.ToolTip = "Type a modifier name, or use ~ for fuzzy matching (e.g. ~to resistance).";
        field.MinWidth = 160;
        var results = new ListBox { MaxHeight = 260, MinWidth = 340,
            Background = Ink("Panel"), Foreground = Ink("PopupText"),
            BorderBrush = Ink("Gold"), BorderThickness = new Thickness(1) };
        var popup = new Popup { PlacementTarget = field, Placement = PlacementMode.Bottom,
            StaysOpen = false, AllowsTransparency = true, Child = results };
        bool applying = false;
        void Apply(TradeStat choice)
        {
            applying = true;
            stat["id"] = choice.Id;
            if(choice.Id.StartsWith("pseudo.",StringComparison.Ordinal))
                foreach(var fieldName in new[]{"kind","source","minTier","maxTier"})stat.Remove(fieldName);
            field.Text = TradeStatCatalog.DisplayTextForId(_catalog,choice.Id);
            field.CaretIndex = field.Text.Length;
            popup.IsOpen = false;
            applying = false;
            Changed();
            if(ReferenceEquals(_editingNode,stat.Parent))RenderConditions();
        }
        void Search()
        {
            if (applying || _catalog is null) return;
            var query = field.Text;
            var matches = _catalog.SearchForEditor(query, 70,id=>StatCapabilities.For(id,_catalog,_pseudoStats).Local);
            results.Items.Clear();
            foreach (var match in matches)
            {
                var label = TradeStatCatalog.DisplayTextForId(_catalog,match.Id);
                results.Items.Add(new ListBoxItem { Content = label,
                    Tag = match, ToolTip = label });
            }
            popup.IsOpen = results.Items.Count > 0 && field.IsKeyboardFocusWithin;
        }
        field.GotKeyboardFocus += (_, _) => { field.SelectAll(); };
        if (string.IsNullOrEmpty(currentId))
            field.Loaded += (_, _) => { field.Focus(); field.SelectAll(); };
        field.TextChanged += (_, _) => Search();
        field.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Down && popup.IsOpen)
            {
                results.SelectedIndex = Math.Min(results.Items.Count - 1, results.SelectedIndex + 1);
                e.Handled = true;
            }
            else if (e.Key == Key.Up && popup.IsOpen)
            {
                results.SelectedIndex = Math.Max(0, results.SelectedIndex - 1);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && popup.IsOpen && results.Items.Count > 0)
            {
                if ((results.SelectedItem ?? results.Items[0]) is ListBoxItem { Tag: TradeStat selected }) Apply(selected);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && popup.IsOpen) { popup.IsOpen = false; e.Handled = true; }
        };
        results.PreviewMouseLeftButtonUp += (_, _) =>
        {
            if (results.SelectedItem is ListBoxItem { Tag: TradeStat selected }) Apply(selected);
        };
        field.LostKeyboardFocus += (_, _) =>
        {
            // Do not leave an uncommitted display string masquerading as a canonical ID.
            if (!popup.IsOpen && field.Text != TradeStatCatalog.DisplayTextForId(_catalog,String(stat["id"])))
                field.Text = TradeStatCatalog.DisplayTextForId(_catalog,String(stat["id"]));
        };
        field.Unloaded += (_, _) => popup.IsOpen = false;
        return field;
    }


    private void AddRootCondition(JsonObject rule,string kind)
    {
        var root=rule["when"]!.AsObject();
        var child=kind=="tradeStat"?NewCanonicalStat():CommunityRuleEditorDraft.NewCondition(kind);
        if(child is null)return;
        string op=RuleOperators.Of(root).Key;
        if(op=="all")
        {
            var children=root[op]!.AsArray();
            if(children.Count>=RuleOperators.MaxChildren)throw new InvalidDataException($"This group already contains {RuleOperators.MaxChildren} conditions. Add inside a subgroup.");
            children.Add(child);
        }
        else
        {
            if(RuleOperators.Height(root)>=RuleOperators.MaxDepth)throw new InvalidDataException("Maximum nesting reached. Add inside a group.");
            rule["when"]=new JsonObject { ["all"]=new JsonArray(root.DeepClone(),child) };
        }
        _editingNode=kind=="tradeStat"?null:child;RenderConditions();Changed();
    }

    private void RenderConditions()
    {
        _conditions.Children.Clear();_conditionSummaries.Clear();
        var rule=Selected();if(rule is null)return;
        var when=rule["when"]!.AsObject();
        _collapsedGroups.RemoveWhere(group => group.Parent is null && !ReferenceEquals(group,when));
        if(when["all"] is JsonArray {Count:0})
        {
            _conditions.Children.Add(Label("Add a condition above to start, or import a search.",12,"Gold"));
            return;
        }
        // The root AND is a storage-level conjunction, not an editable trade-stat group.
        // Trade stat groups are always siblings, matching the official trade UI.
        if (when["all"] is JsonArray topLevel)
        {
            for (int i=0;i<topLevel.Count;i++)
            {
                int index=i;
                AppendCondition(topLevel[i]!.AsObject(),n=>topLevel[index]=n,
                    ()=>{topLevel.RemoveAt(index);_editingNode=null;RenderConditions();Changed();},1);
            }
        }
        else AppendCondition(when,n=>rule["when"]=n,null,1);
    }

    // Recursion visits the expression only. Every row goes into the same
    // panel, so logical depth never creates frames within frames or scrollers.
    private void AppendCondition(JsonObject node,Action<JsonObject> replace,Action? remove,int depth)
    {
        var definition=RuleOperators.Of(node);
        string op=definition.Key;
        bool group=definition.IsGroup;
        bool expanded=ReferenceEquals(_editingNode,node);
        bool open=!group || !_collapsedGroups.Contains(node);
        double indent=(depth-1)*12;
        var row=new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(126) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(20) });
        var type=Label(definition.Label,12,group?"Gold":"PopupMuted");
        if(group)type.FontWeight=FontWeights.SemiBold;
        row.Children.Add(type);
        if (op == "tradeStat")
        {
            var search = StatSearchField(node[op]!.AsObject());
            search.Margin = new Thickness(0,0,5,0);
            Grid.SetColumn(search,1);row.Children.Add(search);
        }
        else
        {
            var summary = Label(CommunityRuleEditorDraft.DescribeCondition(node,_catalog),12);
            summary.TextWrapping = TextWrapping.Wrap;
            summary.Margin = new Thickness(0,0,5,0);
            Grid.SetColumn(summary,1);row.Children.Add(summary);
            _conditionSummaries.Add((node,summary));
        }
        if (op != "tradeStat")
        {
            var chevron = Label(group ? (open ? "▴" : "▾") : (expanded ? "▴" : "▾"),12,"PopupMuted");
            chevron.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(chevron,2);row.Children.Add(chevron);
        }
        var button=ActionButton("",()=>{
            if(group) { if(!_collapsedGroups.Add(node)) _collapsedGroups.Remove(node); }
            else _editingNode=expanded?null:node;
            RenderConditions();
        });
        if(op!="tradeStat")button.Content=row;
        button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        button.Margin=new Thickness(indent,0,0,1);button.Padding=new Thickness(6,4,6,4);button.MinHeight=30;
        button.BorderBrush=(expanded || group && open)?Ink("Gold"):Brushes.Transparent;
        button.Background=expanded||group?Ink("HeaderSurface"):Brushes.Transparent;
        System.Windows.Automation.AutomationProperties.SetName(button, type.Text+": "+CommunityRuleEditorDraft.DescribeCondition(node,_catalog));
        var line=new DockPanel {Margin=new Thickness(0,group?8:0,0,0)};
        void Input(JsonObject obj,string key,string hint,bool integer=false)
        {
            var box=TextField(String(obj[key]),16,v=>{CommunityRuleEditorDraft.SetBound(obj,key,v,integer);Changed();});
            box.Width=66;box.Tag=hint;box.ToolTip=key switch {
                "min"=>"Lowest accepted value, inclusive. For example, −50 also accepts −40.",
                "max"=>"Highest accepted value, inclusive. Leave blank for no upper limit.",
                _=>"Multiply this modifier by its weight before adding it to the group total."
            };box.Margin=new Thickness(2,0,0,1);
            System.Windows.Automation.AutomationProperties.SetName(box,hint);
            DockPanel.SetDock(box,Dock.Right);line.Children.Add(box);
        }
        if(definition.Bounds is {} bounds && definition.Shape!=RuleShape.IntegerBounds)
        {
            var data=node[op]!.AsObject();
            Input(data,"max","Max",bounds.Integer);Input(data,"min","Min",bounds.Integer);
            if(op=="tradeStat" && RuleOperators.ParentStatGroup(node)?.Weighted==true)
                Input(node,"weight","Weight");
        }
        if (op == "tradeStat")
        {
            var expand = ActionButton(expanded ? "▴" : "▾", () => { _editingNode = expanded ? null : node; RenderConditions(); });
            expand.Width = 32; expand.Padding = new Thickness(2);
            DockPanel.SetDock(expand, Dock.Right);line.Children.Add(expand);
            line.Children.Add(row);
        }
        else line.Children.Add(button);
        _conditions.Children.Add(line);
        // Render group children immediately after the group header. Keeping the
        // expanded group's toolbar ahead of its children pushed all stat rows
        // below the editor and made imported rules appear empty.
        if(expanded && !group)
        {
            var editor=EditCondition(node,replace,remove,depth);
            editor.Margin=new Thickness(indent+8,1,0,7);_conditions.Children.Add(editor);
        }
        if(open && RuleOperators.ChildArray(node) is {} children)
        {
            for(int i=0;i<children.Count;i++)
            {
                int index=i;
                AppendCondition(children[i]!.AsObject(),n=>children[index]=n,(children.Count>1 || depth==1 && op=="all")?()=>children.RemoveAt(index):null,depth+1);
            }
            if(children.Count<RuleOperators.MaxChildren && depth<RuleOperators.MaxDepth-1)
            {
                void Add(string kind)
                {
                    var child=kind=="tradeStat"?NewCanonicalStat():CommunityRuleEditorDraft.NewCondition(kind);
                    if(child is null)return;
                    if(kind=="tradeStat" && definition.Weighted)child["weight"]=1;
                    children.Add(child);_editingNode=kind=="tradeStat"?null:child;RenderConditions();Changed();
                }
                var actions=new DockPanel {Margin=new Thickness(indent+12,1,0,4)};
                if(definition.Shape==RuleShape.StatGroup) actions.Children.Add(ActionButton("+ Add stat filter",()=>Run(()=>Add("tradeStat"))));
                else actions.Children.Add(ChoiceField(Types.Prepend(new Choice("","+ Add condition")).ToArray(),"",kind=>{
                    if(kind.Length>0)Run(()=>Add(kind));
                }));
                _conditions.Children.Add(actions);
            }
        }
        else if(definition.Shape==RuleShape.Negation && open)AppendCondition(node[op]!.AsObject(),n=>node[op]=n,null,depth+1);
        if(group && open)
        {
            var editButton=ActionButton(expanded ? "Hide group editor" : "Edit group",()=>{_editingNode=expanded?null:node;RenderConditions();});
            editButton.Margin=new Thickness(indent+8,1,0,3);
            _conditions.Children.Add(editButton);
        }
        if(expanded && group && open)
        {
            var editor=EditCondition(node,replace,remove,depth);
            editor.Margin=new Thickness(indent+8,1,0,7);_conditions.Children.Add(editor);
        }
    }

    private Border EditCondition(JsonObject node,Action<JsonObject> replace,Action? remove,int depth)
    {
        var definition=RuleOperators.Of(node);
        string op=definition.Key;
        var body=new StackPanel();
        var frame=new Border { BorderBrush=Ink("Frame"),BorderThickness=new Thickness(2,0,0,0),Background=Ink("Panel"),Padding=new Thickness(10,6,8,6),Child=body };
        var toolbar=new WrapPanel { Margin=new Thickness(0,0,0,5) };
        void Replace(JsonObject changed)
        { replace(changed);_editingNode=changed;RenderConditions();Changed(); }
        if(definition.Shape==RuleShape.Conditions)
        {
            var combo=ChoiceField(LogicalTypes,op,changed=>
            {
                if(changed!=op)Replace(new JsonObject { [changed]=node[op]!.DeepClone() });
            });
            combo.Width=120;combo.Margin=new Thickness(0,0,5,4);toolbar.Children.Add(combo);
        }
        else if(definition.Shape==RuleShape.StatGroup)
        {
            var selector=ChoiceField(GroupTypes,op,next=>
            {
                if(next!=op)Replace(CommunityRuleEditorDraft.ChangeStatGroup(node,next));
            });
            selector.Width=154;toolbar.Children.Add(selector);
        }
        else if(definition.Shape!=RuleShape.Negation && RuleOperators.ParentStatGroup(node) is null)
        {
            var type=ChoiceField(Types,op,changed=>
            { if(changed!=op)Replace(CommunityRuleEditorDraft.NewCondition(changed)); });
            type.Width=124;type.Margin=new Thickness(0,0,5,4);toolbar.Children.Add(type);
        }
        if(remove is not null)toolbar.Children.Add(ActionButton("Remove",()=>{remove();_editingNode=null;RenderConditions();Changed();}));
        toolbar.Children.Add(ActionButton("Done",()=>{_editingNode=null;RenderConditions();}));
        body.Children.Add(toolbar);
        switch (definition.Shape)
        {
            case RuleShape.Selectors when definition.Choices.Count>0:
            {
                var values=definition.Choices;
                var panel=new WrapPanel();
                foreach(var value in values)
                {
                    var selected=node[op]!.AsArray();
                    var check=new CheckBox { Content=value,Style=(Style)Application.Current.FindResource("CompactCheck"),
                        IsChecked=selected.Any(x=>String(x)==value),Margin=new Thickness(0,5,10,5) };
                    check.Click+=(_,_)=>{
                        var arr=node[op]!.AsArray();
                        if(check.IsChecked==true)arr.Add(JsonValue.Create(value));
                        else { var old=arr.FirstOrDefault(x=>String(x)==value); if(old is not null)arr.Remove(old); }
                        Changed();
                    };
                    panel.Children.Add(check);
                }
                body.Children.Add(panel); break;
            }
            case RuleShape.Selectors:
            {
                var names=TextField(string.Join(", ",node[op]!.AsArray().Select(String)),1700,_=>{});
                names.IsReadOnly=true;
                var row=new DockPanel();
                var picker=ActionButton("Choose…",()=>{
                    var current=node[op]!.AsArray().Select(String).ToArray();
                    var rootRule=_draft.Rules.FirstOrDefault(r=>String(r["id"])==_selected);
                    var categories=rootRule is null?Array.Empty<string>():ItemClasses(rootRule["when"]!.AsObject()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                    var dialog=new CommunityListPickerWindow(_baseCatalog,op=="baseType",current,categories.Length==1?categories[0]:null,
                        op=="uniqueName"?_bundledUniques:null) { Owner=this };
                    if(dialog.ShowDialog()!=true)return;
                    var arr=new JsonArray(); foreach(var value in dialog.Values)arr.Add(JsonValue.Create(value));
                    node[op]=arr;names.Text=string.Join(", ",dialog.Values);Changed();
                });
                DockPanel.SetDock(picker,Dock.Right);picker.Margin=new Thickness(5,0,0,0);row.Children.Add(picker);row.Children.Add(names);
                body.Children.Add(row);
                break;
            }
            case RuleShape.IntegerBounds: Bounds(body,node[op]!.AsObject(),"Minimum","Maximum","min","max",true); break;
            case RuleShape.TradeStat:
            {
                var stat=node[op]!.AsObject();
                var statId = String(stat["id"]);
                var readableName = Label(TradeStatCatalog.DisplayTextForId(_catalog,statId),14,"PopupText");
                readableName.TextWrapping = TextWrapping.Wrap;
                readableName.FontWeight = FontWeights.SemiBold;
                body.Children.Add(readableName);
                Bounds(body,stat,"Minimum","Maximum","min","max",false);
                if(statId.StartsWith("pseudo.",StringComparison.Ordinal))break;
                ModBounds(body,stat);
                var kinds=RuleOperators.AffixKinds.Prepend("");
                var sources=RuleOperators.StatSources.Prepend("");
                body.Children.Add(Labeled("Affix",ChoiceField(kinds.Select(k=>new Choice(k,k==""?"Any":k)).ToArray(),String(stat["kind"]),v=>Optional(stat,"kind",v))));
                body.Children.Add(Labeled("Source",ChoiceField(sources.Select(k=>new Choice(k,k==""?"Any":k)).ToArray(),String(stat["source"]),v=>Optional(stat,"source",v))));
                break;
            }
        }
        return frame;
    }

    private static StackPanel Labeled(string title,FrameworkElement control)
    {
        var panel=new StackPanel { Margin=new Thickness(0,3,6,3) };
        panel.Children.Add(Label(title,11,"PopupMuted"));panel.Children.Add(control);
        System.Windows.Automation.AutomationProperties.SetName(control,title);return panel;
    }

    private void ModBounds(Panel panel,JsonObject mod)
    {
        var row=new WrapPanel();
        void Add(string name,string key,bool integer)
        {
            var box=TextField(String(mod[key]),32,s=>{CommunityRuleEditorDraft.SetBound(mod,key,s,integer);Changed();});
            box.Tag="Any"; box.Width=84;
            box.ToolTip=integer?"Tier 1 is best. Tier to 3 includes T1–T3. Blank = any.":"Blank = any.";
            row.Children.Add(Labeled(name,box));
        }
        Add("Tier from","minTier",true);Add("Tier to","maxTier",true);
        panel.Children.Add(row);
    }

    private static IEnumerable<string> UniqueNames(JsonObject node)
    {
        var op=node.First().Key;
        if(op=="uniqueName")return node[op]!.AsArray().Select(String);
        if(RuleOperators.Of(node).Shape is RuleShape.Conditions or RuleShape.Negation)
            return RuleOperators.Children(node).SelectMany(UniqueNames);
        return [];
    }
    private static IEnumerable<string> ItemClasses(JsonObject node)
    {
        var op=node.First().Key;
        if(op=="itemClass")return node[op]!.AsArray().Select(String);
        if(RuleOperators.Of(node).Shape==RuleShape.Conditions)return RuleOperators.Children(node).SelectMany(ItemClasses);
        return [];
    }
    private void Optional(JsonObject obj,string key,string text) { if(text.Length==0)obj.Remove(key);else obj[key]=text;Changed(); }
    private void Bounds(Panel panel,JsonObject obj,string left,string right,string leftKey,string rightKey,bool integer)
    {
        var row=new WrapPanel();
        void Add(string label,string key)
        {
            var box=TextField(String(obj[key]),32,s=>{CommunityRuleEditorDraft.SetBound(obj,key,s,integer);Changed();});
            box.Tag="Any"; box.Width=104;
            row.Children.Add(Labeled(label,box));
        }
        Add(left,leftKey);Add(right,rightKey);panel.Children.Add(row);
    }
    private static TextBox TextField(string value,int max,Action<string> onChange,bool multi=false)
    {
        var box=new TextBox { Style=(Style)Application.Current.FindResource("CompactField"),Text=value,MaxLength=max,
            MinHeight=28,VerticalContentAlignment=VerticalAlignment.Center,AcceptsReturn=false,
            TextWrapping=multi?TextWrapping.Wrap:TextWrapping.NoWrap };
        if(multi)box.MinHeight=34;
        box.TextChanged+=(_,_)=>onChange(box.Text);return box;
    }
    private static ComboBox ChoiceField(Choice[] values,string selected,Action<string> onChange)
    {
        var box=new ComboBox { Style=(Style)Application.Current.FindResource("CompactCombo"),ItemsSource=values,
            SelectedValuePath="Key",SelectedValue=selected,MinHeight=28,MaxDropDownHeight=280 };
        box.SelectionChanged+=(_,_)=>{if(box.SelectedValue is string s)onChange(s);};return box;
    }
    private static void FieldContent(Panel parent,string title,UIElement content)
    {
        var row=new Grid { Margin=new Thickness(0,3,0,4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(88) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(Label(title,12,"PopupMuted"));
        Grid.SetColumn(content,1);row.Children.Add(content);
        parent.Children.Add(row);
    }
    private static void Field(Panel parent,string title,Control control)
    {
        var row=new Grid { Margin=new Thickness(0,3,0,4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(88) });row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(Label(title,12,"PopupMuted")); Grid.SetColumn(control,1);row.Children.Add(control);
        System.Windows.Automation.AutomationProperties.SetName(control,title);parent.Children.Add(row);
    }
}
