// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;

namespace DivineTrade.Windows;

// One read attempt, without WPF/OLE's internal retry sleeps. The hotkey owns retries.
internal static class ClipboardTextReader
{
    private const uint UnicodeText = 13;
    private const ulong MaxBytes = 2 * 1024 * 1024;
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();
    [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint format);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr handle);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern UIntPtr GlobalSize(IntPtr handle);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool AddClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    internal static bool TryRead(IntPtr hwnd, uint expectedSequence, out string text)
    {
        text = string.Empty;
        if (!OpenClipboard(hwnd)) return false;
        try
        {
            if (NativeMethods.GetClipboardSequenceNumber() != expectedSequence) return false;
            var handle = GetClipboardData(UnicodeText);
            if (handle == IntPtr.Zero) return false;
            ulong bytes = GlobalSize(handle).ToUInt64();
            if (bytes < 2 || bytes > MaxBytes) return false;
            var pointer = GlobalLock(handle);
            if (pointer == IntPtr.Zero) return false;
            try
            {
                // Bound the read by the allocated memory, even for malformed clipboard data.
                string raw = Marshal.PtrToStringUni(pointer, (int)(bytes / 2)) ?? string.Empty;
                int end = raw.IndexOf('\0');
                if (end < 0) return false;
                text = raw[..end];
                return text.Length > 0 && NativeMethods.GetClipboardSequenceNumber() == expectedSequence;
            }
            finally { GlobalUnlock(handle); }
        }
        finally { CloseClipboard(); }
    }
}
