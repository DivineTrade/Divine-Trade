// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using DivineTrade.Core;

namespace DivineTrade.Windows;

internal static class BrowserLinks
{
    internal static Hyperlink Create(string text,ExternalLink target,Brush brush,string? author=null)
    {
        var link=new Hyperlink(new Run(text)){Foreground=brush,ToolTip=target.Url};
        if(target.Kind==LinkKind.Economy)link.TextDecorations=null;
        link.Click+=(_,e)=>{e.Handled=true;Open(target,author);};
        return link;
    }

    internal static bool Open(ExternalLink target,string? author=null,Window? owner=null)
    {
        MessageBoxResult Show(string text,MessageBoxButton buttons,MessageBoxImage icon,MessageBoxResult fallback) =>
            owner==null ? MessageBox.Show(text,"DivineTrade",buttons,icon,fallback)
                        : MessageBox.Show(owner,text,"DivineTrade",buttons,icon,fallback);

        bool Confirm(ExternalLink link)
        {
            string who=author==null?"":" for "+author;
            if(link.Kind==LinkKind.Proposal && link.Url.Contains("&body="))
                return Show("Open github.com/DivineTrade/Divine-Trade? Opening sends this rule and linked profiles to GitHub and may save them in browser history. The issue becomes public when you submit it.",
                    MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
            string note=link.Kind==LinkKind.Proposal ? "No rule data is sent." :
                "Please verify the URL before opening it. DivineTrade does not verify or endorse external content.";
            return Show($"Open {link.Destination}{who}?\n\n{link.Url}\n\n{note}",
                MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
        }

        var result=target.Open(Confirm,static url=>{
            using var process=Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
        });
        if(result is LinkResult.Blocked or LinkResult.Failed)
            Show(result==LinkResult.Blocked ? $"Blocked an invalid {target.Destination} URL. Check the HTTPS address and website."
                : "Could not open the link. Check your default browser.",MessageBoxButton.OK,MessageBoxImage.Warning,MessageBoxResult.OK);
        return result==LinkResult.Opened;
    }

}
