// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace DivineTrade.Windows;

internal readonly record struct ScreenBounds(int Left, int Top, int Right, int Bottom);
internal readonly record struct PresencePlacement(int X, int Y, int Size, int Width=0);

// Physical screen pixels, independent of WPF and Win32 for regression tests.
internal static class PresenceLayout
{
    internal static (int X, int Y) Center(ScreenBounds view, int width, int height) =>
        (view.Left + Math.Max(0, view.Right - view.Left - width) / 2,
         view.Top + Math.Max(0, view.Bottom - view.Top - height) / 2);

    internal static (int X,int Y) Inspector(ScreenBounds view,int width,int height) =>
        (Center(view,width,height).X,view.Top+Math.Clamp((view.Bottom-view.Top)/12,0,Math.Max(0,view.Bottom-view.Top-height)));

    internal static PresencePlacement? Startup(ScreenBounds client,ScreenBounds monitor,uint dpi)
    {
        int left=Math.Max(client.Left,monitor.Left),top=Math.Max(client.Top,monitor.Top);
        int w=Math.Min(client.Right,monitor.Right)-left,h=Math.Min(client.Bottom,monitor.Bottom)-top;
        int width=(int)Math.Round(300*dpi/96d),height=(int)Math.Round(80*dpi/96d);
        if(dpi==0 || w<width || h-h/5<height)return null;
        return new(left+(w-width)/2,top+h-h/5-height,height,width);
    }

    public static bool IsActive(IntPtr game, IntPtr foreground) => game != IntPtr.Zero && game == foreground;

    public static PresencePlacement? Place(ScreenBounds client, ScreenBounds monitor, uint dpi)
    {
        if (dpi == 0) return null;
        int left = Math.Max(client.Left, monitor.Left), top = Math.Max(client.Top, monitor.Top);
        int right = Math.Min(client.Right, monitor.Right), bottom = Math.Min(client.Bottom, monitor.Bottom);
        int size = (int)Math.Round(32 * (dpi / 96.0));
        int margin = (int)Math.Round(12 * (dpi / 96.0));
        if (size <= 0 || (long)right - left < size + 2L * margin || (long)bottom - top < size + 2L * margin)
            return null;
        return new(right - margin - size, top + margin, size);
    }
}
