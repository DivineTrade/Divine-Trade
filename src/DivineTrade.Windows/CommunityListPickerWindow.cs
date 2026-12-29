// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using DivineTrade.Core;

namespace DivineTrade.Windows;

// Search is only a list filter; typed text can never become a rule selector.
internal sealed class CommunityListPickerWindow : Window
{
    private readonly CommunityBaseCatalog _catalog;
    private readonly bool _bases;
    private readonly string[]? _uniqueNames;
    private readonly string[] _current;
    private readonly HashSet<string> _selected;
    private readonly TextBox _search;
    private readonly ComboBox _category;
    private readonly StackPanel _rows=new();
    private readonly TextBlock _count=new();
    private readonly Button _use;
    public string[] Values { get; private set; }=[];

    public CommunityListPickerWindow(CommunityBaseCatalog catalog,bool bases,IEnumerable<string> current,string? suggestedCategory,string[]? uniqueNames=null)
    {
        _catalog=catalog;_bases=bases;_uniqueNames=uniqueNames;_current=current.Where(x=>!string.IsNullOrWhiteSpace(x)).ToArray();
        _selected=new(_current,StringComparer.OrdinalIgnoreCase);
        Title=uniqueNames is not null?"Choose unique names":bases?"Choose base types":"Choose item categories";
        Width=Math.Min(590,SystemParameters.WorkArea.Width-24);Height=Math.Min(520,SystemParameters.WorkArea.Height-24);
        DialogLayout.Apply(this,owned:true);
        var root=new DockPanel {Margin=DialogLayout.Inset};
        var top=new StackPanel();
        _search=new TextBox { Style=(Style)Application.Current.FindResource("CompactField"),Tag="Filter list…",MinHeight=30 };
        top.Children.Add(_search);
        _category=new ComboBox { Style=(Style)Application.Current.FindResource("CompactCombo"),Margin=new Thickness(0,6,0,6),
            ItemsSource=new[]{"All categories"}.Concat(catalog.Categories).ToArray(),
            Visibility=bases?Visibility.Visible:Visibility.Collapsed };
        _category.SelectedItem=suggestedCategory is not null && catalog.Categories.Contains(suggestedCategory) ? suggestedCategory : "All categories";
        top.Children.Add(_category);
        DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
        var bottom=new DockPanel { Margin=new Thickness(0,9,0,0) };
        _use=new Button { Content="Apply selection",IsDefault=true,Margin=new Thickness(6,0,0,0),Padding=new Thickness(10,4,10,4) };
        _use.Click+=(_,_)=>{ Values=_selected.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();DialogResult=true; };
        DockPanel.SetDock(_use,Dock.Right);bottom.Children.Add(_use);
        var cancel=new Button { Content="Cancel",IsCancel=true,Padding=new Thickness(10,4,10,4) };
        DockPanel.SetDock(cancel,Dock.Right);bottom.Children.Add(cancel);
        _count.VerticalAlignment=VerticalAlignment.Center;bottom.Children.Add(_count);
        DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);
        root.Children.Add(new ScrollViewer { Content=_rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
        Content=root;
        _search.TextChanged+=(_,_)=>Filter();_category.SelectionChanged+=(_,_)=>Filter();
        Loaded+=(_,_)=>{Filter();_search.Focus();};
    }
    private void Filter()
    {
        string? group=_category.SelectedIndex>0?_category.SelectedItem as string:null;
        var list=_uniqueNames is not null?(IReadOnlyList<string>)_uniqueNames:_bases?_catalog.Bases(group):_catalog.Categories;
        var allKnown=_uniqueNames is not null?(IReadOnlyList<string>)_uniqueNames:_bases?_catalog.Bases():_catalog.Categories;
        var existingUnknown=_current.Where(x=>!allKnown.Contains(x,StringComparer.OrdinalIgnoreCase));
        var words=_search.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        var options=list.Concat(_selected).Concat(existingUnknown).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(x=>words.All(w=>x.Contains(w,StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(x=>_selected.Contains(x)).ThenBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();
        _rows.Children.Clear();
        foreach(var value in options.Take(150))
        {
            var check=new CheckBox { Content=allKnown.Contains(value,StringComparer.OrdinalIgnoreCase)?value:value+" (existing rule)",
                IsChecked=_selected.Contains(value),Style=(Style)Application.Current.FindResource("CompactCheck"),Margin=new Thickness(2,3,2,3) };
            check.Click+=(_,_)=>
            {
                if(check.IsChecked==true) _selected.Add(value);else _selected.Remove(value);
                if(_selected.Count>16) { _selected.Remove(value);check.IsChecked=false; }
                UpdateCount(options.Length);
            };
            _rows.Children.Add(check);
        }
        UpdateCount(options.Length);
    }
    private void UpdateCount(int matches)
    {
        _count.Text=(_uniqueNames is { Length:<100 }?"Offline starter list · ":"")+$"{_selected.Count}/16 selected · "+(matches>150?$"150 of {matches} shown; refine search":$"{matches} matches");
        _use.IsEnabled=_selected.Count is >0 and <=16;
    }
}
