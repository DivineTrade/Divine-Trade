// SPDX-License-Identifier: GPL-3.0-only
namespace DivineTrade.Core;

// Do not spend animation time while WPF is still showing/sizing the overlay.
// Monotonic time is supplied by the UI; this policy has no WPF dependency.
public sealed class HighlightBurstTimeline
{
    public const int DurationMs = 2100;
    public const int FractureMs = 365;
    public const int MaxWaitForFrameMs = 2500;
    private long? _armedAt;
    private long? _firstFrameAt;

    public static double Progress(double elapsed) => Math.Clamp(elapsed/DurationMs,0,1);
    public static double Opacity(double t) => Math.Clamp(Math.Min(t/.08,(1-t)/.32),0,1);

    public void Arm(long now) { _armedAt = now; _firstFrameAt = null; }
    public void Reset() { _armedAt = _firstFrameAt = null; }
    public bool IsExpired(long now) => _armedAt is not long armed ||
        (_firstFrameAt is long first ? now - first >= DurationMs : now - armed >= MaxWaitForFrameMs);

    // Call only from OnRender once the visible layer has a real render size.
    public bool TryFrame(long now, out double elapsed)
    {
        elapsed = 0;
        if (IsExpired(now)) return false;
        _firstFrameAt ??= now;
        elapsed = Math.Max(0, now - _firstFrameAt.Value);
        return true;
    }
}
