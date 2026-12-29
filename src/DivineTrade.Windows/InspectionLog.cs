// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace DivineTrade.Windows;

internal enum InspectionEvent { Startup, HotkeyRegistered, HotkeyUnavailable, ClipboardListenerUnavailable, CaptureStarted, ClipboardBaselineUnavailable, CopyBlocked, CopyFailed, ClipboardTimeout, ClipboardOwnerMismatch, FocusChanged, Cancelled, InvalidItem, ItemShown, DispatchDuration, ClipboardDuration, UiDuration, FocusDenied, InspectorHidden, SettingsInvalid, Exit }

// No raw clipboard, item names, window titles, user data or exception strings.
// Local opt-in log, bounded to one current and one previous file.
internal sealed class InspectionLog(bool enabled)
{
    internal static string LogDirectory => Path.Combine(InspectorSettings.RuntimePath, "logs");
    private const long MaxBytes = 256 * 1024;
    private bool _failed;
    public void Write(InspectionEvent code, double? milliseconds = null)
    {
        if (!enabled || _failed) return;
        try
        {
            Directory.CreateDirectory(LogDirectory);
            string path = Path.Combine(LogDirectory, "inspection.log");
            if (File.Exists(path) && new FileInfo(path).Length >= MaxBytes)
                File.Move(path, path + ".previous", true);
            string elapsed = milliseconds is { } n ? " elapsed_ms=" + n.ToString("0.0", CultureInfo.InvariantCulture) : "";
            File.AppendAllText(path, $"{DateTimeOffset.UtcNow:O} {code}{elapsed}{Environment.NewLine}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _failed = true; Debug.WriteLine("DivineTrade: local diagnostic log disabled after a write failure.");
        }
    }
}
