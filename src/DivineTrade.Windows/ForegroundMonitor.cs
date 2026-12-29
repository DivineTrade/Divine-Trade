// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows.Threading;

namespace DivineTrade.Windows;

// The native out-of-context callback arrives on the installing dispatcher thread.
// Coalesce notifications outside the native callback to avoid reentrant UI work.
internal sealed class ForegroundMonitor : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly NativeMethods.WinEventProc _callback;
    private readonly DispatcherTimer _fallback = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private IntPtr _hook;
    private bool _queued, _disposed;
    public event Action? Changed;
    internal ForegroundMonitor(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _callback = OnNativeEvent;
        _fallback.Tick += OnFallback;
    }
    internal void Start()
    {
        _hook = NativeMethods.SetWinEventHook(NativeMethods.EventSystemForeground,
            NativeMethods.EventSystemForeground, IntPtr.Zero, _callback, 0, 0, 0);
        if (_hook == IntPtr.Zero) _fallback.Start();
    }
    private void OnFallback(object? sender, EventArgs e) => Changed?.Invoke();
    private void OnNativeEvent(IntPtr hook, uint type, IntPtr hwnd, int obj, int child, uint thread, uint time)
    {
        if (_disposed || _queued) return;
        _queued = true;
        _dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            _queued = false;
            if (!_disposed) Changed?.Invoke();
        }));
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _fallback.Stop(); _fallback.Tick -= OnFallback;
        if (_hook != IntPtr.Zero) { NativeMethods.UnhookWinEvent(_hook); _hook = IntPtr.Zero; }
    }
}
