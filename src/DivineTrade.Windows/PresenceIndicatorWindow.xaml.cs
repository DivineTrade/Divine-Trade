// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;
using System.Windows.Interop;

namespace DivineTrade.Windows;

public partial class PresenceIndicatorWindow : Window
{
    public PresenceIndicatorWindow() => InitializeComponent();

    internal IntPtr PrepareHandle()
    {
        var handle = new WindowInteropHelper(this).EnsureHandle();
        // Layered + transparent is essential for cross-process click-through;
        // WPF's IsHitTestVisible by itself would still block the game window.
        if (!NativeMethods.MakePassiveOverlay(handle)) return IntPtr.Zero;
        HwndSource.FromHwnd(handle)?.AddHook(WindowMessage);
        return handle;
    }

    private static IntPtr WindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == 0x0084) { handled = true; return new IntPtr(-1); } // WM_NCHITTEST / HTTRANSPARENT
        if (message == 0x0021) { handled = true; return new IntPtr(3); } // WM_MOUSEACTIVATE / MA_NOACTIVATE
        return IntPtr.Zero;
    }
}
