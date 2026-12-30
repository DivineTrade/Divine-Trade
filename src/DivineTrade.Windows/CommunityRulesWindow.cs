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
    private readonly HighlightBurstLayer _demo=new();
    private readonly HighlightRuleStore _store;
    private CommunityRuleEditorDraft _draft;

    private readonly CraftingItems.Market? _craftMarket;
    private readonly string _league;

    private readonly PseudoStats? _pseudoStats;
    private readonly GameCatalogs _gameCatalogs;
    private readonly TradeMappings? _tradeMappings;
    private string? _initialText;
    private readonly CommunityBaseCatalog _baseCatalog;
    private readonly string[] _bundledUniques;
    private bool _loadedPersonal;
    private string? _loadWarning;
    private bool _resetRequested;
    private readonly StackPanel _details = new(), _conditions = new();
    private readonly ScrollViewer _detailScroll;
    private readonly TextBlock _summary = new(), _message = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _save;
    private readonly CheckBox _allRules;
    private readonly List<(JsonObject Node, TextBlock Text)> _conditionSummaries = new();
    private JsonObject? _editingNode;
    // Group visibility is independent of which condition is being edited.
    private readonly HashSet<JsonObject> _collapsedGroups = new(ReferenceEqualityComparer.Instance);
    private string? _selected;
    public string? SavedMessage { get; private set; }

    private sealed record Choice(string Key, string Label) { public override string ToString()=>Label; }
    private static Choice[] Choices(Func<RuleOperator,bool> accepts) =>
        RuleOperators.All.Where(accepts).Select(o=>new Choice(o.Key,o.Label)).ToArray();
    private static readonly Choice[] Types=Choices(o=>!o.IsGroup);
    private static readonly Choice[] GroupTypes=Choices(o=>o.GroupPicker);
    private static readonly Choice[] LogicalTypes=Choices(o=>o.Shape==RuleShape.Conditions);
    public CommunityRulesWindow(HighlightRuleStore store, GameCatalogs gameCatalogs, TradePricingClient pricing, PriceCheckSettings settings,RuleActivity activity,SearchRuleSeed? seed=null,CommunityUpdates? updates=null,TradeMappings? tradeMappings=null,PoeNinjaReferenceClient? economy=null)
    {
        _store = store; _activity=activity; _listing=settings.Listing;
        _gameCatalogs=gameCatalogs; _tradeMappings=tradeMappings;
        _catalog=gameCatalogs.Trade; _pseudoStats=gameCatalogs.Pseudo;
        var league=settings.League;
        _league=league;
        if(economy!=null)_craftMarket=new(economy,league,settings.MarketCurrency);
        _baseCatalog=gameCatalogs.Bases;
        var load=store.Load();
        _loadedPersonal=load.IsPersonal;
        _loadWarning=load.Warning;
        string starter=store.DefaultText();
        var curated=JsonNode.Parse(starter)!["rules"]!.AsArray()
            .SelectMany(r=>UniqueNames(r!["when"]!.AsObject())).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        _bundledUniques=gameCatalogs.BundledUniqueNames.Concat(curated).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n=>n,StringComparer.OrdinalIgnoreCase).ToArray();
        // The store returns the compatible personal or bundled default pack.
        try { _initialText=store.EditorText(); }
        catch (InvalidDataException) { _initialText=null; }
        _draft=new CommunityRuleEditorDraft(_initialText??starter,starter);
        _draft.ContributorKey=settings.ContributorKey;
        if(seed!=null)
        {
            _selected=seed.AddTo(_draft,out var skipped,_catalog,_pseudoStats);
            if(skipped.Length>0)ContentRendered+=(_,_)=>MessageBox.Show(this,
                "This draft is disabled. Review the following filters that could not be transferred.\n\n"+string.Join("\n",skipped),
                "Partial rule",MessageBoxButton.OK,MessageBoxImage.Warning);
        }
        Title="DivineTrade · Community rules";
        _previewAudio.Configure(true,settings.HighlightVolumePercent,settings.HighlightSoundPath);
        Width=1020;Height=940;
        void FitMonitor()
        {
            var handle=new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var area=System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
            var dpi=VisualTreeHelper.GetDpi(this);
            MaxWidth=area.Width*2.0/(3*dpi.DpiScaleX);
            MaxHeight=area.Height*.94/dpi.DpiScaleY;
            MinWidth=Math.Min(740,MaxWidth);MinHeight=Math.Min(450,MaxHeight);
        }
        SourceInitialized+=(_,_)=>FitMonitor();
        LocationChanged+=(_,_)=>{if(IsLoaded)FitMonitor();};
        DpiChanged+=(_,_)=>Dispatcher.InvokeAsync(FitMonitor);
        DialogLayout.Apply(this,activateOnLoad:false);
        ShowInTaskbar=true; ResizeMode=ResizeMode.CanResize;
        var root=new DockPanel {Margin=DialogLayout.Inset,HorizontalAlignment=HorizontalAlignment.Stretch};

        var header=new StackPanel { Margin=new Thickness(0,0,0,8) };
        var heading=new DockPanel();
        var library=new WrapPanel();
        var more=_manage=new Expander {Header="Manage packs",Foreground=Ink("PopupMuted"),Content=library,Margin=new Thickness(0,4,0,0)};

        _summary.Margin=new Thickness(0,2,0,5); _summary.Foreground=Ink("PopupMuted"); _summary.FontSize=10;
        var tools=new WrapPanel();
        var community=ActionButton("Install update…",()=>{
            if(updates==null)return;
            var picker=new Microsoft.Win32.OpenFileDialog { Filter="Community update (*.json)|*.json" };
            if(picker.ShowDialog(this)!=true || !Confirm("Install a community data update from a trusted source? Personal rules are retained."))return;
            try { Notice(updates.Stage(File.OpenRead(picker.FileName))?"Update saved. Restart DivineTrade to apply.":"Already up to date."); }
            catch(Exception ex) when(CommunityUpdates.Recoverable(ex)){ Notice("Update skipped. "+ex.Message,true); }
        });
        community.IsEnabled=updates!=null;
        community.ToolTip="Community data "+HighlightRules.Parse(starter).PackVersion+" · Install a DivineTrade-community.json release";
        library.Children.Add(community);
        library.Children.Add(ActionButton("Clear local stats…",()=>{
            if(!Confirm("Clear all match counts and rule search history on this PC? This cannot be undone. Your rules will stay unchanged."))return;
            _activity.Clear();
            Overview();
            Notice("Local activity cleared.");
        }));
        library.Children.Add(ActionButton("Paste shared rule",()=>{
            string text;
            try {text=Clipboard.GetText();}
            catch(System.Runtime.InteropServices.COMException){Notice("Clipboard busy. Try again.",true);return;}
            if(!text.TrimStart().StartsWith("{",StringComparison.Ordinal) || text.Length>262144)
            {Notice("Copy one shared rule as JSON first.",true);return;}
            OpenRule(_draft.AddSharedRule(text));
            Notice("Imported as a disabled draft. Review the rule before enabling it.");
        }));
        tools.Children.Add(_importRule=ActionButton("Import rule…",AddShared));
        library.Children.Add(ActionButton("Test clipboard",TestClipboard));
        library.Children.Add(ActionButton("Import…",Import));
        library.Children.Add(ActionButton("Export…",Export));
        library.Children.Add(ActionButton("Reset defaults",ResetAll));
        DockPanel.SetDock(tools,Dock.Right);
        heading.Children.Add(tools);
        var back=ActionButton("← Overview",()=>{
            if(!_editing){ Overview();return; }
            var active=_selected;
            if(active!=null && _fresh.Contains(active) && Selected() is {} draft && (string.IsNullOrWhiteSpace(String(draft["reason"])) || draft["when"]?["all"] is JsonArray {Count:0}))
            {
                if(!Confirm("Discard this incomplete rule?"))return;
                _draft.RemoveRule(active);
                _fresh.Remove(active);
                active=null;
            }
            _remember=active;
            ChooseCategory(_scope);
        });
        _back=back;
        DockPanel.SetDock(back,Dock.Left);heading.Children.Add(back);
        heading.Children.Add(_heading=DialogLayout.Heading("Community rules"));
        header.Children.Add(heading);
        header.Children.Add(more);
        DockPanel.SetDock(header,Dock.Top); root.Children.Add(header);

        var footer=new DockPanel { Margin=new Thickness(0,12,0,0) };
        var actions=new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right };
        void CheckPrice(bool trade)
        {
            var rule=Selected()??throw new InvalidDataException("Select a rule first.");
            if(_catalog==null)throw new InvalidDataException("Trade stat catalog unavailable.");
            var variants=RuleTradeSearch.Create(JsonSerializer.SerializeToElement(rule["when"]),_catalog,league,settings.Listing);
            string conditions=rule["when"]!.ToJsonString();
            RulePriceWindow.ShowSearch(this,String(rule["title"]),variants,pricing,trade,
                (query,variant,result)=>_activity.Searched(RuleId(rule),conditions,query,variant,result));
            UpdateActivity();
        }
        var priceSearch=_searchButton=ActionButton("Search listings",()=>CheckPrice(false));
        priceSearch.ToolTip="Check current listings for the selected rule, including unsaved edits.";
        priceSearch.Style=(Style)Application.Current.FindResource("RulePrimaryButton"); _testActions.Children.Add(priceSearch);
        var trade=_tradeButton=ActionButton("Trade ↗",()=>CheckPrice(true));
        trade.ToolTip="Open the selected rule on the official trade site.";
        trade.Margin=new Thickness(0,0,20,4); _testActions.Children.Add(trade);
        _testActions.Children.Add(ActionButton("Test clipboard",TestClipboard));
        _new=ActionButton("+ New rule",()=>ChooseCategory(_scope=="mine"?null:_scope,true));
        _next=ActionButton("Price Check →",()=>Step(Math.Min(2,_step+1)));
        _editRule=ActionButton("Edit",()=>OpenRule(_selected!));
        _priceRule=ActionButton("Price Check",()=>{OpenRule(_selected!);Step(1);});
        _duplicate=ActionButton("Duplicate",Duplicate);
        _share=ActionButton("Share…",Share);
        foreach(var action in new[]{_editRule,_priceRule,_duplicate,_share})actions.Children.Add(action);
        actions.Children.Add(_new);
        _clear=ActionButton("Clear",()=>_clearSearch?.Invoke());
        _clear.ToolTip="Clear item filters, stat groups and the import field";
        actions.Children.Add(_clear);
        actions.Children.Add(_next);
        _save=ActionButton("Save",Save); actions.Children.Add(_save);
        foreach(var cta in new[]{_new,_next,_save})
        {
            cta.Style=(Style)Application.Current.FindResource("RulePrimaryButton");
        }
        DockPanel.SetDock(actions,Dock.Right); footer.Children.Add(actions);
        _message.Foreground=Ink("PopupMuted"); _message.VerticalAlignment=VerticalAlignment.Center;
        var status=new StackPanel();status.Children.Add(_summary);status.Children.Add(_message);footer.Children.Add(status);
        DockPanel.SetDock(footer,Dock.Bottom); root.Children.Add(footer);

        _allRules=new CheckBox { Style=(Style)Application.Current.FindResource("CompactCheck"), IsThreeState=true,
            Content="Enable all rules",Margin=new Thickness(10,4,0,4)};
        _allRules.Click+=(_,_)=>Run(()=>{
            bool enable=_draft.AllEnabled!=true;
            if(Confirm(enable?"Enable all rules, including disabled drafts?":"Disable all rules in this profile?"))
                _draft.SetAllEnabled(enable);
            Refresh();
        });
        library.Children.Add(_allRules);
        _detailScroll=Scroll(_details);
        DockPanel.SetDock(_navigation,Dock.Top);
        root.Children.Add(_navigation);
        DockPanel.SetDock(_sidebar,Dock.Left);root.Children.Add(_sidebar);
        root.Children.Add(_detailScroll);
        var host=new Grid();
        host.Children.Add(root);host.Children.Add(_demo);Content=host;
        Closed+=(_,_)=>{_previewAudio.Dispose();_demo.Stop();};
        Closing+=OnClosing;
        KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Escape){e.Handled=true;Close();}};
        if(seed!=null){_fresh.Add(_selected!);_automatic.Add(_selected!);OpenRule(_selected!);}else Overview();
        if (load.Warning is not null) Notice(load.Warning,true);
    }

    private static ScrollViewer Scroll(UIElement content)
    {
        var scroll=new ScrollViewer { Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled };
        scroll.Resources.Add(typeof(ScrollBar),(Style)Application.Current.FindResource("CompactScrollBar"));
        return scroll;
    }

    private static Brush Ink(string key)=>(Brush)Application.Current.FindResource(key);
    private static TextBlock Label(string text,double size=12,string ink="PopupText") =>
        new() { Text=text,FontSize=size,Foreground=Ink(ink),TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center };
    private static string String(JsonNode? n)=>n is JsonValue v && v.TryGetValue<string>(out var s)?s:n?.ToString()??"";
    private static string RuleId(JsonObject r)=>String(r["id"]);
    private JsonObject? Selected()=>_draft.Rules.FirstOrDefault(r=>RuleId(r)==_selected);

    private Button ActionButton(string text,Action action)
    {
        var b=DialogLayout.ActionButton(text);
        b.Click+=(_,_)=>Run(action); return b;
    }
    private void Run(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or ArgumentException or InvalidOperationException or NotSupportedException or FormatException or OverflowException)
        {
            // The core validation names the failing rule. Navigate to it
            // without discarding the entered values.
            var bad=_draft.Rules.FirstOrDefault(r=>ex.Message.StartsWith(RuleId(r)+" ",StringComparison.Ordinal)||
                ex.Message.StartsWith(RuleId(r)+":",StringComparison.Ordinal));
            if(bad is not null && _selected!=RuleId(bad))
            { OpenRule(RuleId(bad)); }
            Notice(bad is null?ex.Message:String(bad["title"])+": "+ex.Message,true);
        }
    }
    private void Notice(string text,bool error=false) { _message.Text=text; _message.Foreground=Ink(error?"Warning":"PopupMuted"); }
    private bool Confirm(string message)=>MessageBox.Show(this,message,Title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    private void Changed()
    {
        if(_editing && Selected() is {} current)
        {
            bool empty=current["when"]?["all"] is JsonArray {Count:0};
            _searchButton.IsEnabled=_tradeButton.IsEnabled=!empty;
            if(!empty || _statEditor?.Groups.Count>1)_undoClear=null;
            _clear.Content=_undoClear==null?"Clear":"Undo clear";
            _clear.ToolTip=_undoClear==null?"Clear item filters, stat groups and the import field":"Restore the previous search";
            if(_originalWhen!=current["when"]?.ToJsonString())_automatic.Add(RuleId(current));
            if(_automatic.Contains(RuleId(current)))
                current["title"]=RuleText.Name(current,_catalog);
            _heading.Text=String(current["title"]);
            DrawCopy(current);
        }
        if(!_editing)_searchButton.IsEnabled=_tradeButton.IsEnabled=true;
        _new.Visibility=!_creating && !_editing && _draft.CanEdit?Visibility.Visible:Visibility.Collapsed;
        var browsing=!_editing && !_creating && Selected()!=null;
        foreach(var action in new[]{_editRule,_priceRule,_duplicate,_share})
            action.Visibility=browsing?Visibility.Visible:Visibility.Collapsed;
        _clear.Visibility=_editing && _step==0?Visibility.Visible:Visibility.Collapsed;
        _next.Visibility=_editing && _step<2?Visibility.Visible:Visibility.Collapsed;
        _next.Content=_step==0?"Price Check →":"Context & Preview →";
        _save.Visibility=(_editing?_step==2:_draft.IsDirty||_resetRequested)?Visibility.Visible:Visibility.Collapsed;
        _summary.Visibility=Visibility.Collapsed;
        UpdateActivity();
        _allRules.IsEnabled=_draft.CanEdit&&_draft.RuleCount>0;
        _allRules.IsChecked=_draft.AllEnabled;
        foreach(var summary in _conditionSummaries) summary.Text.Text=CommunityRuleEditorDraft.DescribeCondition(summary.Node,_catalog);
        var mode=_resetRequested?"Default draft":_draft.IsDirty?"Personal draft":_loadedPersonal?"Personal config":"Default rule set";
        _summary.Text=$"{mode} · PoE {_draft.GameVersion} · {_draft.EnabledCount} / {_draft.RuleCount} enabled · {_draft.Rules.Select(r=>String(r["category"])).Distinct().Count()} categories"+(_draft.IsDirty?" · Unsaved changes":"");
        var error=_draft.EditorError();
        _share.IsEnabled=error==null;
        _save.ToolTip=error;
        ToolTipService.SetShowOnDisabled(_save,true);
        _save.IsEnabled=error==null && (_draft.IsDirty||_resetRequested);
        if(error!=null){Notice(_editing&&_step<2&&error.EndsWith("Add an explanation.")?"":error,true);return;}
        if(_draft.IsDirty||_resetRequested) Notice("");
        else Notice(_loadWarning??"",_loadWarning is not null);
    }


}
