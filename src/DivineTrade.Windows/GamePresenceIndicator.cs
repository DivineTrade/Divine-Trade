// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows.Threading;

namespace DivineTrade.Windows;

// Reuses the existing validated foreground target. The low-frequency timer
// only follows geometry while that game is active; no idle process polling.
internal sealed class GamePresenceIndicator : IDisposable
{
    private readonly DispatcherTimer _geometryTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Action<string> _notify;
    private PresenceIndicatorWindow? _window;
    private IntPtr _handle, _game;
    private object? _normalIcon;
    private bool _announced;
    private long _until;
    private bool _disposed, _unavailable, _closed;

    public GamePresenceIndicator(Action<string> notify)
    {
        _notify = notify;
        _geometryTimer.Tick += OnTick;
    }

    public void Refresh(IntPtr game)
    {
        if (_disposed || _unavailable) return;
        _game = game;
        Update();
        if (PresenceLayout.IsActive(_game, NativeMethods.GetForegroundWindow()) && !_unavailable)
            _geometryTimer.Start();
        else _geometryTimer.Stop();
    }

    private void OnTick(object? sender, EventArgs e) => Update();

    private void Update()
    {
        if (_disposed || _unavailable) return;
        if (!PresenceLayout.IsActive(_game, NativeMethods.GetForegroundWindow()))
        {
            _geometryTimer.Stop(); Hide(); return;
        }
        bool starting=(!_announced || _until>Environment.TickCount64);
        if(!NativeMethods.TryGetPresencePlacement(_game,out var placement,starting))
        {
            if(!starting || !NativeMethods.TryGetPresencePlacement(_game,out placement)){Hide();return;}
            starting=false;
        }
        if (_window is null)
        {
            var window = new PresenceIndicatorWindow();
            _window = window;
            window.Closed += (_, _) => { _closed = true; _geometryTimer.Stop(); };
            _handle = window.PrepareHandle();
            if (_handle == IntPtr.Zero)
            {
                _unavailable = true; _geometryTimer.Stop(); window.Close();
                _notify("Running indicator unavailable: could not initialize a passive overlay. Inspector remains available.");
                return;
            }
        }
        if (_closed) return;
        if(starting && !_announced)
        {
            _normalIcon=_window.Content;
            _window.Width=300; _window.Height=80;
            _window.Content=new StartupBadge(StartupBadge.Read());
            _announced=true;
            _until=Environment.TickCount64+2750;
        }
        else if(!starting)RestoreIcon();
        if (!NativeMethods.PlacePresenceWindow(_handle, placement)) { Hide(); return; }
        if (!_window.IsVisible)
        {
            // Recheck immediately before the non-activating show.
            if (!PresenceLayout.IsActive(_game, NativeMethods.GetForegroundWindow())) { Hide(); return; }
            _window.Show();
            if (!NativeMethods.PlacePresenceWindow(_handle, placement) || !PresenceLayout.IsActive(_game, NativeMethods.GetForegroundWindow())) Hide();
        }
    }

    private void RestoreIcon()
    {
        if(_normalIcon==null || _window==null || _closed)return;
        _until=0;
        _window.Content=_normalIcon;
        _normalIcon=null;
        _window.Width=_window.Height=32;
    }

    private void Hide()
    {
        if (!_closed && _window is { IsVisible: true }) _window.Hide();
        RestoreIcon();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _geometryTimer.Stop(); _geometryTimer.Tick -= OnTick;
        if (!_closed) _window?.Close();
        _window = null; _handle = IntPtr.Zero; _game = IntPtr.Zero;
    }
}
