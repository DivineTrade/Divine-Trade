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
    private readonly TranslateTransform _nudge=new();
    private void StopNudge()=>_nudge.BeginAnimation(TranslateTransform.XProperty,null);
    private void NudgeHit()
    {
        StopNudge();
        if(!SystemParameters.ClientAreaAnimation || HighlightSummary.Visibility!=Visibility.Visible)return;
        var animation=new DoubleAnimation(0,4,TimeSpan.FromMilliseconds(HighlightBurstTimeline.DurationMs*.15)){
            BeginTime=TimeSpan.FromMilliseconds(HighlightBurstTimeline.DurationMs*.4),AutoReverse=true,RepeatBehavior=new RepeatBehavior(2),
            FillBehavior=FillBehavior.Stop,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}
        };
        _nudge.BeginAnimation(TranslateTransform.XProperty,animation);
    }
    private void PlayHighlightFeedback()
    {
        if (!IsVisible || _exiting || _tradeItem is not { } item) return;
        NudgeHit();
        // The highest priority match is the primary
        // highlight. Never queue separate animations or sounds for hybrids.
        var first=HighlightFeedbackGate.Ordered(_highlights).FirstOrDefault(m=>HighlightFeedbackGate.IsCategory(m.Category));
        if (first is null) return;
        // The user explicitly controls this application effect in DivineTrade settings.
        var animated=HighlightFeedbackGate.Animation(_highlights,_priceSettings.HighlightAnimation);
        bool sound=_priceSettings.HighlightSound && _highlightAudio.IsReady && _priceSettings.HighlightVolumePercent>0 &&
            HighlightFeedbackGate.HasAudibleMatch(_highlights);
        if (!_feedbackGate.TryTrigger(item.RawText,first.Category,animated!=null||sound,_priceSettings.HighlightOncePerItem))return;
        if(animated!=null)PlayAnimation(animated);
        if (sound) { _highlightAudio.Stop(); _highlightAudio.Category=animated?.Category; _highlightAudio.Play(); }
    }
    private void PlayAnimation(HighlightMatch match)
    {
        if(TradePanelHost.Content is TradeFilterPanel panel)panel.AnimateMatch(_highlightBurst,match);
        else _highlightBurst.Start(match.Category);
    }
    private void ShowHighlightSummary(string? warning)
    {
        _highlightCloseTimer.Stop();
        HighlightPopup.IsOpen=false;
        var first = HighlightFeedbackGate.Ordered(_highlights).FirstOrDefault();
        HighlightSummary.Visibility=first!=null || warning!=null ? Visibility.Visible:Visibility.Collapsed;
        HighlightDetails.Children.Clear();
        _highlightWarning=warning;
        if (first is null && warning is null) { HighlightSummary.Content=null; return; }
        var title=first is null ? "⚠ Highlight rules" :
            string.Join(" ",_highlights.Matches.Select(m=>HighlightGlyph(m.Category)).Distinct())+" "+HighlightCategory(first.Category) +
            (_highlights.Matches.Count > 1 ? $" +{_highlights.Matches.Count - 1}" : "") + (warning is null ? "" : " ⚠");
        var color=first is null ? ItemPresentation.Ink("Warning") : CategoryVisual.Ink(first);
        var badge=new StackPanel{Orientation=Orientation.Horizontal,RenderTransform=_nudge};
        if(first!=null && HighlightCategories.Find(first.Category) is {} category)
        {
            var image=new Image{Source=CategoryVisual.Artwork(category),
                Width=HighlightArtwork.BadgeSize,Height=HighlightArtwork.BadgeSize,SnapsToDevicePixels=true};
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            badge.Children.Add(image);
        }
        else badge.Children.Add(new TextBlock{Text=first==null?"⚠":HighlightGlyph(first.Category),Foreground=color,FontSize=17,VerticalAlignment=VerticalAlignment.Center});
        badge.Children.Add(new TextBlock{Text=(_highlights.Matches.Count>1?" +"+(_highlights.Matches.Count-1):"")+" ›",
            Foreground=color,VerticalAlignment=VerticalAlignment.Center,FontWeight=FontWeights.Bold});
        HighlightSummary.Content=badge;
        HighlightSummary.Foreground = color;
        HighlightSummary.BorderBrush=color;
        HighlightSummary.ToolTip=null;
        System.Windows.Automation.AutomationProperties.SetName(HighlightSummary,title);
    }
    private static string HighlightCategory(string category)=>HighlightCategories.Find(category)?.Label??"Highlight";
    private static string HighlightGlyph(string category)=>HighlightCategories.Find(category)?.Glyph??"★";
    private string? _highlightWarning;
    private double _slideOrigin;
    private bool _opening;
    private void CompareHighlight(HighlightMatch match)
    {
        if(match.ConditionsJson is not {} conditions || _catalog==null)return;
        try
        {
            using var doc=System.Text.Json.JsonDocument.Parse(conditions);
            var variants=RuleTradeSearch.Create(doc.RootElement,_catalog,_priceSettings.League,_priceSettings.Listing);
            HighlightPopup.IsOpen=false;
            RulePriceWindow.ShowSearch(this,match.Label,variants,_pricing,true,
                (query,variant,result)=>_ruleActivity.Searched(match.Id,conditions,query,variant,result));
        }
        catch(Exception ex) when(ex is InvalidDataException or ArgumentException or InvalidOperationException
            or System.Text.Json.JsonException or NotSupportedException or IOException or OverflowException)
        {
            MessageBox.Show(this,ex.Message,"DivineTrade · Rule Tradelink",MessageBoxButton.OK,MessageBoxImage.Warning);
        }
    }

    private void ShowMatchValues(HighlightMatch match)
    {
        if(match.Details.Count==0)return;
        var grid=new Grid {Margin=new Thickness(0,8,0,0)};
        grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
        grid.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto,MaxWidth=76});
        grid.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto,MaxWidth=91});
        void Row(string label,string item,string rule,bool header=false)
        {
            int row=grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            var values=new[]{label,item,rule};
            for(int col=0;col<3;col++)
            {
                bool actual=!header && col==1;
                var cell=new TextBlock {
                    Text=values[col],TextWrapping=TextWrapping.Wrap,FontSize=header?10:11.5,
                    FontWeight=actual?FontWeights.SemiBold:FontWeights.Normal,
                    Foreground=actual?CategoryVisual.Ink(match):ItemPresentation.Ink(header || col==2?"PopupMuted":"PopupText"),
                    TextAlignment=col==0?TextAlignment.Left:TextAlignment.Right,
                    Margin=new Thickness(col==0?0:10,2,0,2)};
                Grid.SetColumn(cell,col);Grid.SetRow(cell,row);grid.Children.Add(cell);
            }
        }
        Row("Matched condition","Your item","Rule",true);
        foreach(var detail in match.Details)Row(detail.Label,detail.Actual,detail.Required);
        HighlightDetails.Children.Add(grid);
    }

    private void PopulateHighlights()
    {
        if(HighlightDetails.Children.Count!=0)return;
        TextBlock Line(string text,string brush,double size,int gap)
        {
            var line=new TextBlock {Text=text,Foreground=ItemPresentation.Ink(brush),FontSize=size,
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,gap,0,0)};
            HighlightDetails.Children.Add(line);
            return line;
        }
        void Divider()=>HighlightDetails.Children.Add(new Border {Background=ItemPresentation.Ink("Frame"),
            Height=1,Margin=new Thickness(0,12,0,10)});
        void CompareLink(HighlightMatch match)
        {
            if(match.ConditionsJson!=null && _catalog!=null)
            {
                var compare=new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("Open Rule Tradelink →"))
                {Foreground=ItemPresentation.Ink("Gold"),ToolTip="Compare listings using this rule’s filters."};
                compare.Click+=(_,e)=>{e.Handled=true;CompareHighlight(match);};
                Line("","Gold",12,9).Inlines.Add(compare);
            }
        }
        void Credit(RuleCreator? creator)
        {
            if(creator==null || (creator.Name.Length==0 && creator.Credential==null && creator.Links.Count==0))return;
            var caption=Line("","PopupMuted",11,10);
            if(creator.AuthorName is {} author)
            {
                caption.Inlines.Add(new System.Windows.Documents.Run("Contributed by "));
                caption.Inlines.Add(new System.Windows.Documents.Run(author){FontWeight=FontWeights.SemiBold,
                    Foreground=ItemPresentation.Ink("PopupText")});
            }
            if(creator.Credential is {} credential)
                caption.Inlines.Add(new System.Windows.Documents.Run((creator.Name.Length==0?"":" · ")+credential));
            foreach(var social in creator.Links)
            {
                if(!RuleCreator.Allowed(social.Key,social.Value))continue;
                if(caption.Inlines.Count>0)caption.Inlines.Add(new System.Windows.Documents.Run("  "));
                caption.Inlines.Add(BrowserLinks.Create(social.Key+" ↗",
                    new ExternalLink(LinkKind.Creator,social.Value,social.Key),ItemPresentation.Ink("Gold"),creator.AuthorName));
            }
        }
        foreach(var group in HighlightFeedbackGate.Ordered(_highlights).GroupBy(hit=>hit.Category))
        {
            if(HighlightDetails.Children.Count!=0)Divider();
            var definition=HighlightCategories.Find(group.Key);
            if(definition!=null)
            {
                HighlightDetails.Children.Add(CategoryVisual.Caption(definition,15));
                Line(definition.Info,"PopupMuted",12,5);
                if(definition.Risk is {Length:>0} risk)Line("⚠ "+risk,"Warning",11.5,6);
            }
            bool multiple=group.Count()>1;
            var sharedCredit=group.Select(m=>m.Creator?.Id).Distinct().Count()==1;
            bool first=true;
            foreach(var match in group)
            {
                if(!first)Divider();
                var heading=Line("Rule: "+match.Label,"PopupText",13,first?12:0);
                first=false;
                heading.FontWeight=FontWeights.SemiBold;
                var reason=RuleText.HighlightCopy(match).Reason;
                if(reason!=match.Label)
                {
                    var main=Line("","PopupText",12,4);
                    RuleLinks.Render(main,reason);
                    if(!string.IsNullOrWhiteSpace(match.Hint) && !match.Hint.StartsWith(reason,StringComparison.Ordinal))
                        main.ToolTip=match.Hint;
                }
                ShowMatchValues(match);
                if(multiple)CompareLink(match);
                if(!sharedCredit)Credit(match.Creator);
            }
            var guides=StrategyGuide.ForDisplay(group);
            if(guides.Length>0)
            {
                Line(group.Key=="s-tier-tablet"?"This tablet may be used in the following farming strategies":"Related guides",
                    "PopupText",12,11).FontWeight=FontWeights.SemiBold;
                foreach(var entry in guides)
                    Line("","Gold",11.5,5).Inlines.Add(BrowserLinks.Create("▶ "+entry.Label+" ↗",
                        new ExternalLink(LinkKind.Guide,entry.Url),ItemPresentation.Ink("Gold")));
            }
            if(!multiple)CompareLink(group.First());
            if(sharedCredit)Credit(group.First().Creator);
        }
        if(_highlightWarning is {} warning)Line(warning,"Warning",12,HighlightDetails.Children.Count==0?0:10);
    }

    private void HighlightPopupOpened(object? sender,EventArgs e)
    {
        bool left=HighlightClip.PointToScreen(new Point()).X<InspectorRoot.PointToScreen(new Point()).X;
        HighlightFlyout.CornerRadius=left?new CornerRadius(5,0,0,5):new CornerRadius(0,5,5,0);
        _slideOrigin=(left?1:-1)*HighlightClip.Width;
        HighlightSlide.X=_slideOrigin;
        HighlightScroll.ScrollToTop();
        SlideHighlight(true);
    }
    private void SlideHighlight(bool open)
    {
        if(!HighlightPopup.IsOpen)return;
        _opening=open;
        double from=HighlightSlide.X, to=open?0:_slideOrigin;
        HighlightSlide.BeginAnimation(TranslateTransform.XProperty,null);
        HighlightSlide.X=to;
        HighlightClip.Opacity=1;
        if(!SystemParameters.ClientAreaAnimation || Math.Abs(to-from)<1)
        {
            if(!open)HighlightPopup.IsOpen=false;
            return;
        }
        var motion=new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(open?190:145))
        {
            EasingFunction=new CubicEase {EasingMode=open?EasingMode.EaseOut:EasingMode.EaseIn},
            FillBehavior=FillBehavior.Stop
        };
        if(!open)motion.Completed+=(_,_)=>{if(!_opening)HighlightPopup.IsOpen=false;};
        HighlightSlide.BeginAnimation(TranslateTransform.XProperty,motion);
    }
    private void HighlightHoverEnter(object sender, MouseEventArgs e) => OpenHighlight();
    private void OpenHighlight()
    {
        _highlightCloseTimer.Stop();
        _highlightCloseTimer.Interval=TimeSpan.FromSeconds(3);
        StopNudge();
        if(!HighlightSummary.IsVisible)return;
        if(HighlightPopup.IsOpen)
        {
            if(!_opening)SlideHighlight(true);
            return;
        }
        PopulateHighlights();
        HighlightPopup.VerticalOffset=0;
        HighlightPopup.IsOpen=true;
    }
    private void HighlightHoverLeave(object sender, MouseEventArgs e)
    {
        _highlightCloseTimer.Stop();
        _highlightCloseTimer.Start();
    }
    private void HighlightPopupClosed(object? sender, EventArgs e)
    {
        _highlightCloseTimer.Stop();
        HighlightSlide.BeginAnimation(TranslateTransform.XProperty,null);
        HighlightClip.Opacity=0;
    }
    private void HighlightSummaryClick(object sender, RoutedEventArgs e)
    {
        OpenHighlight();
        // Leave enough time to reach a guide or wiki link across the inspector.
        _highlightCloseTimer.Interval=TimeSpan.FromSeconds(3);
    }
}
