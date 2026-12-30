// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DivineTrade.Core;

namespace DivineTrade.Windows;

internal sealed partial class CommunityRulesWindow
{
    private TradeGroupEditor? _statEditor;

    private void RenderStatGroups(JsonArray root)
    {
        if(_statEditor?.Root!=root)_statEditor=new TradeGroupEditor(root);
        var editor=_statEditor;
        void Refresh()
        {
            _editingNode=null;
            RenderConditions();
            Changed();
        }

        Button Icon(string glyph,string hint,Action action)
        {
            var button=ActionButton(glyph,action);
            button.ToolTip=hint;
            button.Width=26;button.MinWidth=0;button.Height=26;button.MinHeight=0;
            button.Margin=new Thickness(1,0,1,0);button.Padding=new Thickness(0);
            button.Background=Brushes.Transparent;button.BorderThickness=new Thickness(0);
            System.Windows.Automation.AutomationProperties.SetName(button,hint);
            return button;
        }
        void Right(DockPanel panel,FrameworkElement element)
        {
            DockPanel.SetDock(element,Dock.Right);
            panel.Children.Add(element);
        }
        void Number(DockPanel line,JsonObject data,string key,string title,JsonObject? group=null)
        {
            var box=TextField(String(data[key]),16,v=>{
                if(group==null)CommunityRuleEditorDraft.SetBound(data,key,v,false);
                else editor.SetGroupBound(group,key,v);
                Changed();
            });
            box.Width=50;box.Tag=title;box.ToolTip=title;
            box.TextAlignment=TextAlignment.Center;
            box.Margin=new Thickness(2,0,0,0);
            Right(line,box);
        }

        foreach(var group in editor.Groups)
        {
            bool first=group==editor.Groups[0];
            var op=TradeGroupEditor.DisplayType(group);
            var header=new DockPanel{Margin=new Thickness(0,first?5:27,0,3)};
            if(!first)Right(header,Icon("×","Remove stat group",()=>{editor.RemoveGroup(group);Refresh();}));
            else Right(header,Icon("×","Clear stat filters",()=>{
                editor.ClearFirstGroup();
                _collapsedGroups.Remove(group);
                Refresh();
            }));
            if(op.Bounds!=null)
            {
                var data=group[op.Key]?.AsObject()??new JsonObject{["min"]=1};
                Number(header,data,"max","Max",group);
                Number(header,data,"min","Min",group);
            }
            var picker=ChoiceField(GroupTypes,op.Key,key=>Run(()=>{
                if(key==op.Key)return;
                editor.ChangeType(group,key);
                Refresh();
            }));
            picker.ToolTip="Stat group type";
            picker.Visibility=Visibility.Collapsed;
            var caption=Label(first && op.Key=="all"?"STAT FILTERS":op.Label,11);
            var title=new DockPanel();
            title.Children.Add(caption);
            string? help=op.Key switch
            {
                "if"=>"Missing stats are allowed. Each stat present on the item must meet its Min and Max.",
                "count"=>"Count stats within their own limits. Without limits, presence is enough. Group Min and Max set how many must match.",
                "weightedSum"=>"For each stat within its limits, multiply its value by its weight. Without limits, any present value counts. Group Min and Max apply to the sum.",
                _=>null
            };
            if(help!=null)
            {
                var hint=Label(" (?)",11,"PopupMuted");
                hint.ToolTip=new TextBlock{Text=help,TextWrapping=TextWrapping.Wrap,MaxWidth=260};
                ToolTipService.SetInitialShowDelay(hint,140);
                title.Children.Add(hint);
            }
            title.Children.Add(new Border{Height=1,Background=Ink("Frame"),Margin=new Thickness(6,0,0,0)});
            var holder=new Grid();
            holder.Children.Add(title);
            holder.Children.Add(picker);
            void Edit()
            {
                title.Visibility=Visibility.Collapsed;
                picker.Visibility=Visibility.Visible;
                picker.Focus();
                picker.IsDropDownOpen=true;
            }
            picker.DropDownClosed+=(_,_)=>{
                picker.Visibility=Visibility.Collapsed;
                title.Visibility=Visibility.Visible;
            };
            Right(header,Icon("✎","Edit stat group type",Edit));
            bool folded=_collapsedGroups.Contains(group);
            header.Children.Add(Icon(folded?"□":"▣","Toggle stat group",()=>{
                if(!_collapsedGroups.Add(group))_collapsedGroups.Remove(group);
                RenderConditions();
            }));
            header.Children.Add(holder);
            _conditions.Children.Add(header);
            if(folded)continue;

            foreach(var filter in editor.Filters(group))
            {
                var stat=filter["tradeStat"]!.AsObject();
                var line=new DockPanel{Margin=new Thickness(0,0,0,2)};
                Right(line,Icon("×","Remove stat filter",()=>{editor.RemoveFilter(group,filter);Refresh();}));
                Number(line,stat,"max","Max");
                Number(line,stat,"min","Min");
                if(op.Weighted)Number(line,filter,"weight","Weight");
                bool expanded=filter==_editingNode;
                bool pseudo=String(stat["id"]).StartsWith("pseudo.",StringComparison.Ordinal);
                if(pseudo)line.Children.Add(new Border{Width=28});
                else line.Children.Add(Icon(expanded?"▣":"□","Modifier options",()=>{
                    _editingNode=expanded?null:filter;
                    RenderConditions();
                }));
                var lookup=StatSearchField(stat);
                lookup.ToolTip=TradeStatCatalog.DisplayTextForId(_catalog,String(stat["id"]));
                line.Children.Add(lookup);
                _conditions.Children.Add(line);
                if(expanded)
                {
                    var options=new StackPanel{Margin=new Thickness(28,1,28,5)};
                    ModifierOptions(options,stat);
                    _conditions.Children.Add(options);
                }
            }
            var add=StatSearchField(new JsonObject(),id=>{editor.AddFilter(group,id);Refresh();});
            add.Margin=new Thickness(28,0,28,0);
            add.ToolTip="Add stat filter";
            var addRow=new Grid();
            addRow.Children.Add(add);
            var arrow=Label("▾",11,"PopupMuted");
            arrow.IsHitTestVisible=false;
            arrow.HorizontalAlignment=HorizontalAlignment.Right;
            arrow.Margin=new Thickness(0,0,36,0);
            addRow.Children.Add(arrow);
            _conditions.Children.Add(addRow);
        }

        var groups=ChoiceField(GroupTypes.Prepend(new Choice("","+ Add Stat Group")).ToArray(),"",key=>Run(()=>{
            if(key.Length==0)return;
            editor.AddGroup(key);
            Refresh();
        }));
        groups.ToolTip="Add stat group";
        groups.HorizontalAlignment=HorizontalAlignment.Right;
        groups.Width=205;groups.Margin=new Thickness(0,16,28,4);
        groups.IsEnabled=editor.Groups.Count<RuleOperators.MaxChildren;
        _conditions.Children.Add(groups);
    }
}
