// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace DivineTrade.Windows;

internal sealed class OverlayController(Window window, GameWindowSettings game, InspectionLog log)
{
    private readonly OverlaySession _session = new();
    private Window? _light;
    private IntPtr _lightHandle;
    private void Recenter(object? sender, SizeChangedEventArgs e)
    {
        window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (_light is { IsVisible: true } && window.IsVisible &&
                !NativeMethods.CenterOverGame(_session.Game, Handle, _lightHandle)) RemoveLight();
        }));
    }
    private void RemoveLight()
    {
        window.SizeChanged -= Recenter;
        _light?.Close();
        _light = null;
        _lightHandle = IntPtr.Zero;
    }
    private void ShowLight(IntPtr target)
    {
        _light = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, ShowActivated = false,
            ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize, Topmost = true,
            IsHitTestVisible = true, Focusable = false, Width = 1, Height = 1,
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(22,255,255,255))
        };
        _lightHandle = new WindowInteropHelper(_light).EnsureHandle();
        // The background alone receives outside clicks. Keep it behind the inspector
        // and its popups, and never activate it or forward the press to the game.
        HwndSource.FromHwnd(_lightHandle)!.AddHook(BackdropMessage);
        _light.PreviewMouseDown += (_, e) =>
        {
            e.Handled = true;
            Hide(true);
        };
        _light.Show();
        if (!NativeMethods.CenterOverGame(target, Handle, _lightHandle)) { RemoveLight(); return; }
        window.SizeChanged += Recenter;
    }
    private IntPtr BackdropMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WmMouseActivate = 0x0021, MaNoActivate = 3;
        if (message != WmMouseActivate) return IntPtr.Zero;
        handled = true;
        return new IntPtr(MaNoActivate);
    }

    private DispatcherTimer? _watch;
    private void StopWatching()
    {
        _watch?.Stop();
        _watch = null;
    }
    private static bool Moved(NativeMethods.Point origin) =>
        !NativeMethods.GetCursorPos(out var now) || origin.X != now.X || origin.Y != now.Y;

    public event Action? Hidden;
    public event Action? ActivationDenied;
    private IntPtr Handle => new WindowInteropHelper(window).Handle;
    public void BeginCapture(IntPtr target)
    {
        Hide(false); _session.BeginCapture(target);
    }
    public void CaptureCancelled()
    {
        if (_session.State == OverlayState.Capturing) Hide(false);
    }
    public void ShowItem(IntPtr target, NativeMethods.Point? cursor, bool pinned)
    {
        if (NativeMethods.GetForegroundWindow() != target || !_session.CompleteCapture(target, pinned))
        { Hide(false); return; }
        if (!pinned && (cursor is not { } initial || Moved(initial))) { Hide(false); return; }
        window.WindowState = WindowState.Normal;
        // Only the in-game overlay needs to sit above PoE while capturing an item.
        window.Topmost = true;
        window.ShowActivated = false;
        NativeMethods.FitInspectorToWorkArea(window, cursor);
        // The hover inspector reuses the same HWND as the pinned one.
        InspectorViewport.Fit(window);
        if (pinned) NativeMethods.CenterOverGame(target, Handle, IntPtr.Zero);
        else if (cursor is { } point) NativeMethods.PlaceNearPoint(window, point);
        double width=window.Width, limit=window.MaxHeight;
        if (!window.IsVisible) window.Show();
        NativeMethods.FitInspectorToWorkArea(window, cursor);
        if(width!=window.Width || limit!=window.MaxHeight)
            InspectorViewport.Fit(window);
        window.UpdateLayout();
        if (pinned) ShowLight(target);
        else if (cursor is { } after) NativeMethods.PlaceNearPoint(window, after);
        var foreground = NativeMethods.GetForegroundWindow();
        if (foreground != target && foreground != Handle) { Hide(false); return; }
        if (!pinned)
        {
            var origin = cursor!.Value;
            if (Moved(origin)) { Hide(false); return; }
            var watch = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(8) };
            watch.Tick += (_, _) => { if (_watch == watch && Moved(origin)) Hide(true); };
            _watch = watch;
            watch.Start();
            return;
        }
        // Let PoE receive physical modifier releases before moving focus to WPF.
        // Show the pinned window immediately, even while the player holds Alt.
        if (ModifiersDown())
        {
            long until = Environment.TickCount64 + 1000;
            var wait = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
            wait.Tick += (_, _) =>
            {
                if (_watch != wait) return;
                if (Environment.TickCount64 >= until || NativeMethods.GetForegroundWindow() != target)
                { StopWatching(); return; }
                if (ModifiersDown()) return;
                StopWatching();
                ActivatePinned(target);
            };
            _watch = wait;
            wait.Start();
            return;
        }
        ActivatePinned(target);
    }
    private static bool ModifiersDown() =>
        NativeMethods.IsKeyDown(NativeMethods.VkControl) || NativeMethods.IsKeyDown(NativeMethods.VkMenu);

    private void ActivatePinned(IntPtr target)
    {
        if (_session.State != OverlayState.Interactive || !window.IsVisible) return;
        window.ShowActivated = true;
        window.Activate();
        if (NativeMethods.GetForegroundWindow() == target) NativeMethods.SetForegroundWindow(Handle);
        var foreground = NativeMethods.GetForegroundWindow();
        if (_session.ShouldDismiss(foreground, Handle)) { Hide(false); return; }
        if (foreground == Handle) window.Focus();
        else { log.Write(InspectionEvent.FocusDenied); ActivationDenied?.Invoke(); }
    }
    public void ForegroundChanged()
    {
        if (_session.ShouldDismiss(NativeMethods.GetForegroundWindow(), Handle)) Hide(false);
    }
    public void Hide(bool restore)
    {
        StopWatching(); RemoveLight();
        var target = _session.Game;
        bool returnFocus = restore && _session.ShouldRestore(NativeMethods.GetForegroundWindow(), Handle) && game.IsGameWindow(target);
        _session.Hide();
        if (returnFocus) NativeMethods.SetForegroundWindow(target);
        if (window.IsVisible) { window.Hide(); log.Write(InspectionEvent.InspectorHidden); }
        window.Topmost=false;
        window.MinHeight=0;
        Hidden?.Invoke();
    }
    public void OpenManual()
    {
        StopWatching(); RemoveLight();
        window.Topmost=false;
        _session.OpenManual(); window.ShowActivated = true; window.WindowState = WindowState.Normal;
        NativeMethods.FitInspectorToWorkArea(window,null);
        InspectorViewport.Fit(window);
        if (!window.IsVisible) window.Show();
        DialogLayout.ActivateOnce(window);
    }
}
