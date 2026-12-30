// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Controls;

namespace DivineTrade.Windows;

// Dialogs share chrome and typography. Each view retains its own size, commands and focus behavior.
internal static class DialogLayout
{
    internal static readonly Thickness Inset=new(14);
    internal static void Apply(Window window,bool owned=false,bool activateOnLoad=true)
    {
        window.ShowActivated=true;
        if(activateOnLoad)window.Loaded += OnFirstLoad;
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

    // Activation and z-order are separate. A foreground window in the normal
    // band can still be covered by a borderless game in the topmost band.
    internal static void RequestForeground(Window window,bool fromGame=false)
    {
        if(!window.IsEnabled)return;
        var origin=NativeMethods.GetForegroundWindow();
        window.ShowActivated=true;
        if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;
        if(fromGame)
        {
            window.Deactivated-=ReleaseGameLayer;
            window.Deactivated+=ReleaseGameLayer;
            window.Topmost=true;
        }

        var timer=new DispatcherTimer(DispatcherPriority.Input,window.Dispatcher)
            {Interval=TimeSpan.FromMilliseconds(100)};
        int ticks=0;
        void Stop()
        {
            timer.Stop();
            window.Loaded-=Loaded;
            window.Closed-=Closed;
        }
        void Closed(object? sender,EventArgs e)=>Stop();
        void Loaded(object sender,RoutedEventArgs e)
        {
            window.Loaded-=Loaded;
            timer.Start();
            Attempt();
        }
        void Attempt()
        {
            var handle=new WindowInteropHelper(window).Handle;
            var foreground=NativeMethods.GetForegroundWindow();
            if(!window.IsVisible || !window.IsEnabled || handle==IntPtr.Zero ||
                (foreground!=handle && foreground!=origin && foreground!=IntPtr.Zero))
            {
                Stop();
                if(fromGame)ReleaseGameLayer(window,EventArgs.Empty);
                return;
            }
            if(foreground==handle)
            {
                Stop();
                return;
            }
            // Try during the hotkey gesture, then once modifiers are released.
            // Never chase focus into another application.
            int tick=ticks++;
            if(tick>0 && tick<10 && (NativeMethods.IsKeyDown(NativeMethods.VkControl) ||
                NativeMethods.IsKeyDown(NativeMethods.VkMenu)))return;
            if(tick is 0 or 1 or 3 or 6 or 10)
            {
                NativeMethods.RaiseDialog(handle);
                if(!window.Activate())NativeMethods.SetForegroundWindow(handle);
            }
            if(NativeMethods.GetForegroundWindow()==handle){Stop();return;}
            if(tick<10)return;
            Stop();
            if(fromGame)ReleaseGameLayer(window,EventArgs.Empty);
            NativeMethods.FlashDialog(handle);
        }
        timer.Tick+=(_,_)=>Attempt();
        window.Closed+=Closed;
        if(window.IsVisible)Loaded(window,new RoutedEventArgs());
        else window.Loaded+=Loaded;
    }

    private static void ReleaseGameLayer(object? sender,EventArgs args)
    {
        if(sender is not Window window)return;
        window.Deactivated-=ReleaseGameLayer;
        window.Topmost=false;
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
