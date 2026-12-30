// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DivineTrade.Core;

namespace DivineTrade.Windows;

internal sealed partial class CommunityRulesWindow : Window
{
    private FrameworkElement? _searchPage,_pricePage,_infoPage;
    private readonly Button _clear;
    private Action? _clearSearch,_undoClear;
    private readonly Button[] _steps=new Button[3];
    private readonly Border[] _stepConnectors=new Border[2];
    private static readonly string[] StepNames=["Search","Price Check","Context & Preview"];

    private FrameworkElement StepMark(string caption,int number,bool active,bool complete)
    {
        var row=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center};
        var numeral=Label(complete?"✓":number.ToString(),15);
        numeral.FontWeight=FontWeights.SemiBold;
        numeral.Foreground=Ink(active||complete?"Surface":"PopupMuted");
        numeral.HorizontalAlignment=HorizontalAlignment.Center;
        numeral.VerticalAlignment=VerticalAlignment.Center;
        var circle=new Border{Width=34,Height=34,CornerRadius=new CornerRadius(17),
            BorderBrush=Ink(active||complete?"Gold":"Frame"),BorderThickness=new Thickness(1),
            Background=active||complete?Ink("Gold"):Ink("Surface"),Child=numeral};
        var ring=new Border{Width=42,Height=42,CornerRadius=new CornerRadius(21),
            BorderBrush=active?Ink("Gold"):Brushes.Transparent,BorderThickness=new Thickness(2),
            Child=circle,HorizontalAlignment=HorizontalAlignment.Center};
        row.Children.Add(ring);
        var label=Label(caption,14,active?"Gold":complete?"PopupText":"PopupMuted");
        label.FontWeight=active?FontWeights.Bold:FontWeights.Normal;
        label.Margin=new Thickness(0,7,0,0);
        label.HorizontalAlignment=HorizontalAlignment.Center;
        row.Children.Add(label);
        return row;
    }
    private void Step(int step)
    {
        _step=step;
        _searchPage!.Visibility=step==0?Visibility.Visible:Visibility.Collapsed;
        _pricePage!.Visibility=step==1?Visibility.Visible:Visibility.Collapsed;
        _infoPage!.Visibility=step==2?Visibility.Visible:Visibility.Collapsed;
        for(int i=0;i<3;i++)_steps[i].Content=StepMark(StepNames[i],i+1,step==i,step>i);
        for(int i=0;i<2;i++)_stepConnectors[i].Background=Ink(step>i?"Gold":"Frame");
        _detailScroll.ScrollToTop();
        Changed();
    }

    private FrameworkElement StepNavigation()
    {
        var grid=new Grid{MaxWidth=660,HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(0,14,0,22)};
        for(int i=0;i<6;i++)grid.ColumnDefinitions.Add(new ColumnDefinition());
        for(int i=0;i<2;i++)
        {
            var connector=_stepConnectors[i]=new Border{Height=2,VerticalAlignment=VerticalAlignment.Top,
                Margin=new Thickness(25,23,25,0),IsHitTestVisible=false};
            Grid.SetColumn(connector,1+i*2);Grid.SetColumnSpan(connector,2);grid.Children.Add(connector);
        }
        for(int i=0;i<3;i++)
        {
            int step=i;
            var tab=_steps[i]=ActionButton(StepNames[i],()=>Step(step));
            tab.Style=(Style)Application.Current.FindResource("RuleStepButton");
            tab.Margin=new Thickness(0);
            tab.HorizontalAlignment=HorizontalAlignment.Stretch;
            System.Windows.Automation.AutomationProperties.SetName(tab,StepNames[i]);
            Grid.SetColumn(tab,i*2);Grid.SetColumnSpan(tab,2);grid.Children.Add(tab);
        }
        return grid;
    }

    private Grid Columns(FrameworkElement left,FrameworkElement right,bool trade=false)
    {
        var grid=new Grid {Margin=new Thickness(0,0,trade?18:0,0)};
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        grid.Children.Add(left);grid.Children.Add(right);
        grid.SizeChanged+=(_,_)=>{
            bool narrow=grid.ActualWidth<860;
            Grid.SetColumnSpan(left,narrow?2:1);
            Grid.SetColumn(right,narrow?0:1);Grid.SetColumnSpan(right,narrow?2:1);
            Grid.SetRow(right,narrow?1:0);
            right.Margin=narrow?new Thickness(0,14,0,0):new Thickness(trade?22:12,0,0,0);
            if(trade)left.Margin=new Thickness(0,0,narrow?0:22,0);
        };
        return grid;
    }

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
        _navigation.Children.Add(StepNavigation());
        _navigation.Children.Add(new Border{Height=1,Background=Ink("Rule"),Margin=new Thickness(0,0,0,18)});
        var details=new StackPanel();
        details.Children.Add(enabled);
        var actions=new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right };
        var reset=ActionButton("Reset rule",()=>{if(Confirm("Restore this rule's bundled default?")){_draft.ResetRule(id);_editingNode=null;Refresh();}});
        reset.IsEnabled=_draft.HasDefault(id); actions.Children.Add(reset);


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
        var search=new StackPanel();
        _searchPage=search;
        var market=new DockPanel{Margin=new Thickness(0,0,0,12)};
        var context=Label(_league+"   ·   "+PriceCheckSettings.ListingLabel(_listing),12,"PopupMuted");

        selector.MaxWidth=300;selector.HorizontalAlignment=HorizontalAlignment.Left;
        market.Children.Add(selector);search.Children.Add(market);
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
                rule["reason"]=value;Changed();
            }));
            Field(details,"Unique target",picker);
        }
        else
        {
            var (intro,steps)=RuleText.Recipe(reason,String(rule["category"]));
            var explanation=TextField(intro,RuleText.ExplanationLimit,_=>{},true);
            var recipe=TextField(steps,RuleText.RecipeLimit,_=>{},true);
            bool crafting=String(rule["category"])=="crafting-base";
            void Update(object sender,TextChangedEventArgs e)
            {
                rule["reason"]=RuleText.CombineRecipe(explanation.Text,recipe.Text);
                Changed();
            }
            void Field(TextBox box,string title)
            {
                box.ToolTip="Type / to find items. Enter or Tab inserts a match. Esc closes the list.";
                box.MinHeight=94;
                box.MaxHeight=230;
                box.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
                box.TextAlignment=TextAlignment.Left;
                box.VerticalContentAlignment=VerticalAlignment.Top;
                box.AcceptsReturn=true;
                box.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                // Allow a full multiline paste even when WPF expands LF to CRLF.
                // The draft validator applies the limit after normalizing line breaks.
                int limit=box.MaxLength;
                box.MaxLength=2*limit;
                CraftCompletion.Attach(box);
                var field=Labeled(title,box);
                var count=Label("",11,"PopupMuted");
                count.HorizontalAlignment=HorizontalAlignment.Right;
                void Count()
                {
                    int used=box.Text.ReplaceLineEndings("\n").Length;
                    count.Text=$"{used} / {limit}";
                    count.Foreground=ItemPresentation.Ink(used>=limit?"Warning":"PopupMuted");
                }
                Count();
                box.TextChanged+=(_,_)=>Count();
                box.TextChanged+=Update;
                field.Children.Add(count);
                details.Children.Add(field);
            }
            Field(explanation,"Why is it valuable?  ·  / items");
            if(crafting)Field(recipe,"Crafting recipe (optional)  ·  One step per line");

        }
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
        var fromLink=new DockPanel();
        var url=TextField("",12000,_=>{});
        _undoClear=null;
        _clearSearch=()=>{
            if(_undoClear is {} restore)
            {
                _undoClear=null;
                restore();
            }
            else
            {
                var previous=rule["when"]!;
                var previousTitle=String(rule["title"]);
                var previousEditor=_statEditor;
                var previousUrl=url.Text;
                bool automatic=_automatic.Contains(id);
                rule["when"]=new JsonObject{["all"]=new JsonArray()};
                url.Clear();
                _undoClear=()=>{
                    rule["when"]=previous;
                    rule["title"]=previousTitle;
                    _statEditor=previousEditor;
                    if(!automatic)_automatic.Remove(id);
                    url.Text=previousUrl;
                };
            }
            _editingNode=null;
            _collapsedGroups.Clear();
            _foldedSections.Clear();
            RenderConditions();
            Changed();
            _detailScroll.ScrollToTop();
        };
        url.TextAlignment=TextAlignment.Left;
        url.Tag="Paste a full trade search URL";
        url.ToolTip="Compressed trade URL required. Short IDs cannot be decoded offline.";
        var import=ActionButton("Import search",()=>{
            var when=RuleSearchImport.Parse(url.Text,_catalog??throw new InvalidDataException("Trade stat catalog unavailable."),_pseudoStats);
            if(!Confirm("Replace the current conditions with this search? Your description and credits will stay unchanged."))return;
            rule["when"]=when;
            _editingNode=null;
            _automatic.Add(id);
            RenderConditions();Changed();
        });
        DockPanel.SetDock(import,Dock.Right);fromLink.Children.Add(import);fromLink.Children.Add(url);
        search.Children.Add(Columns(_identity,fromLink,true));
        var types=new StackPanel();
        var stats=new StackPanel();
        types.Children.Add(_items);
        stats.Children.Add(_conditions);
        search.Children.Add(Columns(types,stats,true));
        var price=new StackPanel();
        _pricePage=price;
        price.Children.Add(DialogLayout.Heading("Market listings"));
        context.Margin=new Thickness(0,0,0,12);
        price.Children.Add(context);
        _testActions.Margin=new Thickness(0,0,0,8);
        price.Children.Add(_testActions);
        price.Children.Add(_activityLine);
        price.Children.Add(_history);
        details.Children.Add(feedback);
        var settings=new StackPanel{Margin=new Thickness(0,14,0,0)};
        ValidityField(rule,settings);
        details.Children.Add(settings);
        var credits=new StackPanel{Margin=new Thickness(0,18,0,0)};
        credits.Children.Add(DialogLayout.Heading("Contributor"));
        CreatorField(rule,credits);
        details.Children.Add(credits);
        GuideField(rule,details);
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
        details.Children.Add(new Expander {Header="Reset or delete",Content=actions,Margin=new Thickness(0,15,0,5),Foreground=deleteRule.Foreground});
        _details.Children.Add(search);
        _details.Children.Add(price);
        var preview=new StackPanel();
        preview.Children.Add(DialogLayout.Heading("Live preview"));
        var hint=Label("As shown in the item inspector",12,"PopupMuted");
        hint.Margin=new Thickness(0,0,0,10);
        preview.Children.Add(hint);
        preview.Children.Add(new Border{Background=Ink("PopupSurface"),BorderBrush=Ink("Frame"),
            BorderThickness=new Thickness(1),Padding=new Thickness(12),Child=_copy});
        _infoPage=Columns(details,preview,true);
        _details.Children.Add(_infoPage);
        RenderConditions();
        Step(0);
    }

    private static JsonObject NewCanonicalStat() =>
        new() { ["tradeStat"] = new JsonObject { ["id"] = "" } };

    private void ValidityField(JsonObject rule,Panel settings)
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
        Field(settings,"Active",ChoiceField([new("always","Always"),new("current","Current league"),new("league","Specific league"),new("days","First days of a league")],mode,key=>{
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
        Paint();settings.Children.Add(controls);
    }
}
