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
    // One compact header per actual affix. The children are the original editors,
    // retaining separate stat IDs, selections and numeric bounds in the draft.
    private sealed class RowEditor
    {
        public TradeFilterRow Row { get; private set; }
        private readonly TradeStatCatalog? _tradeCatalog;
        private ElementalDpsScope _element = ElementalDpsScope.Any;
        private decimal? _qualityValue;
        private bool _qualityActive;
        private CheckBox? _qualityToggle;
        public void ApplyDefault(InspectionPresetRow preset)
        {
            if(preset.ProjectQuality && _qualityToggle!=null) _qualityToggle.IsChecked=true;
            if(Choice()!=preset.Choice) Apply(preset.Choice);
        }
        private readonly Dictionary<ElementalDpsScope, (string Min, string Max)> _elementBounds = new();
        public TradeFilterRow CurrentRow => _qualityActive && _qualityValue is decimal target ? Row with {Actual=target} :
            _element == ElementalDpsScope.Any ? Row :
            Row with { Actual = Row.ElementalOptions.Single(o => o.Scope == _element).Dps };
        public IReadOnlyList<HighlightMatch> Highlights { get; }
        public CheckBox Selected { get; } = new() { VerticalAlignment = VerticalAlignment.Center };
        public TextBox Minimum { get; } = Field(60);
        public TextBox Maximum { get; } = Field(60);
        private readonly TextBox _option = Field(124);
        private string _resolvedTradeId = "";
        private string _resolutionStatus = "";
        private string _baseLabelTooltip = "";
        private readonly TextBlock _matchStatus = new() { FontSize = 10, Margin = new Thickness(0, 0, 0, 0) };
        private readonly WrapPanel _statDetail = new() { Margin = new Thickness(InspectorRowLayout.LabelStart, 0, 4, 3) };
        public StackPanel View { get; } = new() { Margin = new Thickness(0, 0, 0, 0) };
        public ModifierGroup? Group { get; }
        private readonly Border _sectionRule = new() { Visibility = Visibility.Collapsed,
            BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 3, 0, 3) };
        private readonly Border _affixRail = new() { BorderThickness = new Thickness(0), Margin = new Thickness(0) };
        private readonly TextBlock _label = new();
        private Border? _rowSurface;
        private readonly TextBlock _tag = new();
        private FrameworkElement? _tagView;
        private readonly bool _tabletRoll;
        public RowEditor(InspectionPresetRow preset, TradeStatCatalog? catalog, Action change, PseudoStatRow? pseudo, IReadOnlyList<HighlightMatch> highlights, Action? copyHighlight, ParsedItem item, DpsResult dps, QualityDpsEstimate? quality)
        {
            var row=preset.Initial.Row;
            var group=preset.Group;
            int percent=preset.Percent;
            Highlights = highlights;
            Row = row; Group = group; _tradeCatalog=catalog;
            _tabletRoll=CommunitySearchSelection.IsTabletAffix(item,row) ||
                EndgamePricing.IsTablet(item) && row.Key=="pseudo:tablet-uses";
            Selected.Style = (Style)Application.Current.FindResource("CompactCheck");
            Selected.IsChecked = preset.Initial.Selected;
            if (row.Field == TradeField.Rarity)
            {
                var rarity = new ComboBox { ItemsSource=new[]{"normal","magic","rare","unique","uniquefoil","nonunique"},
                    Style=(Style)Application.Current.FindResource("CompactCombo"), SelectedItem=preset.Choice.Option };
                _option.Text = preset.Initial.Option;
                rarity.SelectionChanged += (_,_) => { _option.Text=rarity.SelectedItem as string ?? ""; Selected.IsChecked=true; };
                Selected.ToolTip = row.Hint;
                System.Windows.Automation.AutomationProperties.SetName(Selected,"Use rarity filter");
                var panel = new DockPanel();
                Selected.Margin = new Thickness(0,0,4,0);
                panel.Children.Add(Selected);
                panel.Children.Add(rarity);
                View.Children.Add(panel);
                WireChanges(percent,change);
                return;
            }
            if (row.Field == TradeField.ItemLevel)
            {
                // Use the ordinary draft editor, with only its minimum exposed.
                // This keeps Search, Trade, reset, clear and summary in sync.
                Selected.Style = (Style)Application.Current.FindResource("CompactCheck");
                Selected.FontSize = 11;
                Selected.Content = "≥";
                Selected.ToolTip = "Click to enable or disable the minimum item level filter.";
                System.Windows.Automation.AutomationProperties.SetName(Selected, "Minimum item level filter");
                Minimum.Text = preset.Initial.Minimum;
                Minimum.Width = 36; Minimum.FontSize = 12; Minimum.MinHeight = 24;
                Minimum.Padding = new Thickness(3, 0, 3, 0);
                Minimum.BorderBrush = Ink("Gold");
                Minimum.Tag = "MIN";
                Minimum.ToolTip = "Minimum item level (inclusive). Actual item level: " + Minimum.Text;
                System.Windows.Automation.AutomationProperties.SetName(Minimum, "Minimum item level");
                var header = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 5, 0) };
                header.Children.Add(Selected);
                header.Children.Add(Minimum);
                Maximum.Width=31; Maximum.FontSize=12; Maximum.MinHeight=24; Maximum.Tag="MAX";
                Maximum.Visibility=Visibility.Collapsed; Maximum.ToolTip="Maximum item level required by the matched Community rule."; header.Children.Add(Maximum);
                View.Children.Add(header);
                // A direct click enables the bound and immediately permits editing.
                // Programmatic reset/clear never steals keyboard focus.
                Selected.Click += (_, _) =>
                {
                    if (Selected.IsChecked == true) { Minimum.Focus(); Minimum.SelectAll(); }
                };
                WireChanges(percent, change);
                return;
            }
            string hint = row.Hint + (row.Actual is decimal value ? "\nFilter value: " + value.ToString("0.##", CultureInfo.InvariantCulture) : "");
            _qualityValue = QualityComparison.WeaponValue(item,dps,quality,row.Field);
            if (_qualityValue is decimal projected)
                hint += "\nQ 20% comparison estimate: " + projected.ToString("0.##", CultureInfo.InvariantCulture) + " DPS. Click Q20 to use the projected bounds.";
            if (highlights.Count > 0) hint = "Highlight: " + string.Join("\n", highlights.Take(5).Select(h => (HighlightCategories.Find(h.Category)?.Info is string info?info+"\n":"")+h.Label +
                (h.Reason.Length==0?"":" · "+h.Reason))) + "\n\n" + hint;
            Selected.ToolTip = hint;
            var grid = InspectorRowLayout.Create();
            grid.ToolTip = hint;
            Put(grid, Selected, 0);
            var text = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            // The first cell is reserved for the source/tier when present.
            string label = row.Field == TradeField.ExactStat && row.SourceKeys.Count > 1 ? row.Label.Replace("\n", " · ") : CompactFilterPresentation.Label(row, pseudo, group);
            string tag = CompactFilterPresentation.InlineTag(row, group);
            bool runeIcon = CompactFilterPresentation.UsesRuneIcon(row, group);
            bool hasTag = tag.Length != 0;
            if (hasTag)
                text.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(InspectorRowLayout.TagWidth) });
            text.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            System.Windows.Automation.AutomationProperties.SetName(Selected, tag.Length == 0 ? label : label + " · " + (runeIcon ? "Rune" : tag));
            System.Windows.Automation.AutomationProperties.SetName(Minimum, "Minimum: " + label);
            System.Windows.Automation.AutomationProperties.SetName(Maximum, "Maximum: " + label);
            ToolTipService.SetShowOnDisabled(Minimum, true); ToolTipService.SetShowOnDisabled(Maximum, true);
            // Keep the modifier and its muted type/tier on the same baseline. The
            // full unabridged label remains in the tooltip if space is limited.
            _label.Text = label; _label.FontSize = InspectorRowLayout.LabelSize;
            InspectorRowLayout.ApplyLabel(_label,false);
            _label.VerticalAlignment = VerticalAlignment.Center; _baseLabelTooltip = label + "\n" + hint; _label.ToolTip = _baseLabelTooltip;
            _label.Foreground = group is not null && (ModifierVisual.Crafted(group) || ModifierVisual.TextColorKey(group) == "SpecialMod")
                ? ItemPresentation.Modifier(group) : Ink(row.Field == TradeField.PseudoStat ? "Gold" : "Text");
            if (highlights.FirstOrDefault() is { } highlight)
            {
                // Community marks use an accent rail, retaining in-game source colors.
                if (highlight.Category.Length==0)
                {
                    _label.Text = "★ " + label;
                    if (group is null || !ModifierVisual.Crafted(group)) _label.Foreground = ItemPresentation.HighlightInk(highlight.Color);
                }
                _label.FontWeight = FontWeights.SemiBold;
            }
            if (row.Field == TradeField.ElementalDps)
                _label.Foreground = ItemPresentation.Damage("Elemental");
            if (row.Field == TradeField.TotalDps)
            {
                string detail = AppendDpsBreakdown(_label, dps);
                if (detail.Length > 0)
                {
                    string fullLabel = label + detail;
                    _baseLabelTooltip = fullLabel + "\n" + hint;
                    _label.ToolTip = _baseLabelTooltip;
                    grid.ToolTip = Selected.ToolTip = _baseLabelTooltip;
                    System.Windows.Automation.AutomationProperties.SetName(Selected, fullLabel);
                }
            }
            if (copyHighlight is not null)
            {
                var menu = new ContextMenu { Style = (Style)Application.Current.FindResource("PopupMenu") };
                var copy = new MenuItem { Header = "Copy highlight rule JSON" };
                copy.Click += (_, _) => copyHighlight();
                menu.Items.Add(copy);
                _label.ContextMenu = menu;
            }
            _affixRail.Child = _label;
            if (group is not null && group.Lines.Count > 1 && row.Field == TradeField.ExactStat)
            {
                _affixRail.BorderBrush = Ink("Muted");
                _affixRail.BorderThickness = new Thickness(1, 0, 0, 0);
                _affixRail.Padding = new Thickness(5, 0, 0, 0);
                _affixRail.ToolTip = "One affix · " + (group.Name ?? group.Kind.ToString()) + "\n" +
                    string.Join("\n", group.Lines.Select(TradeFilters.DisplayText));
            }
            Put(text, _affixRail, hasTag ? 1 : 0);
            if (tag.Length != 0)
            {
                _tag.Text = tag; _tag.FontSize = 10; _tag.Foreground = ItemPresentation.ModifierAccent(group);
                // Keep C/D source accents but soften all metadata relative to the stat.
                _tag.Opacity = 0.70;
                _tag.VerticalAlignment = VerticalAlignment.Center; _tag.Margin = new Thickness(0, 0, 5, 0);
                _tag.TextWrapping = TextWrapping.NoWrap;
                _tag.ToolTip = (group?.Kind.ToString() ?? "Pseudo / unknown source") +
                    (group?.Source is { } source ? " · " + source : "") +
                    (group is { Tier: > 0 } tierGroup ? " · Tier " + tierGroup.Tier.Value.ToString(CultureInfo.InvariantCulture) : "") +
                    (group is { CraftedRank: > 0 } rankGroup ? " · Crafted rank " + rankGroup.CraftedRank.Value.ToString(CultureInfo.InvariantCulture) : "") +
                    (group is { Lines.Count: > 1 } ? " · " + group.Lines.Count.ToString(CultureInfo.InvariantCulture) + " stats in one affix" : "");
                _tagView = _tag;
                if (runeIcon)
                {
                    var icon = new Image { Source = (ImageSource)Application.Current.FindResource("RuneMark"), Width = 13, Height = 13,
                        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 5, 0),
                        ToolTip = _tag.ToolTip + "\nRune modifier (generic symbol; specific rune unknown)" };
                    System.Windows.Automation.AutomationProperties.SetName(icon, "Rune modifier");
                    _tagView = icon;
                }
                Put(text, _tagView, 0);
            }
            Put(grid, text, 1);
            if (row.Field == TradeField.Category)
            {
                // The category is fixed by the inspected item, not free text.
                // Display the readable class in one row, leaving no clipped ID or base field.
                Grid.SetColumnSpan(text, 3);
            }
            else if(BaseItemSearch.IsAnointment(row,group))
            {
                // Presence-only filter. Give long passive names the full width.
                Grid.SetColumnSpan(text,3);
                _label.Foreground=Ink("Gold");
            }
            else if (row.IsOption)
            {
                _option.Text = preset.Initial.Option;
                _option.MaxLength = 180; _option.Width = double.NaN;
                Grid.SetColumnSpan(_option, 2); Put(grid, _option, 2);
            }
            else
            {
                // Default bounds use the configured percentage of this item's actual value.
                Minimum.Text = preset.Initial.Minimum;
                Maximum.Text = preset.Initial.Maximum;
                // A range without an unambiguous scalar is presence-only until a verified mapping exists.
                Minimum.IsEnabled = Maximum.IsEnabled = row.IsNumeric;
                Minimum.ToolTip = "Minimum (clear for no lower bound)"; Maximum.ToolTip = "Maximum (clear for no upper bound)";
                InspectorRowLayout.Numeric(Minimum); InspectorRowLayout.Numeric(Maximum);
                Put(grid, Minimum, 2); Put(grid, Maximum, 3);
                Minimum.Tag = "MIN"; Maximum.Tag = "MAX";
                Minimum.PreviewMouseRightButtonUp += (_, e) => { Minimum.Clear(); e.Handled = true; };
                Maximum.PreviewMouseRightButtonUp += (_, e) => { Maximum.Clear(); e.Handled = true; };
            }
            if (_qualityValue is decimal target)
            {
                int column=text.ColumnDefinitions.Count;
                text.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
                var q=new CheckBox { Style=(Style)Application.Current.FindResource("ItemLevelChip"),
                    Content="Q20",FontSize=10,Margin=new Thickness(4,0,0,0),
                    VerticalAlignment=VerticalAlignment.Center,ToolTip="Compare estimated DPS at 20% quality. No quality filter is added." };
                _qualityToggle=q; Put(text,q,column);
                var actualBounds=(Min:Minimum.Text,Max:Maximum.Text);
                var projectedBounds=(Min:TradeFilters.SuggestedMinimum(row with {Actual=target},percent),Max:"");
                void ToggleQuality(bool active)
                {
                    if(active==_qualityActive)return;
                    if(active)actualBounds=(Minimum.Text,Maximum.Text);
                    else projectedBounds=(Minimum.Text,Maximum.Text);
                    _qualityActive=active;
                    var bounds=active?projectedBounds:actualBounds;
                    Minimum.Text=bounds.Min; Maximum.Text=bounds.Max;
                    _label.Text=CompactFilterPresentation.Label(CurrentRow,pseudo,group)+(active?" ≈":"");
                    if(row.Field==TradeField.TotalDps)
                    {
                        var display=dps;
                        if(active && quality is not null)
                        {
                            var physical=quality.Physical;
                            display=dps with {Total=quality.Total,Physical=physical,
                                Breakdown=dps.Breakdown.Select(b=>b.Type=="Physical"?b with {Dps=physical}:b).ToArray()};
                        }
                        AppendDpsBreakdown(_label,display);
                    }
                    System.Windows.Automation.AutomationProperties.SetName(Selected,_label.Text);
                    change();
                }
                q.Checked+=(_,_)=>ToggleQuality(true);
                q.Unchecked+=(_,_)=>ToggleQuality(false);
            }
            if (row.IsStat)
            {
                _sectionRule.BorderBrush = Ink("Rule");
                View.Children.Add(_sectionRule);
            }
            _rowSurface = InspectorRowLayout.Wrap(grid, ItemPresentation.ModifierBackground(group));
            _rowSurface.CornerRadius = new CornerRadius(3);
            _rowSurface.Margin = new Thickness(0, 1, 0, 1);
            View.Children.Add(_rowSurface);
            if (row.Field == TradeField.ElementalDps && row.ElementalOptions.Count > 1)
            {
                var elements = new WrapPanel { Margin = new Thickness(InspectorRowLayout.LabelStart, 1, 0, 3) };
                var buttons = new Dictionary<ElementalDpsScope, Button>();
                Brush ElementInk(ElementalDpsScope scope) => scope == ElementalDpsScope.Any
                    ? Ink("Text") : ItemPresentation.Damage(scope.ToString());
                void PaintElementButtons()
                {
                    foreach (var pair in buttons)
                    {
                        bool active = pair.Key == _element;
                        var color = ElementInk(pair.Key);
                        pair.Value.BorderBrush = active
                            ? pair.Key == ElementalDpsScope.Any ? Ink("Gold") : color
                            : Brushes.Transparent;
                        pair.Value.Background = active ? Ink("HeaderSurface") : Ink("Panel");
                        // Explicit text brush: the implicit TextBlock style must not
                        // replace the inherited damage color in a Button template.
                        if (pair.Value.Content is TextBlock content)
                            content.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                        System.Windows.Automation.AutomationProperties.SetItemStatus(pair.Value, active ? "Selected" : "Not selected");
                    }
                }
                foreach (var option in row.ElementalOptions)
                {
                    var scope = option.Scope;
                    var chip = new Button
                    {
                        Style = (Style)Application.Current.FindResource("InspectorButton"),
                        Content = new TextBlock { Text = scope.ToString(), Foreground = ElementInk(scope), TextWrapping = TextWrapping.NoWrap },
                        FontSize = 11,
                        Padding = new Thickness(7, 1, 7, 1), Margin = new Thickness(0, 0, 4, 0),
                        Foreground = ElementInk(scope),
                        ToolTip = scope == ElementalDpsScope.Any
                            ? "Compare all elemental DPS."
                            : $"Compare {option.Dps:0.##} {scope} DPS, excluding flat-damage mods of the other elements. Aggregate eDPS, not an exact per-type server filter."
                    };
                    System.Windows.Automation.AutomationProperties.SetName(chip, scope == ElementalDpsScope.Any ? "Any elemental damage" : scope + " damage");
                    buttons.Add(scope, chip);
                    elements.Children.Add(chip);
                    chip.Click += (_, _) =>
                    {
                        _elementBounds[_element] = (Minimum.Text, Maximum.Text);
                        _element = scope;
                        var current = CurrentRow;
                        var bounds = _elementBounds.TryGetValue(scope, out var saved)
                            ? saved : (Min: TradeFilters.SuggestedMinimum(current, percent), Max: "");
                        Minimum.Text = bounds.Min;
                        Maximum.Text = bounds.Max;
                        string caption = CompactFilterPresentation.Label(
                            scope == ElementalDpsScope.Any ? current : current with { Label = scope + " DPS" }, pseudo, group);
                        _label.Text = caption;
                        _label.Foreground = scope == ElementalDpsScope.Any ? ItemPresentation.Damage("Elemental") : ElementInk(scope);
                        _label.ToolTip = caption + "\n" + chip.ToolTip;
                        System.Windows.Automation.AutomationProperties.SetName(Selected, caption);
                        System.Windows.Automation.AutomationProperties.SetName(Minimum, "Minimum: " + scope + " DPS");
                        System.Windows.Automation.AutomationProperties.SetName(Maximum, "Maximum: " + scope + " DPS");
                        PaintElementButtons();
                        Selected.IsChecked = true;
                        Update(); change();
                    };
                }
                PaintElementButtons();
                View.Children.Add(elements);
            }
            if (row.IsStat)
            {
                // Resolve offline; base mode preserves exact modifier sources.
                ShowResolution(catalog,preset.Resolution!);
                if(BaseItemSearch.IsAnointment(row,group))
                {
                    bool available=BaseItemSearch.IsAnointmentId(_resolvedTradeId);
                    Selected.IsEnabled=available;
                    if(!available)
                    {
                        _label.Text+="  ·  Not in trade catalog";
                        _label.ToolTip=_resolutionStatus;
                    }
                }
                _matchStatus.Foreground = Ink("Muted");
                _statDetail.Children.Add(_matchStatus);
                View.Children.Add(_statDetail);

            }
            // Unique rolls get a small, read-only range mark. A missing,
            // fixed or legacy roll never produces a fabricated percentile.
            if (InspectionLayout.UniqueRoll(InspectionLayout.Kind(item), row, group) is { } roll)
            {
                var range = new DockPanel { Margin = new Thickness(InspectorRowLayout.LabelStart + InspectorRowLayout.TagWidth,1,132,3), ToolTip=$"Roll {roll.Actual} · range {roll.Min}–{roll.Max}" };
                var bounds = new TextBlock { Text=$"{roll.Min:0.##} – {roll.Max:0.##}", FontSize=10,
                    Foreground=Ink("Muted"), Margin=new Thickness(5,0,0,0), VerticalAlignment=VerticalAlignment.Center };
                DockPanel.SetDock(bounds,Dock.Right); range.Children.Add(bounds);
                decimal fraction=(roll.Actual-roll.Min)/(roll.Max-roll.Min);
                var track=new Grid { Height=3, Background=Ink("RollTrack"), VerticalAlignment=VerticalAlignment.Center };
                track.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength((double)fraction,GridUnitType.Star) });
                track.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength((double)(1-fraction),GridUnitType.Star) });
                track.Children.Add(new Border { Background=Ink("RollFill"), CornerRadius=new CornerRadius(1) });
                range.Children.Add(track); View.Children.Add(range);
            }
            WireChanges(percent, change);
        }
        private void WireChanges(int percent, Action change)
        {
            Selected.Checked += (_, _) =>
            {
                // Fill an empty minimum when selected, preserving user-entered bounds.
                if (Row.IsNumeric && string.IsNullOrWhiteSpace(Minimum.Text) &&
                    string.IsNullOrWhiteSpace(Maximum.Text))
                    Minimum.Text = TradeFilters.SuggestedMinimum(CurrentRow, percent);
                Update(); change();
            }; Selected.Unchecked += (_, _) => { Update(); change(); };
            Minimum.TextChanged += (_, _) => change(); Maximum.TextChanged += (_, _) => change(); _option.TextChanged += (_, _) => change();
            Update();
        }
        private void ShowResolution(TradeStatCatalog? catalog, ModifierTradeResolution resolution)
        {
            _resolvedTradeId = resolution.Id ?? "";
            _resolutionStatus = resolution.Status;
            string detail = resolution.Resolved ? TradeStatCatalog.DisplayTextForId(catalog,resolution.Id) : resolution.Status;
            _matchStatus.ToolTip = detail;
            _label.ToolTip = _baseLabelTooltip + "\n\n" + detail;
        }
        public void ApplyLayout(bool expanded)
        {
            InspectorRowLayout.ApplyLabel(_label,expanded || _tabletRoll || Row.Field==TradeField.TotalDps || BaseItemSearch.IsAnointment(Row,Group));
            bool rail = !expanded && Row.Field == TradeField.ExactStat && Group is { Lines.Count: > 1 };
            var community = Highlights.FirstOrDefault(h=>h.Category.Length!=0);
            _affixRail.BorderThickness = community is not null ? new Thickness(3,0,0,0) : rail ? new Thickness(1, 0, 0, 0) : new Thickness(0);
            _affixRail.Padding = rail || community is not null ? new Thickness(5, 0, 0, 0) : new Thickness(0);
            if (community is not null) _affixRail.BorderBrush=CategoryVisual.Ink(community);
        }
        public void ShowAffixGroup(bool grouped, bool continuation)
        {
            // Hidden reserves the tier column; adjacent stat controls stay aligned.
            if (_tagView is not null) _tagView.Visibility = continuation ? Visibility.Hidden : Visibility.Visible;
            if (!grouped || Highlights.Any(h => h.Category.Length != 0)) return;
            _affixRail.BorderBrush = Ink("Muted");
            _affixRail.BorderThickness = new Thickness(1, 0, 0, 0);
            _affixRail.Padding = new Thickness(5, 0, 0, 0);
        }
        public void ShowSectionSeparator(bool visible) => _sectionRule.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        private void Update()
        {
            bool active = Selected.IsChecked == true;
            if (_rowSurface is not null)
            {
                _label.Opacity = active ? 1.0 : 0.55;
                _tag.Opacity = active ? 0.70 : 0.38;
                _rowSurface.Opacity = active ? 1.0 : 0.82;
            }
            if (Row.Field == TradeField.ItemLevel)
            {
                Selected.Content = Maximum.Text.Length == 0 ? "≥" : "";
                Minimum.Visibility = Visibility.Visible;
                Minimum.Opacity = active ? 1 : 0.55;
                Minimum.IsEnabled = active;
                Maximum.Visibility = active && Maximum.Text.Length!=0 ? Visibility.Visible : Visibility.Collapsed;
                Maximum.IsEnabled=active;
                return;
            }
            Minimum.Visibility = Maximum.Visibility = Visibility.Visible;
            Minimum.IsEnabled = Maximum.IsEnabled = active && Row.IsNumeric; _option.IsEnabled = active;
            if (Row.IsStat)
            {
                bool unresolved=TradeFilters.NeedsTradeId(Choice() with {Selected=true});
                _matchStatus.Text = !active && _tabletRoll && unresolved ? "Unmapped · not included in search" : _resolutionStatus;
                _statDetail.Visibility = unresolved && (active || _tabletRoll) ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        public void Apply(TradeFilterChoice choice)
        {
            if (choice.TradeId!=_resolvedTradeId && choice.Row.Field==TradeField.ExactStat)
            {
                // Rule application may deliberately narrow a comparable
                // explicit stat to its verified original source. Restore the
                // matching mapping and human-readable label with the draft.
                Row=Row with {Mapping=choice.Row.Mapping};
                _resolvedTradeId=choice.TradeId;
                _resolutionStatus="Community comparison";
                string detail=TradeStatCatalog.DisplayTextForId(_tradeCatalog,_resolvedTradeId);
                _matchStatus.ToolTip=detail;
                _label.ToolTip=_baseLabelTooltip+"\n\n"+detail;
            }
            if (choice.Row.IsOption && choice.Row.Field!=TradeField.Category) _option.Text=choice.Option;
            Selected.IsChecked=choice.Selected;
            Minimum.Text=choice.Minimum; Maximum.Text=choice.Maximum;
            Update();
        }
        public TradeFilterChoice Choice() => new(CurrentRow, Selected.IsChecked == true, Minimum.Text, Maximum.Text,
            Row.Field == TradeField.Category ? Row.Option ?? "" : _option.Text, _resolvedTradeId) { ElementalScope = _element };
        private static TextBox Field(double width) => new() { Width = width, Margin = new Thickness(1, 0, 1, 0), MaxLength = 40, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Style = (Style)Application.Current.FindResource("CompactField") };
        private static void Put(Grid grid, UIElement element, int col) { Grid.SetColumn(element, col); grid.Children.Add(element); }
    }
}
