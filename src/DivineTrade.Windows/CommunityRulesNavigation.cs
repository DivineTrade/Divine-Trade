// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using DivineTrade.Core;

namespace DivineTrade.Windows;

internal sealed partial class CommunityRulesWindow
{
    private readonly RuleActivity _activity;
    private readonly string _listing;
    private readonly StackPanel _navigation=new();
    private readonly TextBlock _activityLine=Label("",13,"Gold");
    private readonly Button _duplicate,_back,_searchButton,_tradeButton,_share,_importRule;
    private readonly Expander _manage;
    private readonly TextBlock _heading;
    private readonly DockPanel _sidebar=new();
    private readonly WrapPanel _testActions=new();
    private readonly StackPanel _history=new();
    private RuleActivity.Check? _shown;
    private readonly HighlightFeedbackAudio _previewAudio=new();
    private readonly TradeStatCatalog? _catalog;
    private string? _category;
    private bool _creating;
    private string _filterText="";
    private string? _scope;
    private double _listOffset;
    private bool _slideClosed;

    private void Help(string text)
    {
        var hint=Label(text,12,"PopupMuted");
        hint.Margin=new Thickness(0,2,0,9);
        _details.Children.Add(hint);
    }
    private void Section(string title,string text)
    {
        var caption=DialogLayout.Heading(title);
        caption.Margin=new Thickness(0,16,0,2);
        _details.Children.Add(caption);
        Help(text);
    }
    private void Page(bool home,bool selected)
    {
        _demo.Stop();
        _previewAudio.Stop();
        _previewAudio.Category=selected?_category:null;
        _editingNode=null;
        _conditionSummaries.Clear();
        _conditions.Children.Clear();
        _details.Children.Clear();
        _navigation.Children.Clear();
        _sidebar.Children.Clear();
        _sidebar.Visibility=home||_creating?Visibility.Collapsed:Visibility.Visible;
        _detailScroll.ScrollToTop();
        _manage.Visibility=_importRule.Visibility=home?Visibility.Visible:Visibility.Collapsed;
        _back.Visibility=home?Visibility.Collapsed:Visibility.Visible;
        _duplicate.Visibility=_share.Visibility=_tradeButton.Visibility=_searchButton.Visibility=selected?Visibility.Visible:Visibility.Collapsed;
        _heading.Text=home?"Community rules":_creating?"New rule":"Edit rule";

    }
    private void Overview()
    {
        _selected=null;_category=null;_creating=false;
        _filterText="";_scope=null;_listOffset=0;
        Page(true,false);
        if(!_draft.CanEdit){RenderDetails();Changed();return;}
        var bar=new WrapPanel {Margin=new Thickness(0,12,0,12)};
        var edit=ActionButton("Edit rule",()=>ChooseCategory(null));
        var create=ActionButton("+ New rule",()=>ChooseCategory(null,true));
        edit.IsEnabled=_draft.RuleCount>0;
        create.BorderBrush=Ink("Gold");
        foreach(var button in new[]{edit,create}){button.Padding=new Thickness(24,8,24,8);bar.Children.Add(button);}
        _details.Children.Add(bar);
        var all=_draft.Rules;
        Help("Select a category to browse its rules. Matches count distinct item texts per rule on this PC.");
        var tiles=new WrapPanel();
        _details.Children.Add(tiles);
        foreach(var category in HighlightCategories.All.Values.OrderByDescending(c=>c.Priority))
        {
            var rows=all.Where(r=>String(r["category"])==category.Id).ToArray();
            var card=ActionButton("",()=>ChooseCategory(category.Id,rows.Length==0));
            card.Width=298;card.MinHeight=111;card.Margin=new Thickness(0,0,10,10);
            card.Padding=new Thickness(13,10,13,10);
            card.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            card.ToolTip=category.Info;
            var body=new StackPanel();
            body.Children.Add(CategoryVisual.Caption(category,16));
            var count=Label($"{rows.Count(r=>(bool?)r["enabled"]==true)} of {rows.Length} enabled",14);
            count.Margin=new Thickness(0,9,0,5);
            body.Children.Add(count);
            var hits=rows.Sum(r=>_activity.Hits(RuleId(r)));
            body.Children.Add(Label($"You had {hits} {(hits==1?"match":"matches")} with this category",12,"PopupMuted"));
            card.Content=body;tiles.Children.Add(card);
        }
        if(_activity.StorageError)Help("Some local activity could not be read or saved.");
        Changed();
    }
    private JsonObject[] CategoryRules()=>_draft.Rules.Where(r=>String(r["category"])==_category)
        .OrderBy(r=>String(r["title"]),StringComparer.OrdinalIgnoreCase).ToArray();
    private void Duplicate()
    {
        if(Selected() is not {} original)return;
        var id=_draft.AddRule();
        var copy=_draft.Rules.Single(r=>RuleId(r)==id);
        foreach(var field in new[]{"category","when","reason","validity"})
            if(original[field] is {} value)copy[field]=value.DeepClone();
        string title="Copy of "+String(original["title"]);
        copy["title"]=title[..Math.Min(120,title.Length)];
        OpenRule(id);
        Notice("Disabled copy. Check the conditions and add optional credits before sharing.");
    }
    private void Refresh()
    {
        if(_selected is {} id)OpenRule(id);else Overview();
    }
    private void OpenRule(string id)
    {
        _selected=id;
        if(Selected() is not {} rule){Overview();return;}
        _category=String(rule["category"]);
        if(_scope!=null && _scope!=_category){_scope=_category;_listOffset=0;}
        _creating=false;
        Page(false,true);
        Navigation();
        RenderDetails();
        Changed();
    }
    private void ChooseCategory(string? category,bool create=false)
    {
        _category=category;
        _scope=category;_filterText="";_listOffset=0;
        _selected=null;
        _creating=create;
        if(create && category!=null)
        {
            var id=_draft.AddRule(_league);
            var rule=_draft.Rules.Single(r=>RuleId(r)==id);
            rule["category"]=category;
            rule["title"]="";rule["reason"]="";
            rule["when"]=new JsonObject {["all"]=new JsonArray()};
            OpenRule(id);
            _heading.Text="New rule";
            Notice("New rules start disabled. Complete the required fields (*) and test before enabling.");
            return;
        }
        Page(false,false);
        Navigation();
        if(category==null)Help(create?"Choose a category to start a disabled draft.":"Choose a rule on the left or search across categories.");
        else if(CategoryRules().Length==0)Help("No rules in this category yet. Use New rule to create one.");
        else Help("Select a rule on the left. Clear the category to search all rules.");
        Changed();
    }
    private void Navigation()
    {
        if(_creating)
        {
            var pills=new WrapPanel();
            _navigation.Children.Add(pills);
            foreach(var c in HighlightCategories.All.Values.OrderByDescending(c=>c.Priority))
            {
                var pill=ActionButton("",()=>ChooseCategory(c.Id,true));
                pill.Content=CategoryVisual.Caption(c,13);
                pill.SetResourceReference(FrameworkElement.StyleProperty,"RuleCategoryPill");
                pill.ToolTip=c.Info;
                pills.Children.Add(pill);
            }
            return;
        }
        var panel=new DockPanel {Width=Math.Clamp(Width*.32,194,310),Margin=new Thickness(0,0,8,0)};
        var rows=new StackPanel();
        var filter=TextField(_filterText,100,text=>_filterText=text);
        filter.Tag="Find rule";
        filter.ToolTip="Find by name, contributor, guide or explanation";
        var scroll=Scroll(rows);
        var scopeButton=DialogLayout.ActionButton("Show all categories");
        var creators=_draft.Creators.ToDictionary(c=>c.Id,c=>c.DisplayName);
        var guides=_draft.Guides;
        void Populate()
        {
            scopeButton.Visibility=_scope==null?Visibility.Collapsed:Visibility.Visible;
            rows.Children.Clear();
            var term=filter.Text.Trim();
            var rules=_draft.Rules;
            foreach(var c in HighlightCategories.All.Values.OrderByDescending(c=>c.Priority))
            {
                if(_scope!=null && _scope!=c.Id)continue;
                bool first=true;
                foreach(var r in rules.Where(r=>String(r["category"])==c.Id).OrderBy(r=>String(r["title"])))
                {
                    if(term.Length>0)
                    {
                        var refs=(r["strategyIds"] as JsonArray)?.Select(String)??Enumerable.Empty<string>();
                        var words=new[]{String(r["title"]),String(r["reason"]),creators.GetValueOrDefault(String(r["creatorId"]))??"",c.Label}
                            .Concat(guides.Where(g=>g.Id==String(r["strategyId"])||refs.Contains(g.Id)).Select(g=>g.Label));
                        if(!words.Any(t=>t.Contains(term,StringComparison.OrdinalIgnoreCase)))continue;
                    }
                    if(first)
                    {
                        var heading=CategoryVisual.Caption(c,13);
                        heading.Margin=new Thickness(0,10,0,6);rows.Children.Add(heading);first=false;
                    }
                    var line=new DockPanel();
                    var on=new CheckBox {IsChecked=(bool?)r["enabled"]==true,Style=(Style)Application.Current.FindResource("CompactCheck"),
                        VerticalAlignment=VerticalAlignment.Center,ToolTip="Enable this rule"};
                    on.Click+=(_,_)=>{r["enabled"]=on.IsChecked==true;Changed();};
                    line.Children.Add(on);
                    string id=RuleId(r);
                    var open=ActionButton("",()=>{
                        _listOffset=scroll.VerticalOffset;
                        _slideClosed=true;
                        OpenRule(id);
                    });
                    open.Content=Label(string.IsNullOrWhiteSpace(String(r["title"]))?"Untitled rule":String(r["title"]),13);
                    open.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    open.ToolTip=$"{_activity.Hits(id)} matches · "+LastCheck(r);
                    if(id==_selected)open.BorderBrush=Ink("Gold");
                    line.Children.Add(open);rows.Children.Add(line);
                }
            }
            if(rows.Children.Count==0)rows.Children.Add(Label("No matching rules"));
        }
        scopeButton.Click+=(_,_)=>{_scope=null;Populate();scroll.ScrollToTop();};
        filter.TextChanged+=(_,_)=>{Populate();scroll.ScrollToTop();};
        foreach(var element in new FrameworkElement[]{ActionButton("+ New rule",()=>ChooseCategory(_category,true)),scopeButton,filter})
        { DockPanel.SetDock(element,Dock.Top);panel.Children.Add(element); }
        panel.Children.Add(scroll);
        panel.HorizontalAlignment=HorizontalAlignment.Right;
        var viewport=new Grid {ClipToBounds=true};
        viewport.Children.Add(panel);
        bool expanded=false;
        var toggle=DialogLayout.ActionButton("");
        toggle.Click+=(_,_)=>Run(()=>Show(!expanded,true));
        toggle.VerticalAlignment=VerticalAlignment.Top;
        toggle.Padding=new Thickness(4,6,4,6);
        void Show(bool visible,bool animate)
        {
            if(expanded)_listOffset=scroll.VerticalOffset;
            expanded=visible;
            if(visible || animate)
            {
                Populate();
                scroll.ScrollToVerticalOffset(_listOffset);
            }
            double full=panel.Width+8;
            double target=visible?full:0;
            viewport.IsEnabled=visible;
            viewport.Width=target;
            viewport.BeginAnimation(FrameworkElement.WidthProperty,animate && SystemParameters.ClientAreaAnimation
                ?new DoubleAnimation(visible?0:full,target,TimeSpan.FromMilliseconds(165))
                    {FillBehavior=FillBehavior.Stop,EasingFunction=new QuadraticEase {EasingMode=EasingMode.EaseOut}}
                :null);
            toggle.Content=visible?"◀":"▶";
            toggle.ToolTip=visible?"Hide rules":"Show rules";
        }
        _sidebar.Children.Add(viewport);_sidebar.Children.Add(toggle);
        Show(_selected==null,_slideClosed);
        _slideClosed=false;
    }
    private string LastCheck(JsonObject rule)
    {
        var check=_activity.Latest(RuleId(rule));
        if(check==null)return "No search yet";
        var stale=check.Conditions!=RuleActivity.Fingerprint(rule["when"]!.ToJsonString())||
            check.League!=_league||check.Listing!=_listing;
        return (stale?"Previous filters or market · ":"")+check.Result+"  ·  "+check.League+"  ·  "+
            PriceCheckSettings.ListingLabel(check.Listing)+"  ·  "+check.Time.ToLocalTime().ToString("g")+
            (check.Cached?" · Cached":"")+(check.Variant==""?"":" · "+TradeStatCatalog.DisplayTextForId(_catalog,check.Variant,embedded:true));
    }
    private void UpdateActivity()
    {
        if(Selected() is not {} rule)return;
        var id=RuleId(rule);
        _activityLine.Text=$"{_activity.Hits(id)} matches  ·  {_activity.Searches(id)} searches  ·  "+LastCheck(rule);
        var latest=_activity.Latest(id);
        if(ReferenceEquals(latest,_shown))return;
        _shown=latest;
        _history.Children.Clear();
        foreach(var check in _activity.Recent(id))
        {
            var offers=new StackPanel {Margin=new Thickness(15,3,0,7)};
            int n=0;
            foreach(var offer in check.Offers??[])offers.Children.Add(Label($"{++n}.   {offer}",12));
            if(n==0)offers.Children.Add(Label("No listing details recorded.",12,"PopupMuted"));
            var caption=$"{check.Time.ToLocalTime():G} · {check.League} · {PriceCheckSettings.ListingLabel(check.Listing)} · {check.Result}"+
                (check.Cached?" · Cached":"")+(check.Variant==""?"":" · "+TradeStatCatalog.DisplayTextForId(_catalog,check.Variant,embedded:true));
            _history.Children.Add(new Expander {Header=Label(caption),Content=offers,Foreground=Ink("PopupText")});
        }
    }
}
