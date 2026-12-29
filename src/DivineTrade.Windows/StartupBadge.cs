// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace DivineTrade.Windows;

internal sealed class StartupBadge : Border
{
    private static readonly string[] Styles = { "Assemble", "Ember", "Stamp", "Fade" };
    private static string Preference => Path.Combine(InspectorSettings.RuntimePath,"startup-style.txt");
    internal static string Read()
    {
        try
        {
            if(File.Exists(Preference) && new FileInfo(Preference).Length<=32 &&
                File.ReadAllText(Preference) is string s && Array.IndexOf(Styles,s)>=0)return s;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { }
        return Styles[0];
    }
    private static DoubleAnimation Move(double from,double to,int ms,int delay=0) =>
        new(from,to,TimeSpan.FromMilliseconds(ms)){BeginTime=TimeSpan.FromMilliseconds(delay),
            EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};

    internal StartupBadge(string style)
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
        var source=new BitmapImage(new Uri("pack://application:,,,/Assets/DivineTrade.png"));
        bool motion=SystemParameters.ClientAreaAnimation;
        int pieces=motion && style=="Assemble"?3:1;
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
        if(style=="Ember")
        {
            var glow=new DropShadowEffect{Color=Colors.DarkOrange,ShadowDepth=0,BlurRadius=24};
            seal.Effect=glow;
            glow.BeginAnimation(DropShadowEffect.OpacityProperty,Move(1,0,1050,250));
            seal.BeginAnimation(OpacityProperty,Move(0,1,580));
        }
        if(style=="Stamp")
        {
            var scale=new ScaleTransform();
            seal.RenderTransform=scale;
            var press=Move(1.42,1,380);
            press.EasingFunction=new BackEase{Amplitude=.42,EasingMode=EasingMode.EaseOut};
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,press);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,press);
        }
        var fade=new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0,TimeSpan.Zero));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1,TimeSpan.FromMilliseconds(style=="Fade"?420:175)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1,TimeSpan.FromMilliseconds(2500)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0,TimeSpan.FromMilliseconds(2740)));
        BeginAnimation(OpacityProperty,fade);
    }

    internal static void Preview()
    {
        var panel=new StackPanel{Margin=DialogLayout.Inset};
        var dialog=new Window{Title="Startup animation",Content=panel,
            SizeToContent=SizeToContent.WidthAndHeight,ResizeMode=ResizeMode.NoResize};
        DialogLayout.Apply(dialog);
        string choice=Read();
        var sample=new ContentControl{Height=90,HorizontalAlignment=HorizontalAlignment.Center};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal};
        panel.Children.Add(sample);panel.Children.Add(buttons);
        var save=new Button{Margin=new Thickness(3)};
        void Play(string style)
        {
            choice=style;sample.Content=new StartupBadge(style);save.Content="Save · "+style;
        }
        foreach(string style in Styles)
        {
            var b=new Button{Content=style,Margin=new Thickness(3),Padding=new Thickness(9,4,9,4)};
            b.Click+=(_,_)=>Play(style);
            buttons.Children.Add(b);
        }
        panel.Children.Add(save);
        save.Click+=(_,_)=>{
            try
            {
                Directory.CreateDirectory(InspectorSettings.RuntimePath);
                File.WriteAllText(Preference,choice);
                dialog.Close();
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
            { MessageBox.Show(dialog,ex.Message,"Cannot save animation"); }
        };
        dialog.Loaded+=(_,_)=>Play(choice);
        dialog.ContentRendered+=(_,_)=>dialog.Activate();
        dialog.ShowDialog();
    }
}
