// SPDX-License-Identifier: GPL-3.0-only
using System.Linq;
using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
namespace DivineTrade.Windows;

internal sealed class GameWindowSettings
{
    public string[] GameWindowTitles { get; init; } = [];
    public string[] GameProcessPrefixes { get; init; } = [];
    public int ClipboardTimeoutMs { get; init; } = 750;
    public static GameWindowSettings Load(string path) => JsonSerializer.Deserialize<GameWindowSettings>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidDataException("Invalid game window configuration.");
    public bool IsGameForeground() => IsGameWindow(NativeMethods.GetForegroundWindow());
    public bool IsGameWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        var title = new StringBuilder(512);
        NativeMethods.GetWindowText(hwnd, title, title.Capacity);
        if (!GameWindowTitles.Contains(title.ToString(), StringComparer.OrdinalIgnoreCase)) return false;
        NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        try { using var process = Process.GetProcessById((int)pid); return GameProcessPrefixes.Any(p => process.ProcessName.StartsWith(p, StringComparison.OrdinalIgnoreCase)); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }
}
internal static class NativeMethods
{
    internal const int WmHotkey = 0x0312, WmClipboardUpdate = 0x031D;
    internal const uint ModControl = 0x0002, ModNoRepeat = 0x4000;
    internal const ushort VkControl = 0x11, VkShift = 0x10, VkMenu = 0x12,
        VkLWin = 0x5B, VkRWin = 0x5C, VkC = 0x43, VkD = 0x44;
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    internal static bool IsKeyDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;
    [DllImport("user32.dll")] internal static extern IntPtr GetClipboardOwner();
    // INPUT must include the complete native union, including MOUSEINPUT, for correct
    // x86/x64 size and alignment. SendInput rejects an incorrect cbSize.
    [StructLayout(LayoutKind.Sequential)] private struct Input { public uint Type; public InputUnion Data; }
    [StructLayout(LayoutKind.Explicit)] private struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] public HardwareInput Hardware;
    }
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput
    { public int Dx, Dy; public uint MouseData, Flags, Time; public UIntPtr ExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] private struct KeyboardInput
    { public ushort VirtualKey, Scan; public uint Flags, Time; public UIntPtr ExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] private struct HardwareInput
    { public uint Message; public ushort ParamL, ParamH; }
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, [In] Input[] inputs, int size);
    private static Input Key(ushort key, bool up) => new() { Type = 1,
        Data = new InputUnion { Keyboard = new KeyboardInput { VirtualKey = key, Flags = up ? 2u : 0u } } };
    internal static CopyChord CurrentCopyChord(bool pinned) => CopyChordPolicy.Select(
        IsKeyDown(VkControl), IsKeyDown(VkC), IsKeyDown(VkShift), IsKeyDown(VkMenu),
        IsKeyDown(VkLWin) || IsKeyDown(VkRWin), pinned);
    internal static bool SendCopyShortcut(CopyChord chord, uint inspectKey, bool releaseInspect)
    {
        var sequence = CopySequence.Build(chord, releaseInspect);
        if (sequence.Length == 0) return false;
        Input ToInput(CopyStroke stroke) => Key(stroke.Key switch
        {
            CopyKey.Control => VkControl, CopyKey.Inspect => checked((ushort)inspectKey), _ => VkC
        }, stroke.Up);
        var keys = Array.ConvertAll(sequence, ToInput);
        uint sent = SendInput((uint)keys.Length, keys, Marshal.SizeOf<Input>());
        if (sent == keys.Length) return true;
        // Release only keys synthesized by this transaction; never the player's held Ctrl.
        var release = Array.ConvertAll(CopySequence.Cleanup(sequence, (int)sent), ToInput);
        if (release.Length != 0) SendInput((uint)release.Length, release, Marshal.SizeOf<Input>());
        return false;
    }
    internal static bool ChatModifiersHeld() => IsKeyDown(VkControl) || IsKeyDown(VkShift) || IsKeyDown(VkMenu) || IsKeyDown(VkLWin) || IsKeyDown(VkRWin);
    internal static bool SendChatCommand(IntPtr target, ChatAction action)
    {
        var sequence = ChatInputPlan.Build(action);
        static Input ToInput(ChatStroke stroke) => stroke.Unicode
            ? new Input { Type = 1, Data = new InputUnion { Keyboard = new KeyboardInput { Scan = stroke.Code, Flags = 4u | (stroke.Up ? 2u : 0u) } } }
            : Key(stroke.Code, stroke.Up);
        var keys = Array.ConvertAll(sequence, ToInput);
        if (GetForegroundWindow() != target || ChatModifiersHeld() || IsKeyDown(0x0D)) return false;
        uint sent = SendInput((uint)keys.Length, keys, Marshal.SizeOf<Input>());
        if (sent == keys.Length) return true;
        // Never retry the command. Release only an incomplete synthesized key pair.
        var cleanup = Array.ConvertAll(ChatInputPlan.Cleanup(sequence, (int)sent), ToInput);
        if (cleanup.Length != 0) SendInput((uint)cleanup.Length, cleanup, Marshal.SizeOf<Input>());
        return false;
    }
    internal const uint EventSystemForeground = 0x0003;
    internal delegate void WinEventProc(IntPtr hook, uint eventType, IntPtr hwnd,
        int objectId, int childId, uint eventThread, uint eventTime);
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr module,
        WinEventProc callback, uint processId, uint threadId, uint flags);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] internal static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int count);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [StructLayout(LayoutKind.Sequential)] internal struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] internal struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] internal struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point point, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetClientRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ClientToScreen(IntPtr window, ref Point point);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)] private static extern int SetWindowLong(IntPtr window, int index, int value);
    internal static void RaiseDialog(IntPtr window)
    {
        // Raise the ordinary window in the z-order without resizing or moving it.
        const uint noSize=0x0001, noMove=0x0002, noActivate=0x0010, noOwnerZOrder=0x0200;
        SetWindowPos(window,IntPtr.Zero,0,0,0,0,noSize|noMove|noActivate|noOwnerZOrder);
    }
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FlashInfo info);
    [StructLayout(LayoutKind.Sequential)] private struct FlashInfo
    {
        public uint Size;
        public IntPtr Window;
        public uint Flags,Count,Timeout;
    }
    internal static void FlashDialog(IntPtr window)
    {
        const uint tray=2;
        var info=new FlashInfo {Size=(uint)Marshal.SizeOf<FlashInfo>(),Window=window,Flags=tray,Count=3};
        FlashWindowEx(ref info);
    }
    internal static bool MakePassiveOverlay(IntPtr window)
    {
        const int exStyle = -20;
        const int layered = 0x00080000, transparent = 0x00000020, noActivate = 0x08000000, toolWindow = 0x00000080;
        const int required = layered | transparent | noActivate | toolWindow;
        int style = GetWindowLong(window, exStyle);
        // WPF creates the layered window; don't attempt to convert an ordinary one.
        if ((style & layered) == 0) return false;
        SetWindowLong(window, exStyle, style | required);
        return (GetWindowLong(window, exStyle) & required) == required &&
            SetWindowPos(window, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);
    }
    internal static bool CenterOverGame(IntPtr game, IntPtr inspector, IntPtr backdrop)
    {
        if (game == IntPtr.Zero || IsIconic(game) || !GetClientRect(game, out var client) ||
            !GetWindowRect(inspector, out var box)) return false;
        var origin = new Point();
        if (!ClientToScreen(game, ref origin)) return false;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(game, 0), ref info)) return false;
        var view = new ScreenBounds(Math.Max(origin.X, info.Monitor.Left), Math.Max(origin.Y, info.Monitor.Top),
            Math.Min(origin.X + client.Right, info.Monitor.Right), Math.Min(origin.Y + client.Bottom, info.Monitor.Bottom));
        if (view.Right <= view.Left || view.Bottom <= view.Top) return false;
        int w = box.Right - box.Left, h = box.Bottom - box.Top;
        var (x,y) = PresenceLayout.Inspector(view, w, h);
        x = Math.Clamp(x, info.Monitor.Left, Math.Max(info.Monitor.Left, info.Monitor.Right - w));
        y = Math.Clamp(y, info.Monitor.Top, Math.Max(info.Monitor.Top, info.Monitor.Bottom - h));
        if (x != box.Left || y != box.Top)
            SetWindowPos(inspector, IntPtr.Zero, x, y, 0, 0, 0x0015);
        // Place the passive layer directly behind the inspector, without focus.
        return backdrop == IntPtr.Zero || SetWindowPos(backdrop, inspector, view.Left, view.Top,
            view.Right-view.Left, view.Bottom-view.Top, 0x0010 | 0x0200);
    }
    internal static bool TryGetPresencePlacement(IntPtr window, out PresencePlacement placement, bool startup=false)
    {
        placement = default;
        if (window == IntPtr.Zero || IsIconic(window) || !IsWindowVisible(window) || !GetClientRect(window, out var rect)) return false;
        var a = new Point { X = rect.Left, Y = rect.Top };
        var b = new Point { X = rect.Right, Y = rect.Bottom };
        if (!ClientToScreen(window, ref a) || !ClientToScreen(window, ref b)) return false;
        var monitor = MonitorFromWindow(window, 0); // no nearest-monitor fallback for off-screen windows
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return false;
        var result = startup ? PresenceLayout.Startup(new(a.X,a.Y,b.X,b.Y),
            new(info.Monitor.Left,info.Monitor.Top,info.Monitor.Right,info.Monitor.Bottom),GetDpiForWindow(window))
            : PresenceLayout.Place(new(a.X, a.Y, b.X, b.Y),
            new(info.Monitor.Left, info.Monitor.Top, info.Monitor.Right, info.Monitor.Bottom), GetDpiForWindow(window));
        if (result is not { } valid) return false;
        placement = valid; return true;
    }
    internal static bool PlacePresenceWindow(IntPtr window, PresencePlacement p)
    {
        if (!GetWindowRect(window, out var rect)) return false;
        if (rect.Left == p.X && rect.Top == p.Y && rect.Right - rect.Left == (p.Width>0?p.Width:p.Size) && rect.Bottom - rect.Top == p.Size) return true;
        return SetWindowPos(window, IntPtr.Zero, p.X, p.Y, p.Width>0?p.Width:p.Size, p.Size, 0x0004 | 0x0010 | 0x0200);
    }
    // Work area is in physical pixels; WPF sizes are device-independent units.
    // Re-evaluate after moving onto the target monitor (different DPI possible).
    internal static void FitInspectorToWorkArea(Window window, Point? target)
    {
        if (target is null && GetCursorPos(out var cursor)) target = cursor;
        if (target is not { } point) return;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromPoint(point, 2), ref info)) return;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(window);
        window.Width = Math.Max(1, Math.Min(465, (info.Work.Right - info.Work.Left) / dpi.DpiScaleX - 16));
        window.MaxHeight = Math.Max(1, Math.Min(900, (info.Work.Bottom - info.Work.Top) / dpi.DpiScaleY - 16));
    }
    internal static void ClampInspectorToWorkArea(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (!GetWindowRect(hwnd, out var rect)) return;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        var point = new Point { X = rect.Left + (rect.Right - rect.Left) / 2, Y = rect.Top + (rect.Bottom - rect.Top) / 2 };
        if (!GetMonitorInfo(MonitorFromPoint(point, 2), ref info)) return;
        int x = Math.Clamp(rect.Left, info.Work.Left, Math.Max(info.Work.Left, info.Work.Right - (rect.Right - rect.Left)));
        int y = Math.Clamp(rect.Top, info.Work.Top, Math.Max(info.Work.Top, info.Work.Bottom - (rect.Bottom - rect.Top)));
        if (x != rect.Left || y != rect.Top) SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);
    }
    internal static void PlaceNearPoint(Window window, Point cursor)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (!GetWindowRect(hwnd, out var rect)) return;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromPoint(cursor, 2), ref info)) return;
        int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
        int x = cursor.X + 24, y = cursor.Y + 24;
        if (x + width > info.Work.Right) x = cursor.X - width - 24;
        if (y + height > info.Work.Bottom) y = cursor.Y - height - 24;
        x = Math.Clamp(x, info.Work.Left, Math.Max(info.Work.Left, info.Work.Right - width));
        y = Math.Clamp(y, info.Work.Top, Math.Max(info.Work.Top, info.Work.Bottom - height));
        SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010); // no size, z-order or activation
    }
}
