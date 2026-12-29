// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DivineTrade.Windows;

// Bounded local-only mod text picker. Suggestions have no pricing / ID lookup
// semantics and never imply that the mod is available on the selected base.
internal sealed class CommunityStatPickerWindow : Window
{
    private readonly string[] _templates;
    private readonly TextBox _search;
    private readonly ListBox _results;
    private readonly TextBlock _count;
    private readonly Button _use;
    public string? SelectedStat { get; private set; }

    public CommunityStatPickerWindow(IEnumerable<string> templates,string current)
    {
        _templates=templates.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();
        Title="Choose modifier";
        Width=Math.Min(620,SystemParameters.WorkArea.Width-24);Height=Math.Min(490,SystemParameters.WorkArea.Height-24);
        MinWidth=Math.Min(420,Width);MinHeight=Math.Min(330,Height);
        DialogLayout.Apply(this,owned:true);
        var root=new DockPanel {Margin=DialogLayout.Inset};
        var head=new StackPanel();
        head.Children.Add(DialogLayout.Heading("Search modifiers"));
        _search=new TextBox { Style=(Style)Application.Current.FindResource("CompactField"),MinHeight=30,Tag="Search by name, e.g. attack speed" };
        head.Children.Add(_search);
        head.Children.Add(new TextBlock { Text="Choose a template from the local catalog. Search text itself cannot become a modifier.",Foreground=Ink("PopupMuted"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,8) });
        DockPanel.SetDock(head,Dock.Top);root.Children.Add(head);
        var bottom=new DockPanel { Margin=new Thickness(0,8,0,0) };
        var buttons=new WrapPanel();
        var cancel=new Button { Content="Cancel",Padding=new Thickness(10,4,10,4),Margin=new Thickness(0,0,6,0),IsCancel=true };
        _use=new Button { Content="Use modifier",Padding=new Thickness(10,4,10,4),BorderBrush=Ink("Gold"),IsDefault=true,IsEnabled=false };
        _use.Click+=(_,_)=>Use();buttons.Children.Add(cancel);buttons.Children.Add(_use);
        DockPanel.SetDock(buttons,Dock.Right);bottom.Children.Add(buttons);
        _count=new TextBlock { Foreground=Ink("PopupMuted"),VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap };bottom.Children.Add(_count);
        DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);
        _results=new ListBox { Background=Ink("Panel"),Foreground=Ink("PopupText"),BorderBrush=Ink("Rule"),BorderThickness=new Thickness(1) };
        // Explicit system brush replacements for keyboard/mouse selection and
        // inactive selection prevent white-on-white native list rows.
        _results.Resources[SystemColors.HighlightBrushKey]=Ink("PopupSelected");
        _results.Resources[SystemColors.HighlightTextBrushKey]=Ink("PopupText");
        _results.Resources[SystemColors.InactiveSelectionHighlightBrushKey]=Ink("PopupHover");
        _results.Resources[SystemColors.InactiveSelectionHighlightTextBrushKey]=Ink("PopupText");
        ScrollViewer.SetHorizontalScrollBarVisibility(_results,ScrollBarVisibility.Disabled);
        var itemStyle=new Style(typeof(ListBoxItem));
        itemStyle.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(6,5,6,5)));
        itemStyle.Setters.Add(new Setter(Control.ForegroundProperty,Ink("PopupText")));
        itemStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));
        var surface=new FrameworkElementFactory(typeof(Border),"Row");
        surface.SetValue(Border.BackgroundProperty,Ink("Panel"));
        surface.SetValue(Border.PaddingProperty,new Thickness(6,5,6,5));
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.ContentSourceProperty,"Content");
        surface.AppendChild(presenter);
        var template=new ControlTemplate(typeof(ListBoxItem)) { VisualTree=surface };
        var hover=new Trigger { Property=UIElement.IsMouseOverProperty,Value=true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty,Ink("PopupHover"),"Row"));template.Triggers.Add(hover);
        var selected=new Trigger { Property=ListBoxItem.IsSelectedProperty,Value=true };
        selected.Setters.Add(new Setter(Border.BackgroundProperty,Ink("PopupSelected"),"Row"));template.Triggers.Add(selected);
        var focus=new Trigger { Property=UIElement.IsKeyboardFocusedProperty,Value=true };
        // IsKeyboardFocused is a read-only DP but can be used as a trigger.
        focus.Setters.Add(new Setter(Border.BorderBrushProperty,Ink("Gold"),"Row"));
        focus.Setters.Add(new Setter(Border.BorderThicknessProperty,new Thickness(1),"Row"));template.Triggers.Add(focus);
        itemStyle.Setters.Add(new Setter(Control.TemplateProperty,template));
        _results.ItemContainerStyle=itemStyle;
        var text=new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("."));
        text.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);
        _results.ItemTemplate=new DataTemplate { VisualTree=text };
        _results.SelectionChanged+=(_,_)=>_use.IsEnabled=_results.SelectedItem is string;
        _results.MouseDoubleClick+=(_,_)=>Use();
        root.Children.Add(_results);Content=root;
        _search.TextChanged+=(_,_)=>Filter();
        _search.Text=current;
        Loaded+=(_,_)=>{Filter();_search.Focus();_search.SelectAll();};
    }
    private static Brush Ink(string key)=>(Brush)Application.Current.FindResource(key);
    private void Filter()
    {
        var words=_search.Text.Split(' ',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        var matches=_templates.Where(t=>words.All(word=>t.Contains(word,StringComparison.OrdinalIgnoreCase))).ToArray();
        var shown=matches.Take(100).ToArray();_results.ItemsSource=shown;
        _results.SelectedIndex=shown.Length>0?0:-1;
        _count.Text=matches.Length>100?$"100 of {matches.Length} matches · refine search":$"{matches.Length} matches";
    }
    private void Use()
    {
        if(_results.SelectedItem is not string text)return;
        SelectedStat=text;DialogResult=true;
    }
}
