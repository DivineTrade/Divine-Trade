// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;

namespace DivineTrade.Windows;

// Measure content independently of the reused HWND's last viewport height.
// With a finite measure of a ScrollViewer, its desired height can be its old
// viewport rather than the height of the modifier list. Use natural height,
// then cap the final window so the scroll viewer owns overflow.
internal static class InspectorViewport
{
    internal static void Fit(Window window)
    {
        if(window.Content is not FrameworkElement root || !double.IsFinite(window.Width) || window.Width<=0)return;
        root.InvalidateMeasure();
        root.Measure(new Size(window.Width,double.PositiveInfinity));
        double height=Math.Max(1,Math.Min(window.MaxHeight,Math.Ceiling(root.DesiredSize.Height)));
        window.MinHeight=0;
        // An explicitly sized first frame also works when the window was hidden
        // or previously showed only the empty inspector header.
        window.SizeToContent=SizeToContent.Manual;
        if(!double.IsFinite(window.Height)||Math.Abs(window.Height-height)>.5)
            window.Height=height;
        root.InvalidateMeasure();
    }
}
