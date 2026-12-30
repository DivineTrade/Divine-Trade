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
    private void PaintMode()
    {
        if (_pseudoModeButton is null || _baseModeButton is null) return;
        foreach (var (button, active) in new[]{(_pseudoModeButton,!_baseMode),(_baseModeButton,_baseMode)})
        {
            button.Background = Ink(active?"HeaderSurface":"Panel");
            button.BorderBrush = active?Ink("Gold"):Brushes.Transparent;
            button.FontWeight = active?FontWeights.SemiBold:FontWeights.Normal;
            System.Windows.Automation.AutomationProperties.SetItemStatus(button,active?"Selected":"Not selected");
        }
    }
    private void SwitchMode(bool baseMode)
    {
        if (_baseMode == baseMode || (baseMode && !_presets.CanCompareBase)) return;
        CancelPendingAutoSearch();
        _baseMode=baseMode;
        _advanced = _baseMode ? _baseAdvanced : _modsAdvanced;
        if (_baseMode && _baseSite is null) BuildBase();
        if (_advanced) ActiveSite?.ShowAll();
        
        PaintMode();
        BaseModeChanged?.Invoke(_baseMode);
        ShowActivePage();
        Invalidate(); // no stale result or automatic search from the previous draft
    }
    private void BuildBase()
    {
        if (_presets.Base is not {} preset) return;
        _buildingBase=true;
        try
        {
            _basis.Reset(); _baseSite=null;
            _baseListing=_defaults().Listing;
            _baseCorruption=preset.Corruption;
            _baseRarity=new ComboBox { ItemsSource=preset.Rarities, SelectedItem=preset.Rarity,
                Style=(Style)Application.Current.FindResource("CompactCombo"), MinWidth=95 };
            var corruption=_basis.Corruption(_baseCorruption,v=>{_baseCorruption=v;Invalidate();});
            _basis.Availability(_baseListing,v=>{_baseListing=v;Invalidate();});
            _baseSite=new SiteFilterEditor(_item,preset.Properties,100,Invalidate,baseComparison:true);
            FrameworkElement? note=null;
            if (preset.UnrevealedCount is int count)
            {
                note = new TextBlock { Text = $"Unrevealed Modifiers ≥ {count}",
                    Foreground = Ink("Gold"), Margin = new Thickness(InspectorRowLayout.LabelStart, 4, 0, 4),
                    ToolTip = "Automatically included in the base search using the official pseudo modifier-count ID." };
            }
            RowEditor? baseLevel=null;
            foreach(var prepared in preset.Rows)
            {
                var row=prepared.Initial.Row;
                var editor=new RowEditor(prepared,_catalog,Invalidate,null,row.Field==TradeField.ExactStat?HighlightsFor(row):[],null,_item,_dps,null);
                _baseEditors.Add(editor);
                editor.ApplyDefault(prepared);
                if(row.Field==TradeField.ItemLevel) baseLevel=editor;
            }

            void ApplyRarity()
            {
                bool rolled = _baseRarity.SelectedItem as string != "normal";
                // Avoid impossible normal-item searches without leaving a
                // visibly checked constraint out of the generated query.
                foreach (var editor in _baseEditors.Where(e=>BaseItemSearch.RequiresRolledRarity(e.Row,e.Group,_item)))
                {
                    if (!rolled) editor.Selected.IsChecked=false;
                    editor.Selected.IsEnabled=rolled;
                }
            }
            ApplyRarity();
            _baseRarity.SelectionChanged+=(_,_)=>{
                _batchingFilters=true;
                try { ApplyRarity(); }
                finally { _batchingFilters=false; }
                Invalidate();
            };
            _basis.Compose(_item,_baseSite,_baseRarity,corruption,baseLevel?.View,note);
        }
        finally { _buildingBase=false; }
    }
    private void Rebuild()
    {
        _mods.Reset();
        _mods.ShowRuleIdentity=_kind==InspectionKind.Equipment && _highlights.Matches.Any(m=>
            m.Fractured.HasValue || m.RequiredRarity!=null || m.RequiresUncorrupted || m.MinimumItemLevel.HasValue || m.MaximumItemLevel.HasValue);
        _itemCorruption=_mods.Corruption(_preferences.Corruption,v=>{_preferences=_preferences with {Corruption=v};Invalidate();});
        _mods.Availability(_preferences.Listing,v=>{_preferences=_preferences with {Listing=v};Invalidate();});
        var rows = _presets.Mods.Rows;
        _site = new SiteFilterEditor(_item,_presets.Mods.Properties,Percent,Invalidate);
        foreach (var prepared in rows)
        {
            var row=prepared.Initial.Row;
            var pseudo = _pseudo?.Rows.FirstOrDefault(p => "pseudo:" + p.Id == row.Key);
            var editor = new RowEditor(prepared,_catalog,Invalidate,pseudo,HighlightsFor(row),
                row.Field == TradeField.ExactStat && prepared.Group!=null && row.SourceKeys.Count <= 1 ? () => CopyHighlightRule(row.Key) : null, _item, _dps, _quality);
            _editors.Add(editor);
            _mods.PlaceProperty(editor);
        }
        if (_kind != InspectionKind.Unique && !InspectionLayout.IdentityOnly(_kind) && _dps.Total is decimal total && total > 0 && _dps.Warnings.Count == 0 &&
            !rows.Any(r => r.Initial.Row.Field == TradeField.TotalDps))
        {
            var display = new TextBlock { Text = "Total DPS · " + total.ToString("0.##", CultureInfo.InvariantCulture),
                FontSize = 12, Margin = new Thickness(InspectorRowLayout.LabelStart, 3, 6, 3), TextWrapping = TextWrapping.Wrap, Foreground = Ink("Text") };
            string baseLabel = display.Text;
            string detail = AppendDpsBreakdown(display, _dps);
            display.ToolTip = baseLabel + detail + "\nInformational only: a chaos-inclusive total DPS trade filter has not been verified.";
            _mods.Rows.Children.Insert(0, new Border { Child = display });
        }
        _mods.Compose(_item,_site,_editors.FirstOrDefault(e=>e.Row.Field==TradeField.Rarity)?.View,
            _itemCorruption,_editors.FirstOrDefault(e=>e.Row.Field==TradeField.ItemLevel)?.View);
        Invalidate();
    }
    private IReadOnlyList<HighlightMatch> HighlightsFor(TradeFilterRow row) =>
        row.SourceKeys.Append(row.Key).Distinct().SelectMany(key=>_highlights.ForRow(key)).Distinct().ToArray();

    private void MountTabletPresets(Panel toolbar,IReadOnlyList<TabletFilterPreset> presets)
    {
        // The Core owns the initial variants. Each mounted option then keeps
        // its own edited snapshot until the next inspection.
        var drafts=presets.ToArray();
        var picker=new ComboBox {Style=(Style)Application.Current.FindResource("CompactCombo"),Width=230,
            HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,2,0,4)};
        System.Windows.Automation.AutomationProperties.SetName(picker,"Tablet comparison");
        var group=new CheckBox { Margin=new Thickness(4),Visibility=Visibility.Collapsed };
        _tabletCount=group;
        group.Click+=(_,_)=>Invalidate();
        int active=-1;
        void Select(int index)
        {
            if(index==active)return;
            if(active>=0) drafts[active]=drafts[active] with
            {
                Choices=_editors.Select(e=>e.Choice()).ToArray(),
                CountEnabled=group.IsChecked==true,
                Corruption=_preferences.Corruption
            };
            active=index;
            var draft=drafts[index];
            _focus=draft.Match;
            group.IsChecked=draft.CountEnabled;
            group.Visibility=_focus?.Comparison==null?Visibility.Collapsed:Visibility.Visible;
            if(_focus?.Comparison is {} comparison)
            {
                group.Content=$"At least {comparison.Minimum} of {comparison.Options.Length} modifiers";
                group.ToolTip=string.Join(Environment.NewLine,comparison.Options.Select(id=>TradeStatCatalog.DisplayTextForId(_catalog,id)));
            }
            bool previous=_batchingFilters;
            _batchingFilters=true;
            try
            {
                foreach(var (editor,choice) in _editors.Zip(draft.Choices))
                    if(editor.Choice()!=choice)editor.Apply(choice);
                if(_itemCorruption!=null)_itemCorruption.SelectedIndex=FilterPage.CorruptionIndex(draft.Corruption);
            }
            finally { _batchingFilters=previous; }
            Invalidate();
        }
        foreach(var draft in presets)
        {
            var hit=draft.Match;
            string label=hit?.Label.Split(" · ",2).Last()??"This tablet · current rolls";
            picker.Items.Add(new ComboBoxItem {Content=new TextBlock {Text=label,MaxWidth=200,
                TextTrimming=TextTrimming.CharacterEllipsis},ToolTip=hit==null?"Compare using the item's actual rolls":hit.Label+"\n"+hit.Reason});
        }
        picker.SelectedIndex=0;
        picker.SelectionChanged+=(_,_)=>{if(picker.SelectedIndex>=0)Select(picker.SelectedIndex);};
        if(presets.Count>1)toolbar.Children.Add(picker);
        toolbar.Children.Add(group);
        Select(0);
    }
}
