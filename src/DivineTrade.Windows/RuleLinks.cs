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
    internal static bool Render(TextBlock view,string text)
    {
        view.Inlines.Clear();
        bool showPreview=false;
        foreach(var part in RuleText.ParseLinks(text))
        {
            if(part.Url is {} url)
                view.Inlines.Add(BrowserLinks.Create(part.Text,new ExternalLink(LinkKind.Wiki,url),Brushes.LightSkyBlue));
            else
                view.Inlines.Add(new Run(part.Text));
            if(part.Blocked)
                view.Inlines.Add(new Run(" ⚠ Invalid PoE2 Wiki link")
                    {Foreground=Brushes.Orange,ToolTip="Use https://www.poe2wiki.net/wiki/Article_name"});
            showPreview|=part.Blocked || part.Url!=null;
        }
        return showPreview;
    }
}
