// SPDX-License-Identifier: GPL-3.0-only
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DivineTrade.Core;

namespace DivineTrade.Windows;

internal static class CategoryVisual
{
    internal static Color Accent(HighlightCategoryDefinition def)=>(Color)ColorConverter.ConvertFromString(def.Color);
    internal static ImageSource Artwork(HighlightCategoryDefinition def)=>HighlightArtwork.Badge(def.Icon,Accent(def));
    internal static Brush Ink(HighlightMatch match)=>ItemPresentation.HighlightInk(
        HighlightCategories.Find(match.Category)?.Color??match.Color);

    internal static FrameworkElement Caption(HighlightCategoryDefinition def,double size)
    {
        var row=new DockPanel();
        var image=new Image { Source=Artwork(def),Width=size+7,Height=size+7,Margin=new Thickness(0,0,7,0) };
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
        row.Children.Add(image);
        row.Children.Add(new TextBlock {Text=def.Label,FontSize=size,Foreground=ItemPresentation.HighlightInk(def.Color),
            VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis});
        return row;
    }
}
