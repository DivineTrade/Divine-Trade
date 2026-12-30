// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;
using System.Windows.Controls;
using DivineTrade.Core;

namespace DivineTrade.Windows;

internal static class RuleCopy
{
    private static TextBlock Line(Panel HighlightDetails,string text,string brush,double size,int gap)
        {
            var line=new TextBlock {Text=text,Foreground=ItemPresentation.Ink(brush),FontSize=size,
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,gap,0,0)};
            HighlightDetails.Children.Add(line);
            return line;
        }

    internal static void Category(Panel panel,string category)
    {
            var definition=HighlightCategories.Find(category);
            if(definition!=null)
            {
                var caption=CategoryVisual.Caption(definition,15);
                caption.ToolTip=new TextBlock {Text=definition.Info,MaxWidth=290,TextWrapping=TextWrapping.Wrap};
                panel.Children.Add(caption);
                if(definition.Risk is {Length:>0} risk)Line(panel,"⚠ "+risk,"Warning",11.5,6);
            }
    }

    internal static void Text(Panel panel, HighlightMatch match, bool first=true,CraftingItems.Market? market=null,bool preview=false)
    {
                var heading=Line(panel,match.Label,"PopupText",13,first?12:0);
                heading.FontWeight=FontWeights.SemiBold;
                var reason=RuleText.HighlightCopy(match).Reason;
                var (intro,steps)=RuleText.Recipe(reason,match.Category);
                reason=intro;
                if(reason.Length>0 && reason!=match.Label)
                {
                    var main=Line(panel,"","PopupText",12,4);
                    RuleLinks.Render(main,reason,market);
                    if(!string.IsNullOrWhiteSpace(match.Hint) && !match.Hint.StartsWith(reason,StringComparison.Ordinal))
                        main.ToolTip=match.Hint;
                }
                if(steps.Length==0)return;
                var body=new StackPanel();
                Line(body,"You can sell this item as is or try the following craft. Results are not guaranteed.","PopupMuted",12,5);
                var rows=steps.Split('\n',System.StringSplitOptions.TrimEntries|System.StringSplitOptions.RemoveEmptyEntries);
                int number=0;
                foreach(var row in rows)
                {
                    var value=System.Text.RegularExpressions.Regex.Replace(row,@"^\d+[.)]\s*","");
                    var line=new DockPanel {Margin=new Thickness(0,8,0,0)};
                    var index=Line(line,(++number).ToString(),"Gold",13,0);
                    index.Width=24;index.FontWeight=FontWeights.Bold;
                    var text=Line(line,"",value.StartsWith("Optional",System.StringComparison.OrdinalIgnoreCase)?"PopupMuted":"PopupText",12,0);
                    text.LineHeight=19;
                    RuleLinks.Render(text,value,market);
                    body.Children.Add(line);
                }
                panel.Children.Add(new Expander {Header=$"Crafting recipe · {number} "+(number==1?"step":"steps"),
                    Foreground=ItemPresentation.Ink("Gold"),Content=body,IsExpanded=preview,Margin=new Thickness(0,10,0,5)});
    }
    internal static void Credit(Panel panel,RuleCreator? creator)
    {
        if(creator==null || (creator.Name.Length==0 && creator.Credential==null && creator.Links.Count==0))return;
        var caption=Line(panel,"","PopupMuted",11,10);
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
    internal static void Guides(Panel panel,string category,StrategyGuide[] guides)
    {
        if(guides.Length>0)
        {
            Line(panel,category=="s-tier-tablet"?"This tablet may be used in the following farming strategies":"Related guides",
                "PopupText",12,11).FontWeight=FontWeights.SemiBold;
            foreach(var entry in guides)
                Line(panel,"","Gold",11.5,5).Inlines.Add(BrowserLinks.Create("▶ "+entry.Label+" ↗",
                    new ExternalLink(LinkKind.Guide,entry.Url),ItemPresentation.Ink("Gold")));
        }
    }
}
