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

internal sealed partial class TradeFilterPanel : UserControl
{
    internal TradeDraft Draft() => _baseMode
        ? new TradeDraft(_preferences.League,_baseListing,_baseCorruption,
            BaseItemSearch.Choices(_item,_baseRarity?.SelectedItem as string ?? BaseItemSearch.DefaultRarity(_item),_baseEditors.Select(e=>e.Choice())))
            { TemplateKeys=_baseSite?.Keys??new Dictionary<string,string>(), Extra=_baseSite?.Values??Array.Empty<SiteValue>() }
        : new(_preferences.League, _preferences.Listing, _preferences.Corruption, _editors.Select(e => e.Choice()).ToArray())
        { CountGroup=_tabletCount?.IsChecked==true?_focus?.Comparison?.Resolve(_catalog):null,
          TemplateKeys=_site?.Keys??new Dictionary<string,string>(), Extra=_site?.Values??Array.Empty<SiteValue>() };
    private bool InvalidStatSelection(RowEditor editor)
    {
        var choice=editor.Choice();
        return TradeFilters.NeedsTradeId(choice) || (_baseMode && choice.Selected &&
            choice.Row.Field==TradeField.ExactStat && !BaseItemSearch.HasExactSource(choice,editor.Group,_item));
    }

    private void UncheckMissing()
    {
        foreach (var editor in ActivePage.Stats.Where(InvalidStatSelection).ToArray())
            editor.Selected.IsChecked = false;
        Invalidate();
    }

    // Called only for a newly captured/pasted item after the window is visible.
    // Merely opening the previous inspector or changing the draft never arms it.
    public void ScheduleInspectionAutoSearch()
    {
        if (IsVisible) LoadReference(false);
        if(!IsVisible || InspectionLayout.IdentityOnly(_kind))return;
        if(_baseMode && !(BaseItemSearch.IsUnrevealedUnique(_item) && _highlights.Matches.Any(m=>m.CompareUnrevealed)))return;
        if (EndgamePricing.IsWaystone(_item) && EndgamePricing.WaystoneTier(_item) is null) return;
        if (EndgamePricing.IsTablet(_item) && EndgamePricing.ExactBase(_item) is null) return;
        bool scheduled=CommunitySearchSelection.HasMatch(_highlights)
            ? _communitySearch.TrySchedule(_highlights,Draft(),_preferences.AutoSearchCommunity)
            : _kind == InspectionKind.Endgame
                ? _endgameSearch.TrySchedule(_item,Draft(),_preferences.AutoSearchEndgame)
                : _uniqueSearch.TrySchedule(_item,_preferences.AutoSearchUniques,Draft());
        if(scheduled) _uniqueDelay.Start();
    }
    private void RunInspectionAutoSearch()
    {
        _uniqueDelay.Stop();
        StartLiveSearch(automatic: true);
    }
    private void LiveSearch()
    {
        CancelPendingAutoSearch();
        StartLiveSearch(automatic: false);
    }
    private void StartLiveSearch(bool automatic)
    {
        if (!automatic && _pricing.IsBusy) return;
        try
        {
            var draft = Draft();
            if (automatic)
            {
                bool canRun=IsVisible && !_pricing.IsBusy;
                bool allowed=CommunitySearchSelection.HasMatch(_highlights)
                    ? _communitySearch.TryConsume(draft,canRun && _defaults().AutoSearchCommunity)
                    : _kind == InspectionKind.Endgame
                        ? _endgameSearch.TryConsume(draft,canRun && _defaults().AutoSearchEndgame)
                        : _uniqueSearch.TryConsume(_item,draft,canRun && _defaults().AutoSearchUniques);
                if(!allowed) return;
            }
            var link = TradeFilters.Build(draft);
            if (link.Warnings.Count != 0 && (automatic || _reviewedWarningJson != link.Json))
            {
                _message.Visibility = Visibility.Visible;
                _message.Foreground = Ink("Warning"); _message.Text = string.Join("\n",link.Warnings) + "\nClick Search again to continue.";
                _reviewedWarningJson = link.Json; return;
            }
            _message.Visibility = Visibility.Collapsed;
            if (_advanced) LiveSearchStarting?.Invoke();
            _pricing.Start(draft,automatic?null:()=>{_searches.Complete(draft.League,link.Json);UpdateSuggestion();});
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException)
        { CancelPendingAutoSearch(); _message.Visibility = Visibility.Visible; _message.Foreground = Ink("Warning"); _message.Text = ex.Message; }
    }

    private void Search()
    {
        CancelPendingAutoSearch();
        long now = Environment.TickCount64;
        if (_lastSearch is long last && now - last <= System.Windows.Forms.SystemInformation.DoubleClickTime) return;
        _lastSearch = now;
        if (!_pricing.TryOpenResults()) OpenTrade();
    }

    private void OpenTrade()
    {
        try
        {
            var draft=Draft();
            var link=TradeFilters.Build(draft);
            if(link.Warnings.Count!=0 && _reviewedWarningJson!=link.Json)
            {
                _reviewedWarningJson=link.Json;
                _message.Visibility=Visibility.Visible; _message.Foreground=Ink("Warning");
                _message.Text=string.Join("\n",link.Warnings)+"\nClick Trade again to continue.";
                return;
            }
            if(!BrowserLinks.Open(new ExternalLink(LinkKind.Trade,link.Url)))return;
            _searches.Complete(draft.League,link.Json); UpdateSuggestion();
            _opened();
        }
        catch(Exception ex) when(ex is InvalidDataException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { _message.Visibility=Visibility.Visible; _message.Foreground=Ink("Warning"); _message.Text=ex.Message; }
    }

    private void UpdateSuggestion()
    {
        if(_createRule==null || _mute==null || !IsLoaded)return;
        bool suggest=false;
        try
        {
            var draft=Draft();
            suggest=History.Suggest(draft.League,TradePricingClient.CanonicalQuery(TradeFilters.Build(draft).Json));
        }
        catch(Exception ex) when(ex is InvalidDataException or ArgumentException or InvalidOperationException) {}
        _createRule.Background=suggest?Ink("Gold"):Brushes.Transparent;
        _ruleCaption.Foreground=_createRule.Foreground=suggest?Brushes.Black:Ink("Muted");
        _createRule.ToolTip=History.Warning??"Create a disabled Community rule from the selected filters.";
        _mute.Visibility=suggest?Visibility.Visible:Visibility.Collapsed;
    }

    private void RefreshComparison()
    {
        if(InspectionLayout.IdentityOnly(_kind)) return;
        try
        {
            var draft=Draft();
            var parts=ComparisonSummary.Parts(draft);
            _comparisonHint=string.Join("\n",parts);
        }
        catch(InvalidDataException) { _comparisonHint=""; }
    }
}
