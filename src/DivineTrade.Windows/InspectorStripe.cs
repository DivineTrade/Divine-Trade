// SPDX-License-Identifier: GPL-3.0-only
using System.Windows;
using System.Windows.Media;

namespace DivineTrade.Windows;

// Only visible rows advance the band index. Using the same resources for
// item stats, advanced fields and results keeps the existing warm palette.
internal static class InspectorStripe
{
    internal static Brush BrushFor(int visibleIndex) =>
        (Brush)Application.Current.FindResource(visibleIndex % 2 == 0 ? "InspectorRowEven" : "InspectorRowOdd");
}
