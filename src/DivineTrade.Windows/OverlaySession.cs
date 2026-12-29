// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace DivineTrade.Windows;

internal enum OverlayState { Hidden, Capturing, Manual, Preview, Interactive }

// Pure state machine: window handles are tokens only. No WPF, P/Invoke or game data.
internal sealed class OverlaySession
{
    public OverlayState State { get; private set; }
    public IntPtr Game { get; private set; }
    public bool ReceivedFocus { get; private set; }
    public void BeginCapture(IntPtr game) { State = OverlayState.Capturing; Game = game; ReceivedFocus = false; }
    public bool CompleteCapture(IntPtr game, bool interactive)
    {
        if (State != OverlayState.Capturing || Game != game || game == IntPtr.Zero) return false;
        State = interactive ? OverlayState.Interactive : OverlayState.Preview;
        return true;
    }
    public void OpenManual() { Hide(); State = OverlayState.Manual; }
    public void Hide() { State = OverlayState.Hidden; Game = IntPtr.Zero; ReceivedFocus = false; }
    public bool ShouldDismiss(IntPtr foreground, IntPtr inspector)
    {
        if (State is not (OverlayState.Preview or OverlayState.Interactive)) return false;
        if (foreground == inspector) { ReceivedFocus = true; State = OverlayState.Interactive; return false; }
        return foreground != Game;
    }
    public bool ShouldRestore(IntPtr foreground, IntPtr inspector) =>
        State == OverlayState.Interactive && Game != IntPtr.Zero && foreground == inspector;
}
