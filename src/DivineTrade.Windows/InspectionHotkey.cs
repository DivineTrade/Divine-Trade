// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Windows.Interop;
using System.Windows.Threading;

namespace DivineTrade.Windows;

// Owns Windows hotkey registration and the bounded, one-copy clipboard transaction.
// No clipboard polling while idle, no game memory access, no network requests.
internal sealed class InspectionHotkey : IDisposable
{
    private delegate IntPtr KeyboardProc(int code, IntPtr message, IntPtr data);
    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW")]
    private static extern IntPtr GetModuleHandle(IntPtr name);
    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW")]
    private static extern IntPtr InstallHook(int type, KeyboardProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    private readonly KeyboardProc _keyboard;
    private readonly InspectKeyState _key = new();
    private IntPtr _hook;
    private bool _pinned;
    private const int RulesId=4;
    private bool _rulesRegistered;
    public event Action? RulesRequested;
    private const int HideoutId = 2, ExitId = 3;
    private ChatHotkeySettings _chat = ChatHotkeySettings.Disabled;
    private readonly Dictionary<int, ChatAction> _registeredChat = new();
    private readonly HwndSource _source;
    private readonly GameWindowSettings _game;
    private readonly ForegroundMonitor _foreground;
    private readonly InspectorSettings _settings;
    private readonly InspectionLog _log;
    private NativeMethods.Point? _cursor;
    private readonly DispatcherTimer _captureTimer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
    private IntPtr _lastForeground, _target;
    private uint _targetPid, _baseline;
    private long _deadline;
    private bool _disposed, _listening, _processing;
    private long _startedAt, _copyAt;
    internal IntPtr ActiveGameWindow { get; private set; }
    public event Action<CaptureTiming>? TimingMeasured;
    public event Action? ForegroundChanged;
    public event Action<IntPtr>? CaptureStarted;
    public event Action? CaptureCancelled;
    public event Func<string, IntPtr, NativeMethods.Point?, bool, CaptureOutcome>? ItemReceived;
    public event Action<string>? Failed;

    public InspectionHotkey(HwndSource source, GameWindowSettings game, InspectorSettings settings, InspectionLog log)
    {
        _keyboard = OnKey;
        _source = source; _game = game; _settings = settings; _log = log;
        _source.AddHook(WindowMessage);
        _foreground = new ForegroundMonitor(source.Dispatcher);
        _foreground.Changed += OnForegroundChanged;
        _captureTimer.Tick += CaptureTick;
    }
    public void Start()
    {
        _chat = ChatHotkeySettings.Load(out var warning);
        if (warning is not null) Failed?.Invoke(warning);
        _listening = ClipboardTextReader.AddClipboardFormatListener(_source.Handle);
        if (!_listening) _log.Write(InspectionEvent.ClipboardListenerUnavailable);
        _foreground.Start(); RefreshRegistration();
    }
    private void OnForegroundChanged() { RefreshRegistration(); ForegroundChanged?.Invoke(); }
    private void RefreshRegistration()
    {
        var foreground = NativeMethods.GetForegroundWindow();
        if (foreground == _lastForeground) return;
        _lastForeground = foreground;
        if (_captureTimer.IsEnabled && foreground != _target) CancelCapture(InspectionEvent.FocusChanged);
        bool inGame = _game.IsGameWindow(foreground);
        ActiveGameWindow = inGame ? foreground : IntPtr.Zero;
        if (!inGame) { UnregisterChat(); Unregister(); return; }
        if(!_rulesRegistered)
        {
            _rulesRegistered=NativeMethods.RegisterHotKey(_source.Handle,RulesId,NativeMethods.ModNoRepeat|NativeMethods.ModControl|1u,0x52);
            if(!_rulesRegistered)Failed?.Invoke("Ctrl+Alt+R unavailable. Open Community rules from the menu.");
        }
        RegisterChat();
        if (_hook != IntPtr.Zero) return;
        _hook = InstallHook(13, _keyboard, GetModuleHandle(IntPtr.Zero), 0); // WH_KEYBOARD_LL
        _log.Write(_hook != IntPtr.Zero ? InspectionEvent.HotkeyRegistered : InspectionEvent.HotkeyUnavailable);
        if (_hook == IntPtr.Zero) Failed?.Invoke("Inspection shortcuts unavailable.");
    }
    public void UpdateChatHotkeys(ChatHotkeySettings settings)
    {
        if (!settings.IsValid() || _disposed) return;
        UnregisterChat(); _chat = settings;
        _lastForeground = IntPtr.Zero;
        RefreshRegistration();
    }
    private void RegisterChat()
    {
        RegisterChatAction(HideoutId, ChatAction.Hideout);
        RegisterChatAction(ExitId, ChatAction.CharacterSelection);
    }
    private void RegisterChatAction(int id, ChatAction action)
    {
        int key = _chat.KeyFor(action);
        if (key == 0 || _registeredChat.ContainsKey(id)) return;
        if (NativeMethods.RegisterHotKey(_source.Handle, id, NativeMethods.ModNoRepeat, ChatHotkeySettings.VirtualKey(key)))
            _registeredChat.Add(id, action);
        else Failed?.Invoke($"F{key} for {ChatHotkeySettings.Command(action)} is unavailable. Change Chat hotkeys or close other overlays.");
    }
    private void UnregisterChat()
    {
        if(_rulesRegistered)NativeMethods.UnregisterHotKey(_source.Handle,RulesId);
        _rulesRegistered=false;
        foreach (var id in _registeredChat.Keys) NativeMethods.UnregisterHotKey(_source.Handle, id);
        _registeredChat.Clear();
    }
    private void HandleChatHotkey(int id, IntPtr lParam)
    {
        if (_disposed || !_registeredChat.TryGetValue(id, out var action)) return;
        // Reject queued messages belonging to an older assignment.
        var value = unchecked((uint)lParam.ToInt64());
        if ((value >> 16) != ChatHotkeySettings.VirtualKey(_chat.KeyFor(action)) || (value & 0x000F) != 0) return;
        var target = NativeMethods.GetForegroundWindow();
        if (!ChatInputPlan.CanSend(target != IntPtr.Zero && target == ActiveGameWindow && _game.IsGameWindow(target),
            _captureTimer.IsEnabled || _processing, NativeMethods.ChatModifiersHeld(), NativeMethods.IsKeyDown(0x0D))) return;
        if (!NativeMethods.SendChatCommand(target, action)) Failed?.Invoke("Chat command input failed. Check chat before trying again; no automatic retry.");
    }
    private void Unregister()
    {
        if (_hook != IntPtr.Zero && (_disposed || !_key.Captured) && UnhookWindowsHookEx(_hook))
            _hook = IntPtr.Zero;
    }

    private IntPtr OnKey(int code, IntPtr message, IntPtr data)
    {
        // Keep the callback short. Ignore injected events and all unrelated keys.
        if (code == 0 && !_disposed && Marshal.ReadInt32(data) == _settings.VirtualKey)
        {
            int flags = Marshal.ReadInt32(data, 8);
            if ((flags & 0x10) == 0)
            {
                bool up = (flags & 0x80) != 0;
                IntPtr game = ActiveGameWindow;
                bool allowed = game != IntPtr.Zero && NativeMethods.GetForegroundWindow() == game &&
                    NativeMethods.IsKeyDown(0x11) && !NativeMethods.IsKeyDown(0xA5) && // exclude AltGr
                    !NativeMethods.IsKeyDown(0x10) && !NativeMethods.IsKeyDown(0x5B) && !NativeMethods.IsKeyDown(0x5C);
                var press = _key.Update(up, NativeMethods.IsKeyDown((int)_settings.VirtualKey),
                    allowed, NativeMethods.IsKeyDown(0x12));
                if (press is InspectPress.Preview or InspectPress.Pinned)
                {
                    NativeMethods.Point? origin = NativeMethods.GetCursorPos(out var pt) ? pt : null;
                    _source.Dispatcher.BeginInvoke(DispatcherPriority.Input,
                        new Action(() => BeginInspection(game, press == InspectPress.Pinned, origin)));
                }
                if (up && game == IntPtr.Zero) Unregister();
                if (press != InspectPress.Pass) return new IntPtr(1);
            }
        }
        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }
    private IntPtr WindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == NativeMethods.WmClipboardUpdate)
        {
            // Notification is an accelerator; the bounded timer also retries locked clipboard reads.
            if (_captureTimer.IsEnabled) CaptureTick(null, EventArgs.Empty);
            return IntPtr.Zero;
        }
        if(message==NativeMethods.WmHotkey && wParam.ToInt32()==RulesId && _rulesRegistered)
        {
            handled=true;
            var origin=NativeMethods.GetForegroundWindow();
            if(_game.IsGameWindow(origin))
                _source.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
                    // Do not open the editor for a queued hotkey after switching apps.
                    if(!_disposed && NativeMethods.GetForegroundWindow()==origin)
                        RulesRequested?.Invoke();
                }));
            return IntPtr.Zero;
        }
        if (message == NativeMethods.WmHotkey && (wParam.ToInt32() is HideoutId or ExitId))
        {
            handled = true; HandleChatHotkey(wParam.ToInt32(), lParam); return IntPtr.Zero;
        }
        return IntPtr.Zero;
    }
    private void BeginInspection(IntPtr game, bool pinned, NativeMethods.Point? origin)
    {
        if (_disposed || _processing || _captureTimer.IsEnabled || game != ActiveGameWindow ||
            game != NativeMethods.GetForegroundWindow()) return;
        _pinned = pinned;
        _startedAt = Stopwatch.GetTimestamp();
        var foreground = NativeMethods.GetForegroundWindow();
        if (!_game.IsGameWindow(foreground)) return;
        _target = foreground;
        NativeMethods.GetWindowThreadProcessId(_target, out _targetPid);
        if (_targetPid == 0) { StopCapture(); return; }
        _cursor = origin;
        _log.Write(InspectionEvent.CaptureStarted);
        CaptureStarted?.Invoke(_target);
        // Ctrl+D is delivered on key-down. Do not wait for D or Ctrl to be released.
        // Recheck target and actual modifiers immediately before the single copy.
        if (NativeMethods.GetForegroundWindow() != _target) { CancelCapture(); return; }
        _baseline = NativeMethods.GetClipboardSequenceNumber();
        if (_baseline == 0) { Fail(InspectionEvent.ClipboardBaselineUnavailable, "Clipboard sequence unavailable. Try again."); return; }
        if (NativeMethods.GetForegroundWindow() != _target) { CancelCapture(); return; }
        var chord = NativeMethods.CurrentCopyChord(pinned);
        if (chord == CopyChord.Blocked) { Fail(InspectionEvent.CopyBlocked, $"Release Shift, Alt, Win or C and try {_settings.Shortcut} again."); return; }
        _copyAt = Stopwatch.GetTimestamp();
        if (!NativeMethods.SendCopyShortcut(chord, _settings.VirtualKey, _key.Captured)) { Fail(InspectionEvent.CopyFailed, "Could not send the copy shortcut. Check elevation."); return; }
        _deadline = Environment.TickCount64 + Math.Clamp(_game.ClipboardTimeoutMs, 100, 5000);
        _captureTimer.Start();
        CaptureTick(null, EventArgs.Empty);
    }
    private void CaptureTick(object? sender, EventArgs e)
    {
        if (_processing || !_captureTimer.IsEnabled) return;
        _processing = true;
        try { AdvanceCapture(); }
        finally { _processing = false; }
    }
    private void AdvanceCapture()
    {
        if (NativeMethods.GetForegroundWindow() != _target) { CancelCapture(); return; }
        if (Environment.TickCount64 >= _deadline)
        { CancelCapture(InspectionEvent.ClipboardTimeout); return; } // no item under cursor: do not show or notify
        uint sequence = NativeMethods.GetClipboardSequenceNumber();
        if (sequence == 0 || sequence == _baseline) return;
        // Reject unrelated clipboard writers when Windows exposes the owner.
        var owner = NativeMethods.GetClipboardOwner();
        if (owner != IntPtr.Zero)
        {
            NativeMethods.GetWindowThreadProcessId(owner, out uint pid);
            if (pid != 0 && pid != _targetPid) { Fail(InspectionEvent.ClipboardOwnerMismatch, $"Clipboard changed outside PoE 2. Try {_settings.Shortcut} again."); return; }
        }
        if (!ClipboardTextReader.TryRead(_source.Handle, sequence, out string text)) return;
        if (!_captureTimer.IsEnabled || NativeMethods.GetClipboardSequenceNumber() != sequence) return;
        if (NativeMethods.GetForegroundWindow() != _target) { CancelCapture(); return; }
        long readAt = Stopwatch.GetTimestamp();
        var gameWindow = _target;
        double keys = Stopwatch.GetElapsedTime(_startedAt, _copyAt).TotalMilliseconds;
        double copy = Stopwatch.GetElapsedTime(_copyAt, readAt).TotalMilliseconds;
        var cursor = _cursor;
        StopCapture();
        var outcome = ItemReceived?.Invoke(text, gameWindow, cursor, _pinned) ?? CaptureOutcome.InvalidItem;
        if (outcome != CaptureOutcome.Shown)
        { _log.Write(outcome == CaptureOutcome.InvalidItem ? InspectionEvent.InvalidItem : InspectionEvent.FocusChanged); CaptureCancelled?.Invoke(); return; }
        long shownAt = Stopwatch.GetTimestamp();
        double ui = Stopwatch.GetElapsedTime(readAt, shownAt).TotalMilliseconds;
        _log.Write(InspectionEvent.DispatchDuration, keys);
        _log.Write(InspectionEvent.ClipboardDuration, copy);
        _log.Write(InspectionEvent.UiDuration, ui);
        _log.Write(InspectionEvent.ItemShown, keys + copy + ui);
        TimingMeasured?.Invoke(new CaptureTiming(_startedAt, keys, copy, ui));
    }
    private void Fail(InspectionEvent reason, string message) { CancelCapture(reason); Failed?.Invoke(message); }
    public void CancelCapture() => CancelCapture(InspectionEvent.Cancelled);
    private void CancelCapture(InspectionEvent reason)
    {
        if (_target == IntPtr.Zero) return;
        StopCapture(); _log.Write(reason); CaptureCancelled?.Invoke();
    }
    private void StopCapture() { _captureTimer.Stop(); _target = IntPtr.Zero; _cursor = null; }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelCapture(); _foreground.Changed -= OnForegroundChanged; _foreground.Dispose();
        if (!_source.IsDisposed)
        {
            if (_listening) ClipboardTextReader.RemoveClipboardFormatListener(_source.Handle);
            UnregisterChat(); Unregister(); _source.RemoveHook(WindowMessage);
        }
        _captureTimer.Tick -= CaptureTick;
    }
}

internal readonly record struct CaptureTiming(long StartedAt, double DispatchMs, double ClipboardMs, double UiMs);

internal enum CaptureOutcome { InvalidItem, NotShown, Shown }
