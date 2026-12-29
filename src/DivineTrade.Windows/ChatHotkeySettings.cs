// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Text.Json;
using System.Linq;

namespace DivineTrade.Windows;

internal enum ChatAction { Hideout, CharacterSelection }
internal sealed record ChatHotkeySettings(int HideoutKey = 0, int CharacterSelectionKey = 0)
{
    public int SchemaVersion { get; init; } = 1;
    internal static string FilePath => InspectorSettings.Preference("chat-hotkeys.json");
    internal static ChatHotkeySettings Disabled => new(0, 0);
    internal bool IsValid() => SchemaVersion == 1 && ValidKey(HideoutKey) && ValidKey(CharacterSelectionKey) &&
        (HideoutKey == 0 || HideoutKey != CharacterSelectionKey);
    private static bool ValidKey(int key) => key is >= 0 and <= 11; // F12 is reserved by Windows
    internal int KeyFor(ChatAction action) => action switch { ChatAction.Hideout => HideoutKey, ChatAction.CharacterSelection => CharacterSelectionKey, _ => 0 };
    internal static uint VirtualKey(int functionKey) => functionKey is >= 1 and <= 11 ? (uint)(0x6F + functionKey) : 0;
    internal static string Command(ChatAction action) => action switch
    {
        ChatAction.Hideout => "/hideout", ChatAction.CharacterSelection => "/exit", _ => throw new ArgumentOutOfRangeException(nameof(action))
    };
    internal static ChatHotkeySettings Load(out string? warning)
    {
        warning = null;
        try
        {
            if (!File.Exists(FilePath)) return new();
            var settings = JsonSerializer.Deserialize<ChatHotkeySettings>(File.ReadAllText(FilePath));
            if (settings is not null && settings.IsValid()) return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException) { }
        warning = "Chat hotkeys disabled: invalid chat-hotkeys.json. Open Chat hotkeys from the tray to repair it.";
        return Disabled;
    }
    internal void Save()
    {
        if (!IsValid()) throw new InvalidDataException("Choose different function keys or disable a command.");
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, FilePath, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

// Pure input plan: one fixed command, no clipboard use and no retries.
internal readonly record struct ChatStroke(ushort Code, bool Unicode, bool Up);
internal static class ChatInputPlan
{
    internal static ChatStroke[] Build(ChatAction action)
    {
        var command = ChatHotkeySettings.Command(action);
        return Tap(0x0D, false).Concat(command.SelectMany(c => Tap((ushort)c, true))).Concat(Tap(0x0D, false)).ToArray();
    }
    private static ChatStroke[] Tap(ushort code, bool unicode) => [new(code, unicode, false), new(code, unicode, true)];
    internal static ChatStroke[] Cleanup(ChatStroke[] plan, int sent) => sent > 0 && sent < plan.Length && sent % 2 == 1 ? [plan[sent]] : [];
    internal static bool CanSend(bool gameForeground, bool captureBusy, bool modifiersHeld, bool enterHeld) =>
        gameForeground && !captureBusy && !modifiersHeld && !enterHeld;
}
