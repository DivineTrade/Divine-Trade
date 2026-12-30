// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using DivineTrade.Core;

namespace DivineTrade.Windows;

internal static class RuleLinks
{
    internal static bool Render(TextBlock view,string text,CraftingItems.Market? market=null)
    {
        view.Inlines.Clear();
        bool showPreview=false;
        bool first=true;
        foreach(var line in RuleText.EditorLines(text).Split('\n'))
        {
            if(!first)view.Inlines.Add(new LineBreak());
            first=false;
            var number=System.Text.RegularExpressions.Regex.Match(line,@"^\d{1,2}\. ");
            if(number.Success)view.Inlines.Add(new Run(number.Value){Foreground=ItemPresentation.Ink("Gold"),FontWeight=FontWeights.Bold});
            RenderLine(line[number.Length..]);
        }
        return showPreview;

        void RenderLine(string value)
        {
        foreach(var part in RuleText.ParseLinks(value))
        {
            if(part.Url is {} url)
                view.Inlines.Add(BrowserLinks.Create(part.Text,new ExternalLink(LinkKind.Wiki,url),Brushes.LightSkyBlue));
            else
                CraftingItems.Append(view,part.Text,market);
            if(part.Blocked)
                view.Inlines.Add(new Run(" ⚠ Invalid PoE2 Wiki link")
                    {Foreground=Brushes.Orange,ToolTip="Use https://www.poe2wiki.net/wiki/Article_name"});
            showPreview|=part.Blocked || part.Url!=null;
        }
        }
    }
}
