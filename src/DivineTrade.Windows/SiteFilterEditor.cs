// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using DivineTrade.Core;

namespace DivineTrade.Windows;

// Materialize the optional browser fields once, on first use of Advanced.
// There are no nested expanders or scrollers, and Values remains the same draft.
internal sealed class SiteFilterEditor
{
    private readonly Dictionary<string, SiteValue> _active = new();
    public IReadOnlyList<SiteValue> Values => _active.Values.ToArray();
    private readonly Dictionary<string,string> _keys=new();
    public IReadOnlyDictionary<string,string> Keys=>_keys;
    public ComboBox? Fractured { get; }
    public StackPanel View { get; } = new();
    public StackPanel PrimaryView { get; } = new();
    private readonly List<Border> _primaryRows = new();
    private readonly List<TextBlock> _primaryLabels=new();
    public void ApplyLayout(bool expanded)
    {
        foreach(var label in _primaryLabels)InspectorRowLayout.ApplyLabel(label,expanded);
    }
    public void ApplyPrimaryStripes(ref int stripe)
    {
        foreach (var row in _primaryRows)
            if (row.Visibility == Visibility.Visible) row.Background = InspectorStripe.BrushFor(stripe++);
    }
    private readonly List<Action> _clear = new();
    private readonly List<Action> _populate = new();

    public void ShowAll()
    {
        foreach (var populate in _populate) populate();
        _populate.Clear();
    }
    public void Clear()
    {
        foreach (var reset in _clear) reset();
        _active.Clear();
    }
    public SiteFilterEditor(ParsedItem item, InspectionPropertyPreset preset, int percent, Action changed, bool baseComparison = false)
    {
        var detected = preset.Detected;
        var kind = InspectionLayout.Kind(item);
        var used=preset.UsedKeys.ToHashSet(StringComparer.Ordinal);
        foreach (var value in preset.Selected.Values) _active[value.Key]=value;
        if (kind == InspectionKind.Gem && !InspectionDefaults.IsUncut(item))
        {
            var chips = new WrapPanel { Margin = new Thickness(0, 3, 0, 4) };
            PrimaryView.Children.Add(chips);
            foreach (var (key, label) in new[] { ("gem_level","Level"), ("gem_sockets","Sockets"), ("quality","Quality") })
            {
                if (!detected.TryGetValue(key,out var actual)) continue;
                used.Add(key);
                var toggle = new CheckBox { Style=Style("ItemLevelChip"), FontSize=11, VerticalAlignment=VerticalAlignment.Center,
                    IsChecked=_active.ContainsKey(key), ToolTip=$"{label}: {actual}. Click to include/exclude the minimum." };
                var min = Input("MIN",actual,38);
                min.FontSize=11; min.MinHeight=19; min.Padding=new Thickness(3,0,3,0);
                min.ToolTip=$"Minimum {label.ToLowerInvariant()}; inspected value {actual}.";
                var chip = new StackPanel { Orientation=Orientation.Horizontal, Margin=new Thickness(0,0,6,3) };
                chip.Children.Add(toggle); chip.Children.Add(min); chips.Children.Add(chip);
                void Apply(bool notify)
                {
                    bool active=toggle.IsChecked==true;
                    min.Visibility=active?Visibility.Visible:Visibility.Collapsed;
                    min.IsEnabled=active;
                    toggle.Content=active ? label+" ≥" : label+" "+actual+(key=="quality"?"%":"");
                    if(active) _active[key]=new SiteValue(key,min.Text);
                    else _active.Remove(key);
                    if(notify) changed();
                }
                Apply(false);
                toggle.Checked+=(_,_)=>Apply(true); toggle.Unchecked+=(_,_)=>Apply(true);
                toggle.Click+=(_,_)=>{ if(toggle.IsChecked==true) { min.Focus(); min.SelectAll(); } };
                min.TextChanged+=(_,_)=>Apply(true);
                _clear.Add(()=>toggle.IsChecked=false);
            }
        }
        else if (kind == InspectionKind.Currency && detected.TryGetValue("stack_size",out var stock) && stock != "1")
        {
            PrimaryView.Children.Add(new Border { Background=(System.Windows.Media.Brush)Application.Current.FindResource("HeaderSurface"),
                CornerRadius=new CornerRadius(3), Padding=new Thickness(7,3,7,3), Margin=new Thickness(0,3,0,4),
                HorizontalAlignment=HorizontalAlignment.Left,
                Child=new TextBlock { Text="Stack  "+stock,FontSize=12,ToolTip="Quantity on the inspected item; not a search constraint." } });
        }
        bool endgame = EndgamePricing.IsEndgame(item);
        if (baseComparison || kind==InspectionKind.Equipment || detected.ContainsKey("fractured_item"))
        {
            const string key="fractured_item";
            used.Add(key);
            var combo=new ComboBox { ItemsSource=new[]{"Any","Yes","No"}, Style=Style("CompactCombo"),
                SelectedIndex=_active.GetValueOrDefault(key)?.Option switch {"true"=>1,"false"=>2,_=>0},
                ToolTip="Filter by fractured state. Any removes this constraint." };
            System.Windows.Automation.AutomationProperties.SetName(combo,"Fractured");
            combo.SelectionChanged+=(_,_)=>{
                if(combo.SelectedIndex<=0) _active.Remove(key);
                else _active[key]=new SiteValue(key,Option:combo.SelectedIndex==1?"true":"false");
                changed();
            };
            Fractured=combo;
            _clear.Add(()=>combo.SelectedIndex=0);
        }
        if (endgame)
        {
            var unverified = new[] { ("effectiveness", "Monster Effectiveness"), ("monster-rarity", "Monster Rarity") }
                .Where(x => detected.ContainsKey(x.Item1)).Select(x => x.Item2 + " " + detected[x.Item1]);
            var details = string.Join(" · ", unverified.Concat(item.Properties
                .Where(p => !EndgamePricing.IsTablet(item) || p.Label is not ("Remaining Uses" or "Uses Remaining"))
                .Where(p => p.Label is "Monster Level" or "Remaining Uses" or "Uses Remaining" or "Hiveblood Required")
                .Select(p => p.Label + " " + p.Value)));
            if (details.Length > 0)
                PrimaryView.Children.Add(new TextBlock { Text=details, FontSize=11, TextWrapping=TextWrapping.Wrap,
                    Margin=new Thickness(0,3,0,3), ToolTip="Inspected values; no verified trade filter bound to these properties." });
        }
        var relevant = TradeOptions.RelevantFields(detected,item.ItemClass).Where(f=>!used.Contains(f.Key));
        if(InspectionDefaults.IsUncut(item)) relevant=relevant.Where(f=>f.Key is "gem_level" or "price" or "indexed");
        else if(kind == InspectionKind.Gem) relevant=relevant.Where(f=>f.Key is "price" or "indexed" or "identified");
        else if(kind == InspectionKind.Currency) relevant=relevant.Where(f=>f.Key is "stack_size" or "price" or "indexed" or "area_level");
        if (baseComparison) relevant = relevant.Where(f=>f.Key is "quality" or "rune_sockets" or "fractured_item" or "price" or "indexed");
        foreach(var section in relevant.GroupBy(f=>_active.ContainsKey(f.Key) && f.Options==null ? "primary" : baseComparison
            ? (f.Key is "quality" or "rune_sockets" or "fractured_item" ? "primary" : f.Section)
            : endgame && (f.Section == "map" || f.Key == "area_level") ? "primary"
            : kind != InspectionKind.Unique && (f.Key is "crit" or "ar" or "ev" or "es" or "ward" or "block" or "spirit") ? "primary" : f.Section))
        {
            string label=section.Key switch { "type"=>"Type", "equipment"=>"Equipment", "req"=>"Requirements",
                "map"=>"Endgame", "misc"=>"Miscellaneous", _=>"Trade" };
            var header = new TextBlock { FontSize = 12, Margin = new Thickness(0, 7, 0, 3) };
            header.SetResourceReference(TextBlock.ForegroundProperty, "Gold");
            var panel = new StackPanel();
            bool primary = section.Key == "primary";
            if (primary) PrimaryView.Children.Add(panel);
            else { View.Children.Add(header); View.Children.Add(panel); }
            var fields=section.ToArray();
            void Header()
            {
                int count=fields.Count(f=>_active.ContainsKey(f.Key));
                header.Text=count==0 ? label : $"{label} · {count} active";
            }
            Header();
            void Populate()
            {
                Header();
                if (panel.Children.Count != 0) return;
                foreach(var f in fields)
                {
                    var value=detected.GetValueOrDefault(f.Key,"");
                    bool price = f.Key == "price";
                    var line = InspectorRowLayout.Create(price);
                    int numericColumn = price ? 3 : 2;
                    var toggle=new CheckBox { Style=Style("CompactCheck"), VerticalAlignment=VerticalAlignment.Center,
                        ToolTip=value.Length>0 ? "Item · "+value : "Optional browser filter" };
                    System.Windows.Automation.AutomationProperties.SetName(toggle, f.Label);
                    line.Children.Add(toggle);
                    // Use the same checkbox/label columns as RowEditor rather
                    // than the CheckBox template content indent.
                    var caption = new TextBlock { Text=f.Label + (value.Length>0 ? " · "+value : ""),
                        TextWrapping=TextWrapping.Wrap, FontSize=InspectorRowLayout.LabelSize, Margin=new Thickness(0,0,6,0),
                        VerticalAlignment=VerticalAlignment.Center, ToolTip=toggle.ToolTip };
                    if(primary)
                    {
                        _primaryLabels.Add(caption);
                        caption.ToolTip=caption.Text;
                    }
                    Grid.SetColumn(caption,1);
                    caption.MouseLeftButtonUp += (_, e) => { toggle.IsChecked = toggle.IsChecked != true; e.Handled = true; };
                    line.Children.Add(caption);
                    decimal? projected=QualityComparison.DefenceValue(item,f.Key,value);
                    string seed=f.Options==null ? value : "";
                    if (!f.Ceiling && f.Key is not ("map_tier" or "area_level" or "map_revives" or "gem_level") && decimal.TryParse(seed, NumberStyles.Number, CultureInfo.InvariantCulture, out var actual))
                    {
                        var minimum = actual * percent / 100m;
                        seed = (f.Whole ? Math.Floor(minimum) : Math.Round(minimum, 2)).ToString("0.##", CultureInfo.InvariantCulture);
                    }
                    var min=Input("MIN",f.Ceiling?"":seed,60);
                    if(_active.TryGetValue(f.Key,out var initial))
                    {
                        toggle.IsChecked=true;
                        min.Text=initial.Min;
                        toggle.ToolTip=value.Length==0 ? $"Minimum {initial.Min}" : $"Actual {value} · minimum {initial.Min}";
                    }
                    var max=Input("MAX",_active.TryGetValue(f.Key,out var initialMax)?initialMax.Max:f.Ceiling?seed:"",60);
                    InspectorRowLayout.Numeric(min); InspectorRowLayout.Numeric(max);
                    var seller=Input("Account","",190);
                    var options=f.Options??[];
                    var combo=new ComboBox {Style=Style("CompactCombo"), Width=136};
                    if(f.Options!=null)
                    {
                        combo.ItemsSource=(f.Key=="price"?new[]{"Exalted equiv."}:Array.Empty<string>())
                            .Concat(options.Select(o=>o switch {"true"=>"Yes","false"=>"No","priced_with_info"=>"Priced with info","any"=>"Any","exalted_divine"=>"Exalted / Divine",_=>o})).ToArray();
                        combo.SelectedIndex=f.Key=="price"?0:Math.Max(0,Array.IndexOf(options,initial?.Option??value));
                    }
                    void Place(Control input, int column, int span=1)
                    {
                        if (span == 2 || input is ComboBox)
                        {
                            input.Width = double.NaN;
                            input.HorizontalAlignment = HorizontalAlignment.Stretch;
                            input.Margin = new Thickness(2, 0, 2, 0);
                        }
                        Grid.SetColumn(input,column);
                        Grid.SetColumnSpan(input,span);
                        input.IsEnabled = toggle.IsChecked == true;
                        line.Children.Add(input);
                        System.Windows.Automation.AutomationProperties.SetName(input,f.Label+" "+input.Tag);
                    }
                    if(f.Key=="account") Place(seller,numericColumn,2);
                    else
                    {
                        if(f.Options==null || price) { Place(min,numericColumn); Place(max,numericColumn+1); }
                        if(f.Options!=null) Place(combo,price?2:numericColumn,price?1:2);
                    }
                    void Apply()
                    {
                        if(toggle.IsChecked==true)
                        {
                            int index=combo.SelectedIndex-(f.Key=="price"?1:0);
                            string option=f.Key=="account"?seller.Text:index<0?"":options[index];
                            _active[f.Key]=new(f.Key,min.Text,max.Text,option);
                        }
                        else _active.Remove(f.Key);
                        foreach (var control in line.Children.OfType<Control>().Where(c => c != toggle)) control.IsEnabled = toggle.IsChecked == true;
                        Header(); changed();
                    }
                    bool switchingQuality=false;
                    void Edited() { if(switchingQuality)return; if(toggle.IsChecked==true) Apply(); else toggle.IsChecked=true; }
                    if(projected is decimal target)
                    {
                        var q=new CheckBox {Style=Style("ItemLevelChip"),Content="Q20",FontSize=10,
                            Margin=new Thickness(4,0,6,0),VerticalAlignment=VerticalAlignment.Center,
                            ToolTip="Compare estimated defence at 20% quality. No hidden quality filter is added."};
                        line.Children.Remove(caption);
                        var labelPanel=new DockPanel {LastChildFill=true};
                        DockPanel.SetDock(q,Dock.Right); labelPanel.Children.Add(q); labelPanel.Children.Add(caption);
                        Grid.SetColumn(labelPanel,1); line.Children.Add(labelPanel);
                        var actualBounds=(Min:seed,Max:max.Text);
                        var projectedBounds=(Min:decimal.Floor(target*percent/100m).ToString(CultureInfo.InvariantCulture),Max:"");
                        void ToggleQuality(bool active)
                        {
                            if(active)actualBounds=(min.Text,max.Text);
                            else projectedBounds=(min.Text,max.Text);
                            switchingQuality=true;
                            try
                            {
                                var bounds=active?projectedBounds:actualBounds;
                                min.Text=bounds.Min; max.Text=bounds.Max;
                                caption.Text=f.Label+" · "+(active?target.ToString("0",CultureInfo.InvariantCulture)+" ≈":value);
                            }
                            finally { switchingQuality=false; }
                            if(toggle.IsChecked==true)Apply(); else changed();
                        }
                        if(initial!=null)
                        {
                            q.IsChecked=true;
                            caption.Text=f.Label+" · "+target.ToString("0",CultureInfo.InvariantCulture)+" ≈";
                        }
                        q.Checked+=(_,_)=>ToggleQuality(true); q.Unchecked+=(_,_)=>ToggleQuality(false);
                    }
                    toggle.Checked+=(_,_)=>Apply(); toggle.Unchecked+=(_,_)=>Apply();
                    foreach(var text in new[]{min,max,seller}) text.TextChanged+=(_,_)=>Edited();
                    combo.SelectionChanged+=(_,_)=>Edited();
                    _clear.Add(()=>toggle.IsChecked=false);
                    var band=InspectorRowLayout.Wrap(line,InspectorStripe.BrushFor(panel.Children.Count));
                    panel.Children.Add(band);
                    if (primary) _primaryRows.Add(band);
                }
            }
            if (primary) Populate(); else _populate.Add(Populate);
        }
    }
    private static Style Style(string key)=>(Style)Application.Current.FindResource(key);
    private static TextBox Input(string tag,string value,double width)=>new() {
        Text=value,Tag=tag,Width=width,MaxLength=64,Margin=new Thickness(1,0,1,0),Style=Style("CompactField") };
}
