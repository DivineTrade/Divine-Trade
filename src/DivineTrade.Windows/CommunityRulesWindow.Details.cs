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
    private void RenderDetails()
    {
        _collapsedGroups.Clear();
        (_conditions.Parent as Panel)?.Children.Remove(_conditions);
        _details.Children.Clear(); _conditionSummaries.Clear(); _conditions.Children.Clear();
        if (!_draft.CanEdit)
        {
            _details.Children.Add(Label("Older rulepack",18,"Gold"));
            _details.Children.Add(Label("Your schema 1 rules remain active and can be exported. Import a schema 2 pack or reset to the default rule set to use the visual editor. The original is retained when you save.",13));
            return;
        }
        var rule=Selected();
        if (rule is null) { _details.Children.Add(Label("Select or add a rule.",15,"PopupMuted")); return; }
        string id=RuleId(rule);
        var enabled=new CheckBox {Content="Enable this rule",IsChecked=(bool?)rule["enabled"]==true,
            Style=(Style)Application.Current.FindResource("CompactCheck"),Margin=new Thickness(0,8,0,4)};
        enabled.Click+=(_,_)=>{rule["enabled"]=enabled.IsChecked==true;Changed();};
        _details.Children.Add(enabled);
        Help("Only enabled rules highlight items. Test a new rule before enabling it. Save applies your changes.");
        Section("1   Describe the rule","Choose the highlight category and give the rule a short, recognizable name.");

        var titleRow=new DockPanel { Margin=new Thickness(0,0,0,6) };
        var actions=new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right };
        var reset=ActionButton("Reset rule",()=>{if(Confirm("Restore this rule's bundled default?")){_draft.ResetRule(id);_editingNode=null;Refresh();}});
        reset.IsEnabled=_draft.HasDefault(id); actions.Children.Add(reset);


        var meta=new Grid();
        meta.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(2,GridUnitType.Star) });
        meta.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1,GridUnitType.Star) });
        var title=TextField(String(rule["title"]),120,s=>{rule["title"]=s; Changed();});
        title.TextAlignment=TextAlignment.Left;
        title.HorizontalContentAlignment=HorizontalAlignment.Left;
        var generate=ActionButton("↺",()=>{
            var value=RuleText.Name(rule, _catalog);
            if(string.IsNullOrWhiteSpace(value)){Notice("Add a modifier first.",true);return;}
            title.Text=value[..Math.Min(value.Length,120)];
        });
        generate.ToolTip="Generate a name once from the current conditions. This replaces the rule name.";
        System.Windows.Automation.AutomationProperties.SetName(generate,"Generate name from modifiers");
        var nameRow=new DockPanel();
        DockPanel.SetDock(generate,Dock.Right);nameRow.Children.Add(generate);nameRow.Children.Add(title);
        var name=Labeled("Rule name *",nameRow);
        System.Windows.Automation.AutomationProperties.SetName(title,"Rule name");
        var captions=new List<string>();
        if(rule["createdAt"]!=null)captions.Add("Created "+String(rule["createdAt"]));
        if((bool?)rule["enabled"]!=true)captions.Add("Disabled");
        if(String(rule["reviewStatus"])=="candidate")captions.Add("Unreviewed suggestion");
        captions.Add(HighlightCategories.Find(String(rule["category"]))?.Info??"");
        var info=Label(string.Join(" · ",captions),10,"PopupMuted");
        info.TextWrapping=TextWrapping.NoWrap;info.TextTrimming=TextTrimming.CharacterEllipsis;
        info.ToolTip=info.Text;info.VerticalAlignment=VerticalAlignment.Center;
        titleRow.Children.Add(info);
        var selector=new ComboBox();
        foreach(var c in HighlightCategories.All.Values)
        {
            var item=new ComboBoxItem {Tag=c.Id,Content=CategoryVisual.Caption(c,13),ToolTip=c.Info};
            selector.Items.Add(item);
            if(c.Id==String(rule["category"]))selector.SelectedItem=item;
        }
        selector.SelectionChanged+=(_,_)=>{
            if(selector.SelectedItem is ComboBoxItem {Tag:string key} && key!=String(rule["category"]))
                Run(()=>{rule["category"]=key;OpenRule(id);});
        };
        var category=Labeled("Category",selector);
        Grid.SetColumn(category,1);meta.Children.Add(name);meta.Children.Add(category);_details.Children.Add(meta);
        _details.Children.Add(titleRow);
        var preview=Label("",12,"PopupText");
        preview.TextWrapping=TextWrapping.Wrap;
        preview.Margin=new Thickness(88,3,0,6);
        void Preview(string text)
        {
            preview.Visibility=RuleLinks.Render(preview,text)?Visibility.Visible:Visibility.Collapsed;
        }
        Help("Explain why the item deserves a second look and which rolls to compare. For a wiki link, use [name](URL).");
        var reason=String(rule["reason"]);
        if(String(rule["category"])=="chancing-base")
        {
            var target=RuleText.Target(reason);
            var picker=new ComboBox{IsEditable=true,IsTextSearchEnabled=true,MaxDropDownHeight=280,
                ItemsSource=_bundledUniques.Append(target).Where(n=>n.Length>0)
                    .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n=>n).ToArray(),Text=target,MinHeight=28,
                ToolTip="Type a unique name or select it from the list."};
            picker.AddHandler(TextBoxBase.TextChangedEvent,new TextChangedEventHandler((_,e)=>{
                var selected=(e.OriginalSource as TextBox)?.Text.Trim()??picker.Text.Trim();
                if(selected.Length>100 || selected.IndexOfAny(['[',']'])>=0)selected="";
                var value=selected.Length==0?"":selected==target && reason.Contains("](",StringComparison.Ordinal)?reason:RuleText.Chance(selected);
                rule["reason"]=value;Preview(RuleText.ChanceDescription(value));Changed();
            }));
            Field(_details,"Unique target *",picker);
            Preview(RuleText.ChanceDescription(target.Length>0 && !reason.Contains("](")?RuleText.Chance(target):reason));
            if(target.Length==0)_details.Children.Add(Label("Select the unique outcome to replace the current explanation.",11,"PopupMuted"));
        }
        else
        {
            var explanation=TextField(reason,400,s=>{rule["reason"]=s;Preview(s);Changed();},true);
            explanation.ToolTip="Wiki link syntax: [Astramentis](https://www.poe2wiki.net/wiki/Astramentis)";
            // Show a live character count below the explanation input.
            var explanationArea=new StackPanel();
            explanationArea.Children.Add(explanation);
            var count=Label($"{explanation.Text.Length}/400",11,"PopupMuted");
            count.HorizontalAlignment=HorizontalAlignment.Right;
            count.Margin=new Thickness(0,3,0,0);
            explanation.TextChanged+=(_,_)=>count.Text=$"{explanation.Text.Length}/400";
            explanation.LostFocus+=(_,_)=>
            {
                var trimmed=explanation.Text.Trim();
                if(trimmed!=explanation.Text)explanation.Text=trimmed;
            };
            explanationArea.Children.Add(count);
            FieldContent(_details,"Explanation *",explanationArea);
            Preview(reason);
        }
        _details.Children.Add(preview);
        var settings=new StackPanel {Margin=new Thickness(6,5,0,6)};
        CreatorField(rule,settings);
        settings.Children.Add(Label("Optional guides",14,"Gold"));
        var guides=_draft.Guides;
        if(guides.Length>0)
        {
            var ids=(rule["strategyIds"] as JsonArray)?.Select(String).ToHashSet()??new HashSet<string>();
            if(rule["strategyId"]!=null)ids.Add(String(rule["strategyId"]));
            var linked=Label("",12,"PopupMuted");
            void UpdateLinks()=>linked.Text=string.Join("\n",guides.Where(g=>ids.Contains(g.Id)).Select(g=>"• "+g.Label));
            UpdateLinks();
            settings.Children.Add(linked);
            var choices=new StackPanel();
            var group=new Expander { Header=$"Choose guides · {ids.Count} linked",Content=new ScrollViewer {Content=choices,MaxHeight=155,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},Foreground=Ink("PopupText") };
            foreach(var guide in guides)
            {
                var check=new CheckBox { Content=guide.Label,ToolTip=guide.Url,IsChecked=ids.Contains(guide.Id),
                    Style=(Style)Application.Current.FindResource("CompactCheck"),Margin=new Thickness(4) };
                check.Click+=(_,_)=>{
                    if(check.IsChecked==true && ids.Count>=16){check.IsChecked=false;Notice("Select up to 16 guides.",true);return;}
                    if(check.IsChecked==true)ids.Add(guide.Id);else ids.Remove(guide.Id);
                    rule.Remove("strategyId");
                    if(ids.Count==0)rule.Remove("strategyIds");
                    else rule["strategyIds"]=JsonSerializer.SerializeToNode(guides.Where(g=>ids.Contains(g.Id)).Select(g=>g.Id));
                    UpdateLinks();
                    group.Header=$"Choose guides · {ids.Count} linked";
                    Changed();
                };
                choices.Children.Add(check);
            }
            settings.Children.Add(group);
        }
        var newGuide=new StackPanel();
        var guideName=TextField("",120,_=>{});
        var guideUrl=TextField("",500,_=>{});
        newGuide.Children.Add(Label("Use a descriptive title and a link to the relevant strategy. Select the guide author if known.",11,"PopupMuted"));
        Field(newGuide,"Title",guideName);
        Field(newGuide,"URL",guideUrl);
        string author="";
        Field(newGuide,"Guide author",ChoiceField(_draft.Creators.Select(c=>new Choice(c.Id,c.DisplayName))
            .Prepend(new Choice("","Unassigned")).ToArray(),"",s=>author=s));
        newGuide.Children.Add(Label("Use an HTTPS link to YouTube or Maxroll.",11,"PopupMuted"));
        newGuide.Children.Add(ActionButton("Add and link guide",()=>{
            _draft.AddGuide(id,guideName.Text,guideUrl.Text,author);
            _editingNode=null;
            Refresh();
        }));
        settings.Children.Add(new Expander {Header="+ Link a new guide",Content=newGuide,Foreground=Ink("PopupText")});
        var ruleSound=new CheckBox
        {
            Style=(Style)Application.Current.FindResource("CompactCheck"),
            Content="Sound",
            IsChecked=(bool?)rule["playSound"]==true,
            Margin=new Thickness(0,6,0,4),
            ToolTip="Play the configured alert on a match of this rule. The global sound setting must also be enabled."
        };
        ruleSound.Checked+=(_,_)=>{rule["playSound"]=true;Changed();};
        ruleSound.Unchecked+=(_,_)=>{rule["playSound"]=false;Changed();};
        var feedback=new WrapPanel();
        feedback.Children.Add(ActionButton("Preview category animation",()=>{
            _previewAudio.Stop();
            _demo.Start(String(rule["category"]),.88);
            if(ruleSound.IsChecked==true)_previewAudio.Play();
        }));
        feedback.Children.Add(ruleSound);
        Section("2   Match conditions *","Import an official compressed PoE 2 link or build your own conditions. You can edit imported filters.");
        var modes=new WrapPanel();
        var import=new RadioButton {Content="Import search",Foreground=Ink("PopupText"),Margin=new Thickness(0,4,20,6)};
        var custom=new RadioButton {Content="Create custom rule",Foreground=Ink("PopupText"),IsChecked=true,Margin=new Thickness(0,4,0,6)};
        modes.Children.Add(import);modes.Children.Add(custom);_details.Children.Add(modes);
        var fromLink=new StackPanel {Visibility=Visibility.Collapsed};
        var url=TextField("",12000,_=>{});
        url.TextAlignment=TextAlignment.Left;
        fromLink.Children.Add(Label("Paste the full trade search URL. Short IDs cannot be decoded offline. Tests use your current league and listing settings.",12,"PopupMuted"));
        fromLink.Children.Add(url);
        fromLink.Children.Add(ActionButton("Import search",()=>{
            var when=RuleSearchImport.Parse(url.Text,_catalog??throw new InvalidDataException("Trade stat catalog unavailable."),_pseudoStats);
            if(!Confirm("Replace the current conditions with this search? Your description and credits will stay unchanged."))return;
            rule["when"]=when;
            _editingNode=null;
            custom.IsChecked=true;
            RenderConditions();Changed();
        }));
        _details.Children.Add(fromLink);
        var builder=new StackPanel();
        _details.Children.Add(builder);
        void Mode()
        {
            builder.Visibility=custom.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
            fromLink.Visibility=import.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        }
        import.Checked+=(_,_)=>Mode();custom.Checked+=(_,_)=>Mode();
        builder.Children.Add(Label("AND requires every condition. COUNT sets a minimum. Select a row to edit it. Min and Max are inclusive. Leave a bound empty for an open range.",12,"PopupMuted"));
        var conditionHeader=new DockPanel { Margin=new Thickness(0,0,0,4) };
        var groupPicker=GroupPicker(kind=>AddRootCondition(rule,kind));
        DockPanel.SetDock(groupPicker,Dock.Right);conditionHeader.Children.Add(groupPicker);
        ComboBox? add=null;
        add=ChoiceField(Types.Prepend(new Choice("","+ Condition")).ToArray(),"",kind=>
        {
            if(kind.Length==0)return;
            add!.SelectedValue="";
            Run(()=>AddRootCondition(rule,kind));
        });
        add.Width=148;add.Margin=new Thickness(0,0,0,4);
        add.ToolTip="Add a condition to the root group.";DockPanel.SetDock(add,Dock.Right);conditionHeader.Children.Add(add);
        conditionHeader.Children.Add(Label("Conditions",14,"Gold"));builder.Children.Add(conditionHeader);
        builder.Children.Add(_conditions);
        Section("3   Test your rule immediately","Search checks unsaved conditions. Trade opens the website. Expand a check to see up to ten asking prices from each of the last five in-app checks.");
        _details.Children.Add(_testActions);
        _details.Children.Add(_activityLine);
        _details.Children.Add(_history);
        Section("4   Credit & guides","All credits and guides are optional. You can credit the rule contributor and guide authors separately.");
        _details.Children.Add(settings);
        Section("5   When to highlight *","New rules use the current league. Choose Always for every league, or limit the rule to a specific league or its opening days.");
        ValidityField(rule);
        Help("Category animation is automatic. Global settings apply to live alerts. Preview uses the Sound checkbox and does not count as a match.");
        _details.Children.Add(feedback);
        var deleteRule=ActionButton("Delete rule…",()=>{
            var nameToDelete=String(rule["title"]).Trim();
            if(nameToDelete.Length==0)nameToDelete=id;
            if(!Confirm($"Delete “{nameToDelete}” from your local rules?\n\nThis affects only your profile on this PC. The community pack and other players’ rules stay unchanged.\n\nClick Save to apply the deletion."))return;
            var idsInCategory=CategoryRules().Select(RuleId).ToList();
            int position=idsInCategory.IndexOf(id);
            _draft.RemoveRule(id);
            idsInCategory.Remove(id);
            if(idsInCategory.Count==0)ChooseCategory(_category!);
            else OpenRule(idsInCategory[Math.Clamp(position,0,idsInCategory.Count-1)]);
        });
        deleteRule.HorizontalAlignment=HorizontalAlignment.Left;
        deleteRule.Foreground=new SolidColorBrush(Color.FromRgb(245,141,132));
        deleteRule.Margin=new Thickness(0,12,0,8);
        deleteRule.ToolTip="Delete locally after confirmation and Save.";
        actions.Children.Add(deleteRule);
        _details.Children.Add(new Expander {Header="Danger zone",Content=actions,Margin=new Thickness(0,15,0,5),Foreground=deleteRule.Foreground});
        RenderConditions();
    }

    private static JsonObject NewCanonicalStat() =>
        new() { ["tradeStat"] = new JsonObject { ["id"] = "" } };

    private void CreatorField(JsonObject rule,Panel settings)
    {
        var creators=_draft.Creators.ToArray();
        string selected=String(rule["creatorId"]);
        var row=new DockPanel();
        var form=new StackPanel {Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,0,6)};
        void Edit(RuleCreator? previous)
        {
            form.Children.Clear();
            form.Visibility=Visibility.Visible;
            var name=TextField(previous?.Name??"",50,_=>{});
            Field(form,"Name",name);
            var credential=TextField(previous?.Credential??"",100,_=>{});
            credential.ToolTip="Optional short description of your experience or specialty, e.g. Expedition farming guides.";
            Field(form,"Credential",credential);
            var urls=new Dictionary<string,TextBox>();
            foreach(string platform in RuleCreator.Platforms)
            {
                var input=TextField(previous?.Links.GetValueOrDefault(platform)??"",200,_=>{});
                input.ToolTip="Optional HTTPS profile URL";
                urls.Add(platform,input);
                Field(form,platform,input);
            }
            var actions=new WrapPanel {Margin=new Thickness(88,0,0,0)};
            actions.Children.Add(ActionButton(previous==null?"Add and assign":"Update profile",()=>{
                string id=_draft.SaveCreator(previous?.Id,name.Text,urls.Where(x=>x.Value.Text.Trim().Length>0)
                    .ToDictionary(x=>x.Key,x=>x.Value.Text.Trim()),credential.Text);
                rule["creatorId"]=id;
                Refresh();
            }));
            actions.Children.Add(ActionButton("Cancel",()=>form.Visibility=Visibility.Collapsed));
            form.Children.Add(actions);
            name.Focus();
        }
        var add=ActionButton("+ Profile",()=>Edit(null));
        var edit=ActionButton("Edit profile",()=>Edit(creators.Single(c=>c.Id==selected)));
        edit.ToolTip="Updates all rules using this profile.";
        void Update() => edit.Visibility=selected.StartsWith("local-",StringComparison.Ordinal)?Visibility.Visible:Visibility.Collapsed;
        Update();
        foreach(var action in new[]{add,edit}){DockPanel.SetDock(action,Dock.Right);row.Children.Add(action);}
        var picker=ChoiceField(creators.Select(c=>new Choice(c.Id,c.DisplayName+(c.Id.StartsWith("local-",StringComparison.Ordinal)?" · local":""))).Prepend(new Choice("","Unassigned")).ToArray(),selected,id=>{
            selected=id;
            if(id.Length==0)rule.Remove("creatorId");else rule["creatorId"]=id;
            form.Visibility=Visibility.Collapsed;
            Update();
            Changed();
        });
        picker.IsTextSearchEnabled=true;
        picker.ToolTip="Type the first letters to select a creator.";
        Field(row,"Contributor",picker);
        settings.Children.Add(row);
        settings.Children.Add(form);
    }

    private void ValidityField(JsonObject rule)
    {
        var period=rule["validity"] as JsonObject;
        var mode=period==null?"always":period["days"]!=null?"days":
            string.Equals(String(period["league"]),_league,StringComparison.OrdinalIgnoreCase)?"current":"league";
        var controls=new StackPanel();
        var league=TextField(period==null?_league:String(period["league"]),120,s=>{ if(period!=null){period["league"]=s;Changed();}});
        Field(controls,"League",league);
        var timed=new StackPanel();
        var date=TextField(String(period?["startUtc"]).Replace("T"," ").Replace(":00Z",""),16,s=>{
            if(period!=null){period["startUtc"]=s.Trim().Replace(" ","T")+":00Z";Changed();}
        });
        date.ToolTip="Official league start in UTC, yyyy-MM-dd HH:mm";
        var days=TextField(period?["days"]?.ToString()??"14",3,s=>{
            if(period!=null){CommunityRuleEditorDraft.SetBound(period,"days",s,true);Changed();}
        });
        Field(timed,"Start UTC",date);
        Field(timed,"Days",days);
        timed.Children.Add(Label("Enter the league start as yyyy-MM-dd HH:mm (UTC).",11,"PopupMuted"));
        controls.Children.Add(timed);
        void Paint()
        {
            controls.Visibility=mode=="always"?Visibility.Collapsed:Visibility.Visible;
            league.IsReadOnly=mode=="current";
            timed.Visibility=mode=="days"?Visibility.Visible:Visibility.Collapsed;
        }
        Field(_details,"Active *",ChoiceField([new("always","Always"),new("current","Current league"),new("league","Specific league"),new("days","First days of a league")],mode,key=>{
            mode=key;
            rule.Remove("validity");
            period=null;
            if(key=="current")league.Text=_league;
            if(key!="always")
            {
                period=new JsonObject {["league"]=league.Text};
                if(key=="days")
                {
                    period["startUtc"]=date.Text.Trim().Replace(" ","T")+":00Z";
                    CommunityRuleEditorDraft.SetBound(period,"days",days.Text,true);
                }
                rule["validity"]=period;
            }
            Paint();Changed();
        }));
        Paint();_details.Children.Add(controls);
    }
}
