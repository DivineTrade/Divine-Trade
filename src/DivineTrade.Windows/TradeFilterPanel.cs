// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Animation;
using DivineTrade.Core;

namespace DivineTrade.Windows;

// A fresh draft for each item. No editing of the parsed item, no automatic browser launch.
internal sealed partial class TradeFilterPanel : UserControl
{
    private SiteFilterEditor? _site;
    private readonly Button _uncheck;
    private long? _lastSearch;
    private readonly ParsedItem _item;
    private readonly FilterPage _mods;
    private readonly FilterPage _basis;
    private SiteFilterEditor? ActiveSite=>_baseMode?_baseSite:_site;
    private FilterPage ActivePage=>_baseMode?_basis:_mods;
    internal InspectionPageLayout ActiveLayout=>ActivePage.Layout;
    private InspectionKind _kind=>_mods.Layout.Kind;
    private readonly DpsResult _dps;
    private readonly QualityDpsEstimate? _quality;
    private readonly PseudoResult? _pseudo;
    private readonly TradeStatCatalog? _catalog;
    private readonly HighlightEvaluation _highlights;
    private readonly TextBlock _catalogStatus = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11, Visibility = Visibility.Collapsed };
    private string _comparisonHint="";
    private HighlightMatch? _focus;
    private CheckBox? _tabletCount;
    private readonly EconomyTarget? _marketTarget;
    internal FrameworkElement? PriceCaption => _marketTarget is {Exchange:false}?_referenceHost:null;
    private ComboBox? _itemCorruption;
    private readonly StackPanel _propertyHost = new();
    private List<RowEditor> _baseEditors=>_basis.Editors;
    private SiteFilterEditor? _baseSite;
    private Button? _pseudoModeButton, _baseModeButton;
    private ComboBox? _baseRarity;
    private bool _baseMode;
    private bool _buildingBase;
    private bool _batchingFilters;
    private string _baseCorruption = "false", _baseListing = "securable";
    public UIElement PropertyFilters => _propertyHost;
    private readonly TradePricingPanel _pricing;
    private readonly PoeNinjaReferenceClient? _economy;
    private readonly StackPanel _marketDetails = new();
    private readonly TextBlock _reference = new() { TextWrapping=TextWrapping.Wrap, FontSize=12, Visibility=Visibility.Collapsed };
    private System.Threading.CancellationTokenSource? _referenceRequest;
    private bool _referenceLoaded;
    private Border? _referenceHost;
    private readonly UniqueInspectionSearch _uniqueSearch = new();
    private readonly CommunityInspectionSearch _communitySearch = new();
    private readonly EndgameInspectionSearch _endgameSearch = new();
    private readonly DispatcherTimer _uniqueDelay = new(DispatcherPriority.Background) { Interval = UniqueInspectionSearch.Delay };
    public UIElement PricingResults => _pricing;
    public UIElement Toolbar { get; }
    public UIElement Footer { get; }
    private bool _advanced;
    // Each draft remembers its own presentation; a fresh inspection starts compact.
    private bool _modsAdvanced, _baseAdvanced;
    internal bool Advanced => _advanced;
    private readonly Action<string, string> _itemSummary;
    private readonly Func<PriceCheckSettings> _defaults;
    private PriceCheckSettings _preferences;
    private string? _reviewedWarningJson;
    private readonly Action _opened;
    private readonly TextBlock _message = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11, Visibility = Visibility.Collapsed };
    private List<RowEditor> _editors=>_mods.Editors;
    internal static readonly SearchHistory History=new(Path.Combine(InspectorSettings.DirectoryPath,"search-history.json"));
    public event Action? LiveSearchStarting;
    public event Action<SearchRuleSeed>? CreateRule;
    private readonly InspectionSearches _searches=new(History);
    private readonly TextBlock _ruleCaption=new(){Text="Import search to rules"};
    private readonly Button _createRule,_mute;
    public event Action<bool>? BaseModeChanged;
    public bool BaseMode=>_baseMode;
    private readonly InspectionPresets _presets;
    private static readonly Lazy<SmartFilterLayers> Profiles = new(() =>
        new SmartProfileStore(Path.Combine(AppContext.BaseDirectory,"data","smart-filter-defaults.json"),
            InspectorSettings.DirectoryPath).Load());
    private int Percent => _preferences.ManualMinimumPercent;

    private readonly ItemAnalysis _analysis;
    public TradeFilterPanel(ItemAnalysis analysis, string catalogDiagnostic, Func<PriceCheckSettings> defaults, Action<string, string> itemSummary, Action opened, TradePricingClient pricing, HighlightEvaluation? highlights = null, QualityDpsEstimate? quality = null, PoeNinjaReferenceClient? economy = null)
    {
        _analysis=analysis;
        var item=analysis.Item;
        var dps=analysis.Dps;
        var pseudo=analysis.Pseudo;
        var catalog=analysis.Catalog;
        var layout=InspectionPageLayout.For(item);
        _mods=new FilterPage(layout);
        _basis=new FilterPage(layout.AsBase());
        _marketTarget=EconomyTargets.For(item);
        _economy = economy;
        _pricing = new TradePricingPanel(pricing, opened, layout);
        _uniqueDelay.Tick += (_, _) => RunInspectionAutoSearch();
        Unloaded += (_, _) => { CancelPendingAutoSearch(); CancelReference(); };
        IsVisibleChanged += (_, _) => { if (!IsVisible) { CancelPendingAutoSearch(); CancelReference(); } };
        _item = item; _dps = dps; _quality = quality; _pseudo = pseudo; _catalog = catalog; _opened = opened;
        _highlights = highlights ?? HighlightEvaluation.Empty;
        _defaults = defaults;
        var settings = defaults() with { Mode = SmartSearchMode.Category };
        _presets = new InspectionPresets(analysis,Profiles.Value,settings.ManualMinimumPercent,settings.Corruption,_highlights,quality);
        _preferences = settings with {Corruption=_presets.Mods.Corruption}; _itemSummary = itemSummary;
        // MainWindow owns the sole page scroll surface and the sticky
        // toolbar/footer hosts. These are all parts of this same draft.
        var toolbar = new StackPanel();
        Toolbar = toolbar;
        toolbar.Children.Add(_mods.Anointments);
        toolbar.Children.Add(_basis.Anointments);
        toolbar.Children.Add(_catalogStatus);
        if(_economy!=null && _marketTarget!=null)MountReference(toolbar);
        if (layout.HasModeSwitch)
        {
            var modes = new StackPanel { Orientation=Orientation.Horizontal, Margin=new Thickness(0,0,0,5) };
            _pseudoModeButton = Button("Mods / Pseudo", () => SwitchMode(false), "Compare selected properties and modifiers.");
            _baseModeButton = Button("Base item", () => SwitchMode(true), "Compare the exact item base and selected original modifiers, independently of Mods / Pseudo.");
            _baseModeButton.IsEnabled = _presets.CanCompareBase;
            if (!_baseModeButton.IsEnabled) _baseModeButton.ToolTip = "Exact base is not recognized. Copy the advanced item description.";
            modes.Children.Add(_pseudoModeButton); modes.Children.Add(_baseModeButton); toolbar.Children.Add(modes);
            toolbar.Children.Add(InspectorRowLayout.Divider());
            PaintMode();
        }
        _catalogStatus.Foreground = Ink("Warning");
        if (_catalog is null && !InspectionLayout.IdentityOnly(_kind))
        {
            _catalogStatus.Text = catalogDiagnostic;
            _catalogStatus.ToolTip = catalogDiagnostic;
            _catalogStatus.Visibility = Visibility.Visible;
        }
        if(Profiles.Value.Warning.Length!=0)
        {
            _catalogStatus.Text += (_catalogStatus.Text.Length>0?"\n":"")+"Check smart filter profile";
            _catalogStatus.ToolTip = Profiles.Value.Warning;
            _catalogStatus.Visibility = Visibility.Visible;
        }
        var body = new StackPanel();
        Content = body;
        foreach(var page in new[]{_mods,_basis})
        {
            body.Children.Add(page.Rows);
            _propertyHost.Children.Add(page.Details);
        }
        ShowActivePage();
        var footer = new StackPanel(); Footer = footer;
        footer.Children.Add(InspectorRowLayout.Divider());
        footer.Children.Add(_message);
        _uncheck = Button("", UncheckMissing, null);
        _uncheck.Visibility = Visibility.Collapsed;
        _uncheck.HorizontalAlignment = HorizontalAlignment.Left;
        footer.Children.Add(_uncheck);
        var bottom = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 2, 0, 0) }; footer.Children.Add(bottom);
        var trade = Button("Trade ↗", Search, "Open selected filters in the trade site (browser fallback).");
        DockPanel.SetDock(trade, Dock.Right); bottom.Children.Add(trade);
        var live = Button("Search", LiveSearch, "Send selected filters to Trade as a guest. Experimental Trade web API. Uniques, endgame items and Community rule hits may search once after inspection; filter changes require a click.");
        var searchCaption = new TextBlock { Text = "Search", Foreground = Ink("Surface"), TextWrapping = TextWrapping.NoWrap, FontWeight = FontWeights.SemiBold };
        live.Content = searchCaption;
        _pricing.CountdownChanged += seconds =>
        {
            searchCaption.Text = seconds > 0 ? $"Search ({seconds}s)" : "Search";
            live.IsEnabled = seconds == 0;
        };
        live.Background = Ink("Gold"); live.Foreground = Ink("Surface"); live.FontWeight = FontWeights.SemiBold;
        DockPanel.SetDock(live, Dock.Right); bottom.Children.Add(live);
        History.Configure(_defaults().SaveSearchHistory);
        _createRule=Button("Import search to rules",()=>{
            CancelPendingAutoSearch();
            try { CreateRule?.Invoke(new(_item,Draft()) { BaseComparison=_baseMode }); }
            catch(Exception ex) when(ex is InvalidDataException or ArgumentException or InvalidOperationException)
            { _message.Visibility=Visibility.Visible; _message.Foreground=Ink("Warning"); _message.Text=ex.Message; }
        },"Import this search into the rule editor");
        _createRule.Content=_ruleCaption;
        _mute=Button("×",()=>{
            var draft=Draft();
            History.Record(draft.League,TradePricingClient.CanonicalQuery(TradeFilters.Build(draft).Json),true);
            UpdateSuggestion();
        },"Stop suggesting a rule for this search");
        _mute.Visibility=Visibility.Collapsed;
        bottom.Children.Add(_createRule);bottom.Children.Add(_mute);
        Loaded+=(_,_)=>UpdateSuggestion();
        // Setting each checkbox/bound fires change events. Recalculate once for the complete draft.
        _batchingFilters = true;
        Rebuild();
        foreach(var (editor,preset) in _editors.Zip(_presets.Mods.Rows))
            editor.ApplyDefault(preset);
        if(_presets.Tablets.Count>0) MountTabletPresets(toolbar,_presets.Tablets);
        SwitchMode(_presets.StartsInBaseMode);
        _batchingFilters = false;
        Invalidate();
    }
    private void ShowActivePage()
    {
        _mods.SetActive(!_baseMode);
        _basis.SetActive(_baseMode);
    }
    public void SetAdvanced(bool advanced)
    {
        if (_advanced == advanced) return;
        _advanced = advanced;
        if (_baseMode) _baseAdvanced = advanced;
        else _modsAdvanced = advanced;
        ShowActivePage();
        if (_advanced) ActiveSite?.ShowAll();
        // Keep the existing RowEditor and SiteFilterEditor instances, including
        // custom bounds, the selected filters.
        RefreshVisibility();
    }
    internal void AnimateMatch(HighlightBurstLayer layer,HighlightMatch hit)
    {
        var targets=new List<Point>();
        double? fraction=null;
        foreach(var editor in ActivePage.Stats)
        {
            if(!hit.RowKeys.Contains(editor.Row.Key) && !editor.Row.SourceKeys.Any(hit.RowKeys.Contains)) continue;
            if(InspectionLayout.UniqueRoll(_kind,editor.Row,editor.Group) is {} roll)
                fraction??=(double)((roll.Actual-roll.Min)/(roll.Max-roll.Min));
            if(editor.View.IsVisible && editor.View.ActualHeight>0 && editor.Row.Field==TradeField.ExactStat &&
                PresentationSource.FromVisual(editor.View)==PresentationSource.FromVisual(layer))
                targets.Add(editor.View.TranslatePoint(new Point(34,editor.View.ActualHeight/2),layer));
        }
        layer.Start(hit.Category,fraction,targets.ToArray());
    }

    private void CopyHighlightRule(string rowKey)
    {
        var snippet = HighlightRules.CreateSnippet(_item, rowKey, _catalog, _analysis);
        _message.Visibility = Visibility.Visible;
        if (snippet is null)
        {
            _message.Text = "This mod has no single supported value. Edit highlight rules manually.";
            _message.Foreground = Ink("Warning");
            return;
        }
        try
        {
            Clipboard.SetText(snippet);
            _message.Text = "Highlight rule copied. Paste into the rules array in the active JSON pack.";
            _message.Foreground = Ink("Gold");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            _message.Text = "Clipboard busy. Try copying the rule again.";
            _message.Foreground = Ink("Warning");
        }
    }
    private void Invalidate()
    {
        if (_buildingBase || _batchingFilters) return;
        CancelPendingAutoSearch();
        _pricing.Clear(preserveCooldown: true);
        _reviewedWarningJson = null;
        _message.Text = ""; _message.ToolTip = null; _message.Visibility = Visibility.Collapsed;
        RefreshVisibility();
    }
    private static bool IsOriginal(RowEditor e) => e.Row.Field==TradeField.ExactStat && e.Row.Key!="exclude-ammo";
    private void RefreshVisibility()
    {
        UpdateSuggestion();
        RefreshComparison();
        var page=ActivePage;
        var site=ActiveSite;
        if(site==null)return;
        int hidden=page.Render(_item,site,_advanced);
        var blocked=page.Stats.Where(InvalidStatSelection).ToArray();
        _uncheck.Visibility=blocked.Length>0?Visibility.Visible:Visibility.Collapsed;
        _uncheck.Content=$"Deselect {blocked.Length} unmapped filters";
        _uncheck.ToolTip=string.Join("\n",blocked.Select(e=>e.Row.Label))+
            "\nOnly unmapped filters will be cleared. Click Search to run.";
        var label=InspectionPageLayout.ToggleLabel(_advanced,hidden);
        var details=site.Values.Select(v=>TradeOptions.Fields.Concat(TradeOptions.TemplateFields)
            .FirstOrDefault(f=>f.Key==v.Key)?.Label+" · "+v.Option+" "+v.Min+" – "+v.Max);
        var hint=_baseMode?"Exact base comparison":CompactFilterPresentation.ItemFilterSummary(
            _editors.Where(e=>!e.Row.IsStat && e.Selected.IsChecked==true).Select(e=>e.Choice()).ToArray(),_preferences).Hint;
        _itemSummary(label,string.Join("\n",new[]{hint,_comparisonHint}.Concat(details).Where(x=>x.Length>0)));
    }
    private static string AppendDpsBreakdown(TextBlock label, DpsResult dps)
    {
        var parts = CompactFilterPresentation.DpsParts(dps);
        if (parts.Count == 0) return "";
        label.Inlines.Add(new Run(" (") { Foreground = Ink("Muted") });
        for (int i = 0; i < parts.Count; i++)
        {
            if (i > 0) label.Inlines.Add(new Run(" + ") { Foreground = Ink("Muted") });
            // A contribution's number and type stay together when the row wraps.
            label.Inlines.Add(new Run(parts[i].Text.Replace(' ', '\u00a0')) { Foreground = ItemPresentation.Damage(parts[i].Type) });
        }
        label.Inlines.Add(new Run(")") { Foreground = Ink("Muted") });
        label.TextWrapping = TextWrapping.Wrap;
        label.TextTrimming = TextTrimming.None;
        return " (" + string.Join(" + ", parts.Select(p => p.Text)) + ")";
    }
    private static Brush Ink(string key) => (Brush)System.Windows.Application.Current.FindResource(key);
    private static Button Button(string label, Action click, string? tooltip = null)
    {
        var b = new Button { Style = (Style)Application.Current.FindResource("InspectorButton"), Content = label, ToolTip = tooltip, FontSize = 12, Padding = new Thickness(8, 3, 8, 3), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 4, 2) };
        b.Click += (_, _) => click(); return b;
    }
    // Both drafts use the same columns, including when a Community rule adds a maximum.
    private static Grid IdentityFields(FrameworkElement? rarity, ComboBox? corrupted, FrameworkElement? level, ComboBox? fractured)
    {
        var grid = new Grid { Margin=new Thickness(0,1,0,6) };
        void Column(string label, FrameworkElement? field, double width)
        {
            if (field == null) return;
            var index = grid.ColumnDefinitions.Count;
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(width,GridUnitType.Star) });
            var column = new StackPanel { Margin=new Thickness(0,0,10,0) };
            column.Children.Add(new TextBlock { Text=label, FontSize=10, Foreground=Ink("Muted"),
                Margin=new Thickness(0,0,0,2) });
            field.VerticalAlignment = VerticalAlignment.Center;
            column.Children.Add(new Border { MinHeight=24, Child=field });
            Grid.SetColumn(column,index);
            grid.Children.Add(column);
        }
        Column("Rarity",rarity,139);
        Column("Corrupted",corrupted,96);
        Column("Fractured",fractured,94);
        Column("iLvl",level,113);
        return grid;
    }
    private static void AddField(Panel parent, string label, Control control)
    {
        var p = new StackPanel { Margin = new Thickness(0, 0, 6, 2) };
        p.Children.Add(new TextBlock { Text = label, FontSize = 10, Foreground = Ink("Muted") });
        p.Children.Add(control); parent.Children.Add(p);
    }
    private static Border Chip(UIElement child) => new() { Child = child, Background = Ink("HeaderSurface"), CornerRadius = new CornerRadius(2), Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(0, 0, 5, 0) };

}
