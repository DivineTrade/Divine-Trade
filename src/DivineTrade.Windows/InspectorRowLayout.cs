// SPDX-License-Identifier: GPL-3.0-only
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DivineTrade.Windows;

// Shared grid geometry: equipment properties and stat modifiers must have
// identical checkboxes, label starts and numeric columns at every DPI.
internal static class InspectorRowLayout
{
    internal const double LabelStart = 27;
    internal const double TagWidth = 34;

    internal const double LabelSize=12;
    internal const double CaptionSize=11;
    internal const double HeadingSize=10;

    internal static void ApplyLabel(TextBlock label,bool expanded)
    {
        label.TextWrapping=expanded?TextWrapping.Wrap:TextWrapping.NoWrap;
        label.TextTrimming=expanded?TextTrimming.None:TextTrimming.CharacterEllipsis;
    }

    internal static Border Divider() => new()
    {
        Height=1,Background=(Brush)Application.Current.FindResource("Rule"),Margin=new Thickness(0,3,0,4)
    };

    internal static Grid Create(bool hasPriceCurrency = false)
    {
        var grid = new Grid { MinHeight = 28 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(23) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (hasPriceCurrency)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
        return grid;
    }

    internal static Border Wrap(Grid grid, Brush? background = null) =>
        new() { Padding = new Thickness(4, 3, 4, 3), Child = grid, Background = background };

    internal static void Numeric(TextBox box)
    {
        box.Width = double.NaN;
        box.HorizontalAlignment = HorizontalAlignment.Stretch;
        box.VerticalAlignment = VerticalAlignment.Center;
        box.Height = double.NaN;
        box.MinHeight = 30;
        box.Padding = new Thickness(4, 1, 4, 1);
        box.VerticalContentAlignment = VerticalAlignment.Center;
        box.FontSize = 12;
        box.Margin = new Thickness(1, 0, 1, 0);
        box.TextAlignment = TextAlignment.Center;
    }
}
