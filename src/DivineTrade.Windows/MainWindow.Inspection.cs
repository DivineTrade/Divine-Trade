// SPDX-License-Identifier: GPL-3.0-only
using System.Linq;
using System.Diagnostics;
using System.ComponentModel;
using System;
using System.IO;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Collections.Generic;
using System.Windows.Interop;
using System.Windows.Threading;
using DivineTrade.Core;
namespace DivineTrade.Windows;

public partial class MainWindow : Window
{
    internal bool TryInspect(string? text, string source)
    {
        _highlightBurst.Stop(); _highlightAudio.CancelPending();
        if (_parser is null || _calculator is null || !_parser.TryParse(text, out var item) || item is null) return false;
        TimingStatus.Text = "";
        CancelPendingAutoSearch();
        PriceCaptionHost.Content = null;
        TradePanelHost.Content = ItemFilterHost.Content = TradeToolbarHost.Content =
            TradeFooterHost.Content = PricingResultsHost.Content = null;
        AdvancedSearch.IsChecked = false;
        _tradeItem = item;
        _analysis=_gameCatalogs.Analyze(item,_tradeMappings);
        _tradeDps=_analysis.Dps;
        long rulesStart = Stopwatch.GetTimestamp();
        var highlightLoad = _highlightStore.Load();
        _highlights = highlightLoad.Rules.Evaluate(_analysis,_priceSettings.League);
        var rulesMs = Stopwatch.GetElapsedTime(rulesStart).TotalMilliseconds;
        if(source=="PoE 2") _ruleActivity.Observe(item.RawText,_highlights.Matches.Select(m=>m.Id));
        ShowHighlightSummary(highlightLoad.Warning);

        CompactCategory.ToolTip = item.Name + " · " + item.BaseType + "\n" + _catalogStatus;
        InspectorLeague.Text = _priceSettings.League;
        CompactStates.Foreground = ItemPresentation.Ink(item.States.Contains("Corrupted", StringComparer.OrdinalIgnoreCase) ? "Corrupted" : "Muted");
        CompactStates.ToolTip = "Inspected item state. Search corruption is configured under All mods.";
        CompactStates.Visibility = CompactStates.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        CompactDpsWarning.Visibility = _tradeDps.Warnings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        CompactDpsWarning.ToolTip = string.Join("\n", _tradeDps.Warnings);
        Status.Text = source;
        long panelStart = Stopwatch.GetTimestamp();
        ShowTrade();
        _inspectionBreakdown = $" | rules {rulesMs:0.0} ms | filters {Stopwatch.GetElapsedTime(panelStart).TotalMilliseconds:0.0} ms";
        return true;
    }
    private void UpdateHeader(ParsedItem item,InspectionPageLayout layout)
    {
        var (name,suffix,caption)=layout.Header(item);
        CompactCategory.Foreground=ItemPresentation.Ink(layout.TitleBrush);
        // A single unstyled name needs no inline formatting.
        CompactCategory.Text=name;
        if(suffix.Length>0)
            CompactCategory.Inlines.Add(new System.Windows.Documents.Run(suffix){
                Foreground=ItemPresentation.Ink("Muted"),FontWeight=FontWeights.Normal});
        CompactStates.Text=caption;
        CompactStates.Visibility=caption.Length==0?Visibility.Collapsed:Visibility.Visible;
    }

    private void PasteClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!TryInspect(Clipboard.ContainsText() ? Clipboard.GetText() : null, "Manual clipboard paste"))
                ReportFailure("Clipboard does not contain a supported English PoE item.");
            else if (IsVisible)
            {
                PlayHighlightFeedback();
                if (TradePanelHost.Content is TradeFilterPanel panel) panel.ScheduleInspectionAutoSearch();
            }
        }
        catch (ExternalException) { ReportFailure("Clipboard busy. Try again."); }
    }
    private bool _resizeQueued;
    private void QueueInspectorResize()
    {
        if(_resizeQueued || !IsVisible || _exiting)return;
        _resizeQueued=true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
            try
            {
                if(!IsVisible || _exiting)return;
                InspectorViewport.Fit(this);
                UpdateLayout();
                NativeMethods.ClampInspectorToWorkArea(this);
            }
            finally { _resizeQueued=false; }
        }));
    }
    private void ResetScrollAndClamp()
    {
        InspectorScroll.ScrollToTop();
        InspectorRoot.InvalidateMeasure();
        QueueInspectorResize();
    }
    private void ShowTrade()
    {
        if (_tradeItem is not { } item || _tradeDps is not { } dps) return;
        if (TradePanelHost.Content is null)
        {
            var panel = new TradeFilterPanel(_analysis!, _gameCatalogs.TradeStatus,
                () => _priceSettings, (label, hint) => { AdvancedSearch.Content = label; AdvancedSearch.ToolTip = hint + "\nToggle compact / all mods."; }, DismissInspector, _pricing, _highlights, _calculator?.EstimateAtTwentyQuality(item, dps), _economy);
            panel.LiveSearchStarting += () =>
            {
                if (TradePanelHost.Content != panel) return;
                AdvancedSearch.IsChecked = false;
                ApplySearchLayout();
            };
            panel.CreateRule+=OpenRuleEditor;
            panel.BaseModeChanged+=_=>{
                UpdateHeader(item,panel.ActiveLayout);
                AdvancedSearch.IsChecked=panel.Advanced;
                ApplySearchLayout();
                ResetScrollAndClamp();
            };
            UpdateHeader(item,panel.ActiveLayout);
            PriceCaptionHost.Content = panel.PriceCaption;
            TradePanelHost.Content = panel;
            ItemFilterHost.Content = panel.PropertyFilters;
            TradeToolbarHost.Content = panel.Toolbar;
            TradeFooterHost.Content = panel.Footer;
            PricingResultsHost.Content = panel.PricingResults;
            // The viewport measures the compact content directly. No forced
            // expansion is required to make the modifier rows visible.
            AdvancedSearch.IsChecked = panel.Advanced;
        }
        TradePanelHost.Visibility = TradeToolbarHost.Visibility = TradeFooterHost.Visibility =
            PricingResultsHost.Visibility = AdvancedSearch.Visibility = Visibility.Visible;
        ItemFilterSummary.Visibility = Visibility.Collapsed;
        // Normal inspections need no permanent diagnostic footer. Errors
        // still reveal it via ReportFailure / ActivationDenied.
        DiagnosticFooter.Visibility = Visibility.Collapsed;
        UpdateInspectorDiagnosticsTooltip();
        ApplySearchLayout();
        ResetScrollAndClamp();
    }
    private void UpdateInspectorDiagnosticsTooltip()
    {
        InspectorLeague.ToolTip = _priceSettings.League + "\n" + ShortcutHint.Text +
            (_settings.ShowTimings && TimingStatus.Text.Length > 0 ? "\n" + TimingStatus.ToolTip : "");
    }
    private void ApplySearchLayout()
    {
        bool advanced = AdvancedSearch.IsChecked == true;
        ItemFilterHost.Visibility = advanced ? Visibility.Visible : Visibility.Collapsed;
        if (TradePanelHost.Content is TradeFilterPanel panel) panel.SetAdvanced(advanced);
        QueueInspectorResize();
    }
    private void AdvancedSearchClick(object sender, RoutedEventArgs e) => ApplySearchLayout();
    private void ItemFiltersClick(object sender, RoutedEventArgs e)
    {
        AdvancedSearch.IsChecked = true;
        ApplySearchLayout();
    }
}
