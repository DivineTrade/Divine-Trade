// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using DivineTrade.Core;

namespace DivineTrade.Windows;

internal sealed partial class CommunityRulesWindow
{
    private readonly DockPanel _identity=new();
    private readonly HashSet<string> _foldedSections=new();

    private HashSet<JsonObject> RenderTradeFields(JsonArray root)
    {
        var handled=new HashSet<JsonObject>(ReferenceEqualityComparer.Instance);
        JsonObject[] Nodes(string key)=>root.OfType<JsonObject>().Where(n=>n.ContainsKey(key)).ToArray();
        void Refresh(){RenderConditions();Changed();}
        void Replace(JsonObject? old,JsonObject? next)
        {
            if(old!=null && next!=null)root[root.IndexOf(old)]=next;
            else if(old!=null)root.Remove(old);
            else if(next!=null)
            {
                if(root.Count>=RuleOperators.MaxChildren)
                {
                    RenderConditions();
                    throw new InvalidDataException("This group is full.");
                }
                root.Add(next);
            }
            Refresh();
        }

        foreach(var key in new[]{"uniqueName","baseType"})
        {
            foreach(var node in Nodes(key))
            {
                handled.Add(node);
                var clear=ActionButton("×",()=>Replace(node,null));
                clear.ToolTip="Clear "+RuleOperators.Get(key).Label;

                var values=node[key]!.AsArray().Select(String).ToArray();
                var edit=ActionButton(string.Join(", ",values),()=>{
                    var picker=new CommunityListPickerWindow(_baseCatalog,key=="baseType",values,null,
                        key=="uniqueName"?_bundledUniques:null){Owner=this};
                    if(picker.ShowDialog()!=true)return;
                    var updated=new JsonArray();
                    foreach(var name in picker.Values)updated.Add(name);
                    Replace(node,updated.Count==0?null:new JsonObject{[key]=updated});
                });
                edit.MaxWidth=135;
                edit.ToolTip=string.Join(", ",values);
                _identity.Children.Add(edit);
                _identity.Children.Add(clear);
            }
        }
        _identity.Children.Add(ItemLookup((key,name)=>{
            var nodes=Nodes(key);
            if(nodes.Length>1)throw new InvalidDataException("Clear duplicate item filters first.");
            Replace(nodes.SingleOrDefault(),new JsonObject{[key]=new JsonArray(name)});
        }));

        StackPanel section=null!;
        void Section(string title)
        {
            var header=new DockPanel{Margin=new Thickness(0,10,0,3)};
            section=new StackPanel{Margin=new Thickness(20,0,0,0)};
            var toggle=new System.Windows.Controls.Primitives.ToggleButton{
                IsChecked=!_foldedSections.Contains(title),Width=12,Height=12,Background=Ink("Panel"),BorderBrush=Ink("Gold"),
                Content="▪",Foreground=Ink("PopupText"),ToolTip=title,Margin=new Thickness(0,0,8,0)};
            var content=section;
            if(_foldedSections.Contains(title))content.Visibility=Visibility.Collapsed;
            toggle.Click+=(_,_)=>{
                if(toggle.IsChecked==true)_foldedSections.Remove(title);else _foldedSections.Add(title);
                content.Visibility=toggle.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
            };
            header.Children.Add(toggle);
            header.Children.Add(Label(title.ToUpperInvariant(),11));
            header.Children.Add(new Border{Height=1,Background=Ink("Frame"),Margin=new Thickness(6,0,0,0)});
            _items.Children.Add(header);
            _items.Children.Add(section);
        }
        Grid Cell(string title,FrameworkElement input,bool compact=false)
        {
            var grid=new Grid{Margin=new Thickness(1),Background=Ink("Panel")};
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(compact?90:0.72,compact?GridUnitType.Pixel:GridUnitType.Star)});
            var label=Label(title,11);
            label.Margin=new Thickness(6,0,3,0);
            grid.Children.Add(label);
            Grid.SetColumn(input,1);
            grid.Children.Add(input);
            return grid;
        }
        void Pair(FrameworkElement? left,FrameworkElement? right=null)
        {
            if(left==null && right==null)return;
            var pair=new Grid();
            pair.ColumnDefinitions.Add(new ColumnDefinition());
            pair.ColumnDefinitions.Add(new ColumnDefinition());
            if(left!=null)pair.Children.Add(left);
            if(right!=null){Grid.SetColumn(right,1);pair.Children.Add(right);}
            section.Children.Add(pair);
        }
        void Selector(string key,string title,IEnumerable<string> options)
        {
            var matches=Nodes(key);
            if(matches.Length>1)return;
            var node=matches.SingleOrDefault();
            var values=node?[key]!.AsArray().Select(String).ToArray()??[];
            if(values.Length>1)return; // Retain the multi-select editor for alternatives.
            if(node!=null)handled.Add(node);
            var choices=options.Concat(values).Distinct().Select(v=>new Choice(v,v)).Prepend(new Choice("","Any")).ToArray();
            var box=ChoiceField(choices,values.FirstOrDefault()??"",v=>Run(()=>Replace(node,
                v==""?null:new JsonObject{[key]=new JsonArray(v)})));
            section.Children.Add(Cell(title,box));
        }
        Grid? Range(string key,string title)
        {
            var nodes=Nodes(key);
            if(nodes.Length>1)return null;
            var node=nodes.SingleOrDefault();
            if(node!=null)handled.Add(node);
            var bounds=node?[key]?.AsObject()??new JsonObject();
            var inputs=new UniformGrid{Rows=1,Columns=2};
            foreach(var bound in new[]{"min","max"})
            {
                var field=TextField(String(bounds[bound]),16,text=>{
                    if(node==null && root.Count>=RuleOperators.MaxChildren)
                    {
                        RenderConditions();Notice("This group is full.",true);return;
                    }
                    CommunityRuleEditorDraft.SetBound(bounds,bound,text,true);
                    if(bounds.Count==0 && node!=null){root.Remove(node);node=null;}
                    else if(bounds.Count>0 && node==null)
                    {
                        node=bounds.Parent as JsonObject??new JsonObject{[key]=bounds};
                        root.Add(node);
                    }
                    Changed();
                });
                field.Tag=bound=="min"?"Min":"Max";
                field.ToolTip=title+" "+bound;
                field.TextAlignment=TextAlignment.Center;
                inputs.Children.Add(field);
            }
            return Cell(title,inputs,true);
        }
        Grid? Flag(string key,string state,string title)
        {
            var matches=root.OfType<JsonObject>().Where(n=>RuleOperators.Descendants(n)
                .Any(part=>part["state"] is JsonArray list && list.Any(v=>String(v)==state))).ToArray();
            if(matches.Length>1)return null;
            var node=matches.SingleOrDefault();
            string selected="any";
            if(node!=null)
            {
                if((node["not"]??node)["state"] is not JsonArray list || (list.Count>1 && node["not"]==null))return null;
                handled.Add(node);
                selected=(node["not"]==null)!=(key=="identified")?"true":"false";
            }
            var control=ChoiceField([new("any","Any"),new("true","Yes"),new("false","No")],selected,v=>Run(()=>{
                try { CommunityRuleEditorDraft.SetTradeFlag(root,node,key,v); }
                finally { RenderConditions(); }
                Changed();
            }));
            return Cell(title,control,true);
        }

        Section("Type filters");
        Selector("itemClass","Item Category",_baseCatalog.Categories);
        Selector("rarity","Item Rarity",RuleOperators.Get("rarity").Choices);
        Pair(Range("itemLevel","Item Level"));
        Section("Equipment filters");
        Pair(Range("augmentableSockets","Augmentable Sockets"));
        Section("Endgame filters");
        Pair(Range("tabletUses","Tablet Uses Remaining"));
        Section("Miscellaneous");
        Pair(Flag("identified","Unidentified","Identified"),Flag("fractured_item","Fractured","Fractured"));
        Pair(Flag("corrupted","Corrupted","Corrupted"),Flag("sanctified","Sanctified","Sanctified"));
        Pair(Flag("twice_corrupted","Twice Corrupted","Twice Corrupted"),Range("unrevealedModifiers","Unrevealed Modifiers"));
        Pair(Flag("mirrored","Mirrored","Mirrored"));
        foreach(var node in handled.Where(n=>n["not"]?["state"] is JsonArray flags && flags.Any(v=>String(v)=="Unmodifiable")))
            section.Children.Add(Label("Excludes unmodifiable items",11,"PopupMuted"));
        return handled;
    }

    private TextBox ItemLookup(Action<string,string> select)
    {
        var field=TextField("",150,_=>{});
        field.Tag="Search Items…";
        var list=new ListBox{MaxHeight=240,Background=Ink("Panel"),Foreground=Ink("PopupText")};
        var popup=new Popup{PlacementTarget=field,Placement=PlacementMode.Bottom,StaysOpen=false,Child=list};
        var items=_bundledUniques.Select(v=>(Key:"uniqueName",Name:v))
            .Concat(_baseCatalog.Bases().Select(v=>(Key:"baseType",Name:v))).ToArray();
        field.TextChanged+=(_,_)=>{
            list.Items.Clear();
            list.Width=field.ActualWidth;
            var query=field.Text.Trim();
            if(query.Length>0)
                foreach(var item in items.Where(i=>i.Name.Contains(query,StringComparison.OrdinalIgnoreCase)).Take(50))
                    list.Items.Add(new ListBoxItem{Content=item.Name+" · "+RuleOperators.Get(item.Key).Label,Tag=item});
            popup.IsOpen=list.Items.Count>0 && field.IsKeyboardFocusWithin;
            if(list.Items.Count>0)list.SelectedIndex=0;
        };
        void Apply()
        {
            if(list.SelectedItem is not ListBoxItem {Tag:ValueTuple<string,string> item})return;
            popup.IsOpen=false;
            Run(()=>select(item.Item1,item.Item2));
        }
        field.PreviewKeyDown+=(_,e)=>{
            if(!popup.IsOpen)return;
            if(e.Key==Key.Enter)Apply();
            else if(e.Key==Key.Escape)popup.IsOpen=false;
            else if(e.Key is Key.Up or Key.Down)
            {
                list.SelectedIndex=Math.Clamp(list.SelectedIndex+(e.Key==Key.Up?-1:1),0,list.Items.Count-1);
                list.ScrollIntoView(list.SelectedItem);
            }
            else return;
            e.Handled=true;
        };
        list.PreviewMouseLeftButtonDown+=(_,e)=>{
            if(ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject) is not ListBoxItem row)return;
            list.SelectedItem=row;
            e.Handled=true;
            Apply();
        };
        field.Unloaded+=(_,_)=>popup.IsOpen=false;
        return field;
    }
}
