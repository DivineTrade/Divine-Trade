// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DivineTrade.Core;

namespace DivineTrade.Windows;

internal sealed class RulePriceWindow : Window
{
    internal static void ShowSearch(Window owner,string title,RuleTradeSearch[] variants,
        TradePricingClient pricing,bool trade,Action<TradeDraft,string,PricingResult> recordResult)
    {
        if(trade && variants.Length==1)
        {
            var choice=variants[0];
            if(choice.Notes.Length!=0 && MessageBox.Show(owner,string.Join("\n",choice.Notes)+"\n\nOpen these filters on Trade?",
                "DivineTrade · Rule preview",MessageBoxButton.YesNo,MessageBoxImage.Information,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            OpenTrade(choice);
            return;
        }
        new RulePriceWindow(owner,title,variants,pricing,trade,recordResult).ShowDialog();
    }

    private static void OpenTrade(RuleTradeSearch search) =>
        BrowserLinks.Open(new ExternalLink(LinkKind.Trade,TradeFilters.Build(search.Draft).Url));

    private RulePriceWindow(Window owner,string title,RuleTradeSearch[] variants,
        TradePricingClient pricing,bool trade,Action<TradeDraft,string,PricingResult> recordResult)
    {
        Owner=owner;
        DialogLayout.Apply(this,true);
        Title="DivineTrade · Rule price check";
        Width=490; MinWidth=380; Height=Math.Min(620,SystemParameters.WorkArea.Height*.88);
        var root=new DockPanel {Margin=DialogLayout.Inset};
        Content=root;
        var header=new StackPanel();
        DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
        header.Children.Add(DialogLayout.Heading(title));
        var draft=variants[0].Draft;
        TextBlock Line(string text,string brush="PopupMuted")=>new() {
            Text=text,Foreground=ItemPresentation.Ink(brush),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)};
        header.Children.Add(Line(draft.League+"  ·  "+PriceCheckSettings.ListingLabel(draft.Status)+"  ·  Asking prices"));
        var picker=new ComboBox {Margin=new Thickness(0,2,0,8),MinHeight=30};
        if(variants.Length>1)
        {
            var common=variants.Select(v=>v.Details.AsEnumerable()).Aggregate((a,b)=>a.Intersect(b)).ToArray();
            header.Children.Add(Line("Choose one rule variant. Each search checks only the selected filters."));
            foreach(var v in variants)
            {
                string description=string.Join("  ·  ",v.Details.Except(common));
                picker.Items.Add(new ComboBoxItem {Content=description,ToolTip=description});
            }
            header.Children.Add(picker);
        }
        picker.SelectedIndex=variants.Length>1?0:-1;
        RuleTradeSearch Current()=>variants[Math.Max(0,picker.SelectedIndex)];
        var notes=Line("","Warning");
        header.Children.Add(notes);
        var filters=Line("","PopupText");
        header.Children.Add(new ScrollViewer {Content=filters,MaxHeight=135,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var actions=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,
            Margin=new Thickness(0,8,0,0)};
        DockPanel.SetDock(actions,Dock.Bottom);root.Children.Add(actions);
        var search=DialogLayout.ActionButton("Search");
        search.BorderBrush=ItemPresentation.Ink("Gold");
        var site=DialogLayout.ActionButton("Trade ↗");
        var close=DialogLayout.ActionButton("Close");
        actions.Children.Add(search);actions.Children.Add(site);actions.Children.Add(close);
        var results=new TradePricingPanel(pricing,()=>{},new InspectionPageLayout(InspectionKind.Equipment));
        root.Children.Add(new ScrollViewer {Content=results,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        results.SearchFinished+=(query,result)=>{
            var chosen=Current();
            string variant=variants.Length==1?"":$"Variant {picker.SelectedIndex+1} · "+string.Join(" · ",chosen.Details.Except(
                variants.Select(v=>v.Details.AsEnumerable()).Aggregate((a,b)=>a.Intersect(b))));
            recordResult(query,variant,result);
        };
        int cooldown=0;
        void RefreshActions()
        {
            search.IsEnabled=!results.IsBusy && cooldown==0;
            search.Content=cooldown>0?$"Search ({cooldown}s)":results.IsBusy?"Searching…":"Search";
            site.IsEnabled=!results.IsBusy;
        }
        results.CountdownChanged+=seconds=>{cooldown=seconds;RefreshActions();};
        results.BusyChanged+=RefreshActions;
        void Select()
        {
            results.Clear(preserveCooldown:true);
            var active=Current();
            notes.Text=string.Join("\n",active.Notes);
            notes.Visibility=active.Notes.Length>0?Visibility.Visible:Visibility.Collapsed;
            filters.Text=string.Join("\n",active.Details);
        }
        Select();
        picker.SelectionChanged+=(_,_)=>Select();
        search.Click+=(_,_)=>results.Start(Current().Draft);
        site.Click+=(_,_)=>{if(!results.TryOpenResults())OpenTrade(Current());};
        close.Click+=(_,_)=>Close();
        KeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close();}};
        Closed+=(_,_)=>results.Clear();
        if(!trade && variants.Length==1 && TradeFilters.Build(draft).Warnings.Count==0)
            ContentRendered+=(_,_)=>results.Start(Current().Draft);
        else if(trade)site.BorderBrush=ItemPresentation.Ink("Gold");
    }
}
