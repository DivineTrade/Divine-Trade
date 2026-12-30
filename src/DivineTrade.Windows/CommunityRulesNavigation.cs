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
    private readonly Button _editRule,_priceRule,_duplicate,_back,_searchButton,_tradeButton,_share,_importRule;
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
    private readonly Button _new,_next;
    private readonly HashSet<string> _automatic=new(),_fresh=new();
    private string? _remember;
    private readonly StackPanel _copy=new();
    private bool _editing;
    private int _step;
    private string? _originalWhen;
    private bool Mine(JsonObject r)=>!_draft.HasDefault(RuleId(r)) ||
        (_draft.ContributorKey is Guid key && String(r["creatorId"])=="local-"+key.ToString("N"));
    private void DrawCopy(JsonObject rule)
    {
        _copy.Children.Clear();
        var category=String(rule["category"]);
        RuleCopy.Category(_copy,category);
        RuleCopy.Text(_copy,new HighlightMatch(RuleId(rule),String(rule["title"]),"",[])
            { Category=category,Reason=String(rule["reason"]) },market:_craftMarket,preview:true);
        RuleCopy.Guides(_copy,category,_draft.LinkedGuides(RuleId(rule)));
        RuleCopy.Credit(_copy,_draft.Creators.FirstOrDefault(c=>c.Id==String(rule["creatorId"])));
    }
    private void Browse(JsonObject rule)
    {
        _editing=false;
        _selected=RuleId(rule);
        _category=String(rule["category"]);
        _heading.Text=_scope=="mine"?"My rules":_scope==null?"All rules":HighlightCategories.Find(_category)?.Label;
        _details.Children.Clear();
        DrawCopy(rule);
        _details.Children.Add(_copy);
        var conditionsHeading=DialogLayout.Heading("Conditions");
        conditionsHeading.Margin=new Thickness(0,20,0,6);
        _details.Children.Add(conditionsHeading);
        foreach(var node in RuleOperators.Descendants(rule["when"]!.AsObject(),positiveOnly:false))
        {
            var op=RuleOperators.Of(node);
            if(op.Key=="all" && ReferenceEquals(node,rule["when"]))continue;
            var row=Label(op.Label+"   "+CommunityRuleEditorDraft.DescribeCondition(node,_catalog));
            row.Margin=new Thickness(0,4,0,4);
            _details.Children.Add(row);
        }
        _details.Children.Add(_activityLine);
        _detailScroll.ScrollToTop();
        Changed();
    }

    private void Help(string text)
    {
        var hint=Label(text,12,"PopupMuted");
        hint.Margin=new Thickness(0,2,0,9);
        _details.Children.Add(hint);
    }
    private void Page(bool home,bool selected)
    {
        _editing=selected;
        foreach(FrameworkElement child in new FrameworkElement[]{_identity,_items,_copy,_testActions,_activityLine,_history})
        {
            if(child.Parent is Border border)border.Child=null;
            else (child.Parent as Panel)?.Children.Remove(child);
        }
        _demo.Stop();
        _previewAudio.Stop();
        _previewAudio.Category=selected?_category:null;
        _editingNode=null;
        _conditionSummaries.Clear();
        _conditions.Children.Clear();
        _details.Children.Clear();
        _navigation.Children.Clear();
        _sidebar.Children.Clear();
        _sidebar.Visibility=home||_creating||selected?Visibility.Collapsed:Visibility.Visible;
        _detailScroll.ScrollToTop();
        _manage.Visibility=_importRule.Visibility=home?Visibility.Visible:Visibility.Collapsed;
        _back.Content=selected?"← Rules":"← Overview";
        _back.Visibility=home?Visibility.Collapsed:Visibility.Visible;
        _heading.Text=home?"Community rules":_creating?"New rule":"Edit rule";

    }
    private void Overview()
    {
        _selected=null;_category=null;_creating=false;
        _filterText="";_scope=null;_listOffset=0;
        Page(true,false);
        if(!_draft.CanEdit){RenderDetails();Changed();return;}
        var tiles=new System.Windows.Controls.Primitives.UniformGrid {Columns=3};
        _details.Children.Add(tiles);
        void Card(string? key,FrameworkElement caption,JsonObject[] rows)
        {
            var card=ActionButton("",()=>ChooseCategory(key));
            card.MinHeight=94;card.Margin=new Thickness(0,0,9,9);
            card.Padding=new Thickness(12);card.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            var body=new StackPanel();
            body.Children.Add(caption);
            var hits=rows.Sum(r=>_activity.Hits(RuleId(r)));
            var count=Label($"{rows.Count(r=>(bool?)r["enabled"]==true)} / {rows.Length} enabled · {hits} {(hits==1?"match":"matches")}",12,"PopupMuted");
            count.Margin=new Thickness(0,8,0,0);
            body.Children.Add(count);
            card.Content=body;tiles.Children.Add(card);
        }
        Card("mine",Label("★  My rules",16,"Gold"),_draft.Rules.Where(Mine).ToArray());
        foreach(var c in HighlightCategories.All.Values.OrderByDescending(c=>c.Priority))
            Card(c.Id,CategoryVisual.Caption(c,15),_draft.Rules.Where(r=>String(r["category"])==c.Id).ToArray());
        Card(null,Label("All rules",16,"Gold"),_draft.Rules.ToArray());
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
        _fresh.Add(id);_automatic.Add(id);
        string title="Copy of "+String(original["title"]);
        copy["title"]=title[..Math.Min(120,title.Length)];
        OpenRule(id);
        Notice("Disabled copy. Check the conditions and add optional credits before sharing.");
    }
    private void Refresh()
    {
        if(_selected is {} id)
        {
            int step=_editing?_step:0;
            OpenRule(id);
            if(_editing && step!=0)Step(step);
        }
        else Overview();
    }
    private void OpenRule(string id)
    {
        _selected=id;
        if(Selected() is not {} rule){Overview();return;}
        _category=String(rule["category"]);
        if(_scope!=null && _scope!="mine" && _scope!=_category){_scope=_category;_listOffset=0;}
        _creating=false;
        Page(false,true);
        _originalWhen=rule["when"]?.ToJsonString();
        RenderDetails();
        Changed();
    }
    private void ChooseCategory(string? category,bool create=false)
    {
        _category=category;
        _scope=category;_filterText="";_listOffset=0;
        _selected=_remember;_remember=null;
        _creating=create;
        if(create && category!=null)
        {
            var id=_draft.AddRule(_league);
            var rule=_draft.Rules.Single(r=>RuleId(r)==id);
            rule["category"]=category;
            rule["title"]="";rule["reason"]="";
            var entries=new JsonArray();
            if(category is "corruption-gamba" or "chancing-base")
                entries.Add(new JsonObject {["not"]=new JsonObject {["state"]=new JsonArray("Corrupted")}});
            if(category=="chancing-base")entries.Add(new JsonObject {["rarity"]=new JsonArray("Normal")});
            rule["when"]=new JsonObject {["all"]=entries};
            _fresh.Add(id);_automatic.Add(id);
            OpenRule(id);

            Notice("New rules start disabled.");
            return;
        }
        Page(false,false);
        Navigation();
        if(create)Help("Choose a category");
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
        var panel=new DockPanel {Width=Math.Clamp(ActualWidth*.30,194,300),Margin=new Thickness(0,0,8,0)};
        var rows=new StackPanel();
        var filter=TextField(_filterText,100,text=>_filterText=text);
        filter.Tag="Find rule";
        filter.ToolTip="Find by name, contributor, guide or explanation";
        var scroll=Scroll(rows);

        var creators=_draft.Creators.ToDictionary(c=>c.Id,c=>c.DisplayName);
        var guides=_draft.Guides;
        void Populate()
        {
            JsonObject? candidate=null;
            var buttons=new List<(Button Button,JsonObject Rule)>();
            rows.Children.Clear();
            var term=filter.Text.Trim();
            var rules=_draft.Rules;
            foreach(var c in HighlightCategories.All.Values.OrderByDescending(c=>c.Priority))
            {
                if(_scope!=null && _scope!="mine" && _scope!=c.Id)continue;
                bool first=true;
                foreach(var r in rules.Where(r=>String(r["category"])==c.Id).OrderBy(r=>String(r["title"])))
                {
                    if(_scope=="mine" && !Mine(r))continue;
                    if(term.Length>0)
                    {
                        var refs=(r["strategyIds"] as JsonArray)?.Select(String)??Enumerable.Empty<string>();
                        var words=new[]{String(r["title"]),String(r["reason"]),creators.GetValueOrDefault(String(r["creatorId"]))??"",c.Label}
                            .Concat(guides.Where(g=>g.Id==String(r["strategyId"])||refs.Contains(g.Id)).Select(g=>g.Label));
                        if(!words.Any(t=>t.Contains(term,StringComparison.OrdinalIgnoreCase)))continue;
                    }
                    if(first && _scope!=c.Id)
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
                    if(candidate==null || id==_selected)candidate=r;
                    var open=ActionButton("",()=>Select(r));
                    open.PreviewMouseDoubleClick+=(_,e)=>{
                        if(e.ChangedButton!=System.Windows.Input.MouseButton.Left)return;
                        e.Handled=true;
                        Run(()=>OpenRule(id));
                    };
                    buttons.Add((open,r));
                    open.Content=Label(string.IsNullOrWhiteSpace(String(r["title"]))?"Untitled rule":String(r["title"]),13);
                    open.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    System.Windows.Automation.AutomationProperties.SetAutomationId(open,"RuleRow."+id);
                    open.ToolTip=$"{_activity.Hits(id)} matches · "+LastCheck(r);

                    line.Children.Add(open);rows.Children.Add(line);
                }
            }
            void Select(JsonObject r)
            {
                Browse(r);
                foreach(var pair in buttons)
                {
                    bool active=ReferenceEquals(r,pair.Rule);
                    pair.Button.BorderBrush=active?Ink("Gold"):System.Windows.Media.Brushes.Transparent;
                    pair.Button.Background=active?Ink("Frame"):System.Windows.Media.Brushes.Transparent;
                }
            }
            if(candidate!=null)Select(candidate);
            else
            {
                _selected=null;_details.Children.Clear();
                _heading.Text=_scope=="mine"?"My rules":_scope==null?"All rules":HighlightCategories.Find(_scope)?.Label;
                Help(term.Length>0?"No matching rules.":"No rules here yet. Choose + New rule to begin.");
                Changed();
            }
        }
        filter.TextChanged+=(_,_)=>{Populate();scroll.ScrollToTop();};
        DockPanel.SetDock(filter,Dock.Top);panel.Children.Add(filter);
        panel.Children.Add(scroll);
        _sidebar.Children.Add(panel);
        Populate();
        scroll.ScrollToVerticalOffset(_listOffset);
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
