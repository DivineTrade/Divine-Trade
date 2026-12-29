// SPDX-License-Identifier: GPL-3.0-only
using System.Windows;
using System.Windows.Controls;

namespace DivineTrade.Windows;

// Dialogs share chrome and typography. Each view retains its own size, commands and focus behavior.
internal static class DialogLayout
{
    internal static readonly Thickness Inset=new(14);
    internal static void Apply(Window window,bool owned=false)
    {
        window.ShowActivated=true;
        window.Loaded += OnFirstLoad;
        window.SetResourceReference(Control.BackgroundProperty,"Surface");
        window.SetResourceReference(Control.ForegroundProperty,"PopupText");
        window.SetResourceReference(Control.FontFamilyProperty,"GameFont");
        window.FontSize=13;
        window.WindowStartupLocation=owned?WindowStartupLocation.CenterOwner:WindowStartupLocation.CenterScreen;
        if(owned)window.ShowInTaskbar=false;
    }

    private static void OnFirstLoad(object sender, RoutedEventArgs args)
    {
        var window=(Window)sender;
        window.Loaded-=OnFirstLoad;
        ActivateOnce(window);
    }

    internal static void ActivateOnce(Window window)
    {
        if (!window.IsVisible || !window.IsEnabled) return;
        if (window.WindowState==WindowState.Minimized) window.WindowState=WindowState.Normal;
        if (window.IsActive || window.Activate()) return;
        // A hotkey or tray callback can originate outside the active WPF window.
        // Make one foreground request without pinning or retrying after focus changes.
        NativeMethods.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(window).Handle);
    }

    internal static TextBlock Heading(string text)
    {
        var title=new TextBlock {Text=text,FontSize=17,FontWeight=FontWeights.SemiBold,
            TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};
        title.SetResourceReference(TextBlock.ForegroundProperty,"Gold");
        return title;
    }

    internal static Button ActionButton(string caption)
    {
        var button=new Button{Content=caption,Margin=new Thickness(0,0,5,4),MinHeight=27};
        button.SetResourceReference(FrameworkElement.StyleProperty,"InspectorButton");
        return button;
    }
}
