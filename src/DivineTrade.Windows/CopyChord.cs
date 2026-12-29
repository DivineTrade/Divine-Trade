// SPDX-License-Identifier: GPL-3.0-only
namespace DivineTrade.Windows;

// Pure policy: never release a modifier already held by the player. A held D
// is not a conflict; the system hotkey has already consumed that shortcut.
internal enum CopyChord { Blocked, ReuseControl, FullChord, ReuseBoth, ReuseAlt }
internal static class CopyChordPolicy
{
    internal static CopyChord Select(bool controlHeld, bool copyKeyHeld,
        bool shiftHeld, bool altHeld, bool windowsHeld, bool pinned = false) =>
        copyKeyHeld || shiftHeld || (altHeld && !pinned) || windowsHeld ? CopyChord.Blocked :
        altHeld ? (controlHeld ? CopyChord.ReuseBoth : CopyChord.ReuseAlt) :
        controlHeld ? CopyChord.ReuseControl : CopyChord.FullChord;
}

internal enum CopyKey { Control, Inspect, C }
internal readonly record struct CopyStroke(CopyKey Key, bool Up);
internal static class CopySequence
{
    internal static CopyStroke[] Build(CopyChord chord, bool releaseInspect)
    {
        if (chord == CopyChord.Blocked) return [];
        var keys = new System.Collections.Generic.List<CopyStroke>();
        // Release only the intercepted shortcut, never an existing movement key.
        if (releaseInspect) keys.Add(new(CopyKey.Inspect, true));
        if (chord is CopyChord.FullChord or CopyChord.ReuseAlt) keys.Add(new(CopyKey.Control, false));
        keys.Add(new(CopyKey.C, false)); keys.Add(new(CopyKey.C, true));
        if (chord is CopyChord.FullChord or CopyChord.ReuseAlt) keys.Add(new(CopyKey.Control, true));
        return keys.ToArray();
    }
    internal static CopyStroke[] Cleanup(CopyStroke[] sequence, int accepted)
    {
        var down = new System.Collections.Generic.List<CopyKey>();
        for (int i = 0; i < System.Math.Clamp(accepted, 0, sequence.Length); i++)
        {
            var stroke = sequence[i];
            if (stroke.Up) down.Remove(stroke.Key); else down.Add(stroke.Key);
        }
        down.Reverse();
        return System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(down, k => new CopyStroke(k, true)));
    }
}

// Only called for the configured inspection key. Never capture an ongoing movement.
internal enum InspectPress { Pass, Consume, Preview, Pinned }
internal sealed class InspectKeyState
{
    internal bool Captured { get; private set; }
    internal InspectPress Update(bool up, bool alreadyDown, bool allowed, bool alt)
    {
        if (Captured)
        {
            if (up) { Captured = false; return InspectPress.Pass; }
            return InspectPress.Consume;
        }
        if (up || alreadyDown || !allowed) return InspectPress.Pass;
        Captured = true;
        return alt ? InspectPress.Pinned : InspectPress.Preview;
    }
}
