// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DivineTrade.Windows;

internal static class HighlightArtwork
{
    internal static readonly Pen Rim=Freeze(new Pen(Brushes.Bisque,.95));
    internal static readonly Brush Stone=Freeze(new SolidColorBrush(Color.FromRgb(28,24,36)));
    internal static T Freeze<T>(T value) where T:Freezable {if(value.CanFreeze)value.Freeze();return value;}
    internal static Geometry Shape(string s)=>Freeze(Geometry.Parse(s));
    internal static readonly Geometry Anvil=Shape("M5,58 H26 V53 H82 L95,58 Q88,70 63,72 L59,82 76,88 V93 H24 V88 L41,82 37,72 Q12,70 5,58 Z");
    internal static readonly Geometry Hammer=Shape("M23,27 L29,20 H60 L67,27 V47 L60,53 H29 L23,47 Z M67,32 H95 V41 H67 Z");
    internal static readonly Geometry Star=Shape("M50,5 L57,28 79,35 57,42 50,65 43,42 21,35 43,28 Z");
    internal static readonly Geometry Diamond=Shape("F0 M50,22 L78,50 50,78 22,50 Z M50,34 L66,50 50,66 34,50 Z");
    internal static readonly Geometry Crack=Shape("M59,3 L48,20 56,28 45,45 54,47 42,75 49,79 40,96 M45,45 L33,47 24,39");
    internal static readonly Geometry Slab=Shape("M17,7 L73,4 86,16 83,46 78,51 83,57 79,91 28,96 13,83 17,68 12,62 Z");
    internal static readonly Geometry Inlay=Shape("M24,15 L70,12 78,21 72,83 30,88 21,79 Z M50,21 L67,49 47,76 31,49 Z M50,33 L57,49 47,62 41,49 Z");
    internal static readonly Lazy<ImageSource> Orb=new(()=>Freeze(new System.Windows.Media.Imaging.BitmapImage(
        new Uri("pack://application:,,,/DivineTrade;component/Assets/OrbOfChance.png"))));
    internal static ImageSource ChanceOrbBadge()=>Orb.Value;
    internal const int BadgeSize=26;
    internal const double MaxBurstSize=146;

    // Category badges and animations use the same artwork in a 100 × 100 logical canvas.
    private static readonly System.Collections.Generic.Dictionary<(string,Color),ImageSource> Images=new();
    // Seven rows of seven transparent cells. Decode only on first use.
    private sealed class Clip(string name)
    {
        private static BitmapImage Load(string path)=>Freeze(new BitmapImage(
            new Uri("pack://application:,,,/DivineTrade;component/Assets/"+path+".png")));
        internal readonly Lazy<ImageSource> Badge=new(()=>Load(name+"Badge"));
        internal readonly Lazy<BitmapSource[]> Frames=new(()=>
        {
            var sheet=Load(name+"Burst");
            var result=new BitmapSource[49];
            for(int i=0;i<result.Length;i++)
                result[i]=Freeze(new CroppedBitmap(sheet,new Int32Rect(i%7*192,i/7*192,192,192)));
            return result;
        });
    }
    private static readonly System.Collections.Generic.Dictionary<string,Clip> Clips=new()
    {
        ["forge"]=new("Forge"),["juice"]=new("Juice"),["crowned"]=new("Crowned"),["cadiro"]=new("Cadiro")
    };
    internal static BitmapSource[]? FramesFor(string motion)=>
        Clips.TryGetValue(motion,out var clip)?clip.Frames.Value:null;
    internal static ImageSource Badge(string icon, Color color)
    {
        if(Clips.TryGetValue(icon,out var clip))return clip.Badge.Value;
        if(icon=="orb")return ChanceOrbBadge();
        if(icon is "vaal" or "mask")return VaalBadge.Value;
        if(Images.TryGetValue((icon,color),out var cached))return cached;
        var artwork=new DrawingGroup();
        var accent=new Pen(new SolidColorBrush(color),4);
        var metal=new LinearGradientBrush(new GradientStopCollection {
            new(Colors.LemonChiffon,0),new(color,.3),new(Color.FromRgb(47,32,28),.53),
            new(color,.77),new(Colors.AntiqueWhite,1)},45);
        using(var dc=artwork.Open())
        {
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,100,100));
            switch(icon)
            {
                case "tablet":
                    dc.DrawGeometry(Stone,accent,Slab);
                    dc.DrawGeometry(null,new Pen(Brushes.Bisque,3),Inlay);
                    break;
                case "anvil":
                    dc.DrawGeometry(metal,Rim,Anvil);
                    dc.DrawGeometry(metal,Rim,Hammer);
                    break;
                case "star":
                    dc.PushTransform(new TranslateTransform(0,14));
                    dc.DrawGeometry(metal,Rim,Star);
                    dc.Pop();
                    break;
                case "links":
                    foreach(int sign in new[]{-1,1})
                    {
                        dc.PushTransform(new TranslateTransform(sign*13,sign*6));
                        dc.DrawGeometry(metal,Rim,Diamond);
                        dc.Pop();
                    }
                    break;
                case "target":
                    dc.DrawEllipse(null,accent,new Point(50,50),32,32);
                    dc.DrawEllipse(Brushes.White,null,new Point(50,50),6,6);
                    for(int i=0;i<4;i++)
                    {
                        dc.PushTransform(new RotateTransform(i*90,50,50));
                        dc.DrawLine(accent,new Point(50,3),new Point(50,32));
                        dc.Pop();
                    }
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(icon));
            }
        }
        return Images[(icon,color)]=Freeze(new DrawingImage(artwork));
    }

    // A single, local image for the badge, rule preview and live inspection.
    internal static readonly Lazy<ImageSource> VaalBadge=new(()=>Freeze(new System.Windows.Media.Imaging.BitmapImage(
        new Uri("pack://application:,,,/DivineTrade;component/Assets/VaalGamba.png"))));

}
