// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace DivineTrade.Windows;

internal sealed class StartupBadge : Border
{
    private static DoubleAnimation Move(double from,double to,int ms,int delay=0) =>
        new(from,to,TimeSpan.FromMilliseconds(ms)){BeginTime=TimeSpan.FromMilliseconds(delay),
            EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};

    internal StartupBadge()
    {
        Width=290; Height=72; CornerRadius=new CornerRadius(8);
        Background=new SolidColorBrush(Color.FromArgb(245,20,19,16));
        BorderBrush=new SolidColorBrush(Color.FromRgb(139,113,62)); BorderThickness=new Thickness(1);
        var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        Child=row;
        var seal=new Grid{Width=54,Height=54,Margin=new Thickness(12,0,14,0),RenderTransformOrigin=new Point(.5,.5)};
        row.Children.Add(seal);
        var copy=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        row.Children.Add(copy);
        copy.Children.Add(new TextBlock{Text="DivineTrade",FontSize=18,FontWeight=FontWeights.SemiBold,
            Foreground=new SolidColorBrush(Color.FromRgb(243,208,132))});
        copy.Children.Add(new TextBlock{Text="Ready in the background",FontSize=13,Foreground=Brushes.WhiteSmoke});
        var source=new BitmapImage(new Uri("pack://application:,,,/DivineTrade;component/Assets/DivineTrade.png"));
        bool motion=SystemParameters.ClientAreaAnimation;
        int pieces=motion?3:1;
        for(int i=0;i<pieces;i++)
        {
            var image=new Image{Source=source,Width=54,Height=54};
            seal.Children.Add(image);
            if(pieces==1)break;
            image.Clip=new RectangleGeometry(new Rect(18*i,0,18,54));
            var slide=new TranslateTransform();
            image.RenderTransform=slide;
            slide.BeginAnimation(TranslateTransform.XProperty,Move((i-1)*13,0,420));
            slide.BeginAnimation(TranslateTransform.YProperty,Move(i==1?-18:16,0,470));
        }
        if(!motion)return;
        var fade=new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0,TimeSpan.Zero));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1,TimeSpan.FromMilliseconds(175)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1,TimeSpan.FromMilliseconds(2500)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0,TimeSpan.FromMilliseconds(2740)));
        BeginAnimation(OpacityProperty,fade);
    }
}
