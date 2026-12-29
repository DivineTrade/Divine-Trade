// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using DivineTrade.Core;
using static DivineTrade.Windows.HighlightArtwork;

namespace DivineTrade.Windows;

// One non-interactive surface and one clock. Geometry is shared across frames.
internal sealed class HighlightBurstLayer : FrameworkElement
{
    private readonly HighlightBurstTimeline _clock=new();
    private ImageSource? _image;
    private ImageSource[]? _frames;
    private string _motion="pulse";
    private double? _roll;
    private Point[] _targets=[];
    private Brush _glow=Brushes.Gold;
    private Pen _accent=new(Brushes.Gold,2);
    public HighlightBurstLayer()
    {
        IsHitTestVisible=false; Focusable=false; ClipToBounds=true;
        RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
        System.Windows.Controls.Panel.SetZIndex(this,10000);
        Visibility=Visibility.Hidden;
        Unloaded+=(_,_)=>Stop();
    }
    public void Warm() { _ = ChanceOrbBadge(); _ = VaalBadge.Value; }
    public void Start(string category,double? roll=null,Point[]? targets=null)
    {
        Stop();
        if(HighlightCategories.Find(category) is not {} def)return;
        _motion=def.Motion; _roll=roll; _targets=targets??[];
        var color=CategoryVisual.Accent(def);
        _image=CategoryVisual.Artwork(def);
        _frames=FramesFor(_motion);
        _glow=Freeze(new RadialGradientBrush(Color.FromArgb(172,color.R,color.G,color.B),Colors.Transparent));
        _accent=Freeze(new Pen(new SolidColorBrush(color),2));
        _clock.Arm(Environment.TickCount64);
        Visibility=Visibility.Visible;
        CompositionTarget.Rendering+=Frame;
        InvalidateVisual();
    }
    public void Stop()
    {
        CompositionTarget.Rendering-=Frame;
        Visibility=Visibility.Hidden; _clock.Reset(); _image=null; _frames=null; _targets=[];
    }
    private void Frame(object? sender,EventArgs e)
    {
        if(_clock.IsExpired(Environment.TickCount64))Stop();
        else if(IsVisible)InvalidateVisual();
    }
    private static double C(double x)=>Math.Clamp(x,0,1);
    private static double Ease(double x)=>1-Math.Pow(1-C(x),3);
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if(_image==null || ActualWidth<8 || ActualHeight<8 || !_clock.TryFrame(Environment.TickCount64,out var ms))return;
        double t=HighlightBurstTimeline.Progress(ms);
        double size=Math.Min(MaxBurstSize,Math.Min(ActualWidth*.53,ActualHeight*.67));
        var center=new Point(ActualWidth/2,ActualHeight*.48);
        dc.PushOpacity(HighlightBurstTimeline.Opacity(t));
        if(_motion is "join" or "cadiro" or "focus")
        {
            // Optional row accents never reposition or resize the shared emblem.
            var visible=_targets.Where(p=>p.X>=10 && p.X<ActualWidth-10 && p.Y>=32 && p.Y<ActualHeight-20).ToArray();
            if((_motion is "join" or "cadiro") && visible.Length>=2)
                dc.DrawLine(_accent,visible[0],visible[0]+(visible[^1]-visible[0])*Ease(t/.5));
            foreach(var pos in visible)dc.DrawEllipse(_glow,Rim,pos,6,6);
        }
        dc.PushTransform(new MatrixTransform(size/100,0,0,size/100,center.X-size/2,center.Y-size/2));
        dc.DrawEllipse(_glow,null,new Point(50,50),68,68);
        DrawMotion(dc,_image,t);
        dc.Pop();dc.Pop();
    }

    private void DrawMotion(DrawingContext dc,ImageSource image,double t)
    {
        if(_frames is {} frames)
        {
            int frame=Math.Min(frames.Length-1,(int)(t*frames.Length));
            dc.DrawImage(frames[frame],new Rect(0,0,100,100));
            if(_motion=="crowned" && _roll is double fraction)
                DrawRoll(dc,t,fraction);
            return;
        }
        void Draw()=>dc.DrawImage(image,new Rect(2,2,96,96));
        double enter=Ease(t/.36);
        double impact=Math.Sin(Math.PI*C((t-.3)/.19));
        switch(_motion)
        {
            case "assemble":
            case "join":
                bool join=_motion=="join";
                int height=join?100:50;
                for(int i=0;i<(join?2:4);i++)
                {
                    double distance=(1-Ease((t-i*.07)/.37))*35;
                    dc.PushTransform(new TranslateTransform(i%2==0?-distance:distance,join?0:i<2?-distance:distance));
                    dc.PushClip(new RectangleGeometry(new Rect(i%2*50,i/2*height,50,height)));
                    Draw();
                    dc.Pop();dc.Pop();
                }
                break;
            case "spin":
            case "roll":
                dc.PushTransform(new RotateTransform((_motion=="spin"?-300:120)*(1-Ease(t/.65)),50,50));
                Draw();dc.Pop();
                if(_motion=="roll" && _roll is double roll)DrawRoll(dc,t,roll);
                if(_motion=="spin")
                {
                    double shine=1-Math.Abs(C((t-.22)/.48)*2-1);
                    dc.DrawEllipse(Brushes.White,null,new Point(28+46*Ease((t-.22)/.48),28),3*shine,10*shine);
                }
                break;
            case "strike":
            case "shatter":
                dc.PushTransform(new TranslateTransform(0,-49*(1-enter)+3*impact));
                dc.PushTransform(new RotateTransform(-32*(1-enter)+Math.Sin(t*48)*impact*5,50,50));
                Draw();
                if(_motion=="shatter" && t>.34)
                {
                    dc.PushClip(new RectangleGeometry(new Rect(0,0,100,100*Ease((t-.34)/.25))));
                    dc.DrawGeometry(null,_accent,Crack);dc.DrawGeometry(null,Rim,Crack);dc.Pop();
                }
                dc.Pop();dc.Pop();
                if(t>.32)
                {
                    double pulse=C((t-.32)/.54);
                    dc.PushOpacity(1-pulse);
                    double radius=42+36*Ease(pulse);
                    dc.DrawEllipse(null,_accent,new Point(50,50),radius,radius);
                    dc.Pop();
                    Sparks(dc,new Point(50,65),pulse);
                }
                break;
            default:
                double scale=_motion=="focus"?1+.45*(1-enter):1+.1*Math.Sin(Math.PI*t*2);
                dc.PushTransform(new ScaleTransform(scale,scale,50,50));
                Draw();dc.Pop();
                break;
        }
    }
    private void DrawRoll(DrawingContext dc,double t,double roll)
    {
        double x=10+80*C(roll)*Ease(t/.55);
        dc.DrawRoundedRectangle(Stone,Rim,new Rect(9,88,82,6),2,2);
        dc.DrawRectangle(_accent.Brush,null,new Rect(10,89,x-10,4));
        dc.DrawEllipse(Brushes.White,null,new Point(x,91),2.6,2.6);
    }
    private void Sparks(DrawingContext dc,Point origin,double t)
    {
        dc.PushOpacity(1-t);
        for(int i=0;i<16;i++)
        {
            double x=(i%2==0?1:-1)*(25+i*2);
            var p=origin+new Vector(x*t,-(23+i%5*11)*t+45*t*t);
            dc.DrawLine(Rim,p,p+new Vector(x*.09,2*t-1));
        }
        dc.Pop();
    }
}
