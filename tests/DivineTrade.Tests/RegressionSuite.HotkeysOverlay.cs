// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void HotkeysOverlay()
    {
        Test("preview consumes D repeats after Ctrl release and passes the physical key-up", () => {
            var key = new InspectKeyState();
            Equal(InspectPress.Preview,key.Update(false,false,true,false));
            Equal(InspectPress.Consume,key.Update(false,true,false,false));
            Equal(InspectPress.Pass,key.Update(true,true,false,false));
            Equal(false,key.Captured);
            Equal(InspectPress.Pass,key.Update(false,false,false,false));
        });
        Test("walking before pressing Ctrl does not trigger inspection or swallow D release", () => {
            var key = new InspectKeyState();
            Equal(InspectPress.Pass,key.Update(false,false,false,false));
            Equal(InspectPress.Pass,key.Update(false,true,true,false));
            Equal(InspectPress.Pass,key.Update(true,true,true,false));
        });
        Test("pinned shortcut reuses both held modifiers", () => {
            Equal(InspectPress.Pinned,new InspectKeyState().Update(false,false,true,true));
            var chord = CopyChordPolicy.Select(true,false,false,true,false,true);
            Equal(CopyChord.ReuseBoth,chord);
            var keys=CopySequence.Build(chord,false);
            Equal(2,keys.Length);
            Equal(new CopyStroke(CopyKey.C,false),keys[0]);
            Equal(new CopyStroke(CopyKey.C,true),keys[1]);
        });
        Test("pinned copy never releases a held Alt if Ctrl was released first", () => {
            var chord = CopyChordPolicy.Select(false,false,false,true,false,true);
            var keys=CopySequence.Build(chord,false);
            Equal(4,keys.Length);
            Equal(2,keys.Count(k=>k.Key==CopyKey.Control));
        });
        Test("hotkey reuses held control without waiting for D", () => Equal(CopyChord.ReuseControl, CopyChordPolicy.Select(true, false, false, false, false)));
        Test("hotkey sends full chord if control already released", () => Equal(CopyChord.FullChord, CopyChordPolicy.Select(false, false, false, false, false)));
        Test("hotkey blocks held copy key", () => Equal(CopyChord.Blocked, CopyChordPolicy.Select(true, true, false, false, false)));
        Test("hotkey blocks extra shift", () => Equal(CopyChord.Blocked, CopyChordPolicy.Select(true, false, true, false, false)));
        Test("hotkey blocks extra alt", () => Equal(CopyChord.Blocked, CopyChordPolicy.Select(true, false, false, true, false)));
        Test("hotkey blocks windows key", () => Equal(CopyChord.Blocked, CopyChordPolicy.Select(true, false, false, false, true)));
        // Overlay lifecycle tests use fake handles, never invoke Win32.
        var game = new IntPtr(10); var inspector = new IntPtr(20); var other = new IntPtr(30);
        Test("overlay starts hidden", () => Equal(OverlayState.Hidden, new OverlaySession().State));
        Test("overlay requires pending capture", () => Equal(false, new OverlaySession().CompleteCapture(game, true)));
        Test("overlay rejects stale game handle", () => { var session = new OverlaySession(); session.BeginCapture(game); Equal(false, session.CompleteCapture(other, true)); Equal(OverlayState.Capturing, session.State); });
        Test("overlay cancellation invalidates late results", () => { var session = new OverlaySession(); session.BeginCapture(game); session.Hide(); Equal(false, session.CompleteCapture(game, true)); Equal(IntPtr.Zero, session.Game); });
        Test("interactive overlay tolerates denied activation", () => { var session = new OverlaySession(); session.BeginCapture(game); Equal(true, session.CompleteCapture(game, true)); Equal(false, session.ShouldDismiss(game, inspector)); Equal(false, session.ShouldRestore(game, inspector)); });
        Test("pinned overlay remains visible on return to game after activation", () => { var session = new OverlaySession(); session.BeginCapture(game); session.CompleteCapture(game, true); Equal(false, session.ShouldDismiss(inspector, inspector)); Equal(false, session.ShouldDismiss(game, inspector)); });
        Test("interactive overlay dismisses on other application", () => { var session = new OverlaySession(); session.BeginCapture(game); session.CompleteCapture(game, true); Equal(true, session.ShouldDismiss(other, inspector)); Equal(false, session.ShouldRestore(other, inspector)); });
        Test("preview preserves focus and allows click to activate", () => { var session = new OverlaySession(); session.BeginCapture(game); session.CompleteCapture(game, false); Equal(OverlayState.Preview, session.State); Equal(false, session.ShouldDismiss(game, inspector)); Equal(false, session.ShouldDismiss(inspector, inspector)); Equal(OverlayState.Interactive, session.State); Equal(true, session.ShouldRestore(inspector, inspector)); });
        Test("manual overlay clears game association", () => { var session = new OverlaySession(); session.BeginCapture(game); session.CompleteCapture(game, true); session.OpenManual(); Equal(OverlayState.Manual, session.State); Equal(IntPtr.Zero, session.Game); Equal(false, session.ShouldRestore(inspector, inspector)); Equal(false, session.ShouldDismiss(other, inspector)); });
        Test("default settings retain Ctrl+D and interactive mode", () => { var settings = new InspectorSettings(); Equal(true, settings.IsValid()); Equal("Ctrl+D", settings.Shortcut); Equal(68u, settings.VirtualKey); Equal(true, settings.Interactive); Equal(false, settings.EnableLocalLogs); });
        Test("settings allow case-insensitive letter", () => { var settings = new InspectorSettings { InspectKey = "q" }; Equal(true, settings.IsValid()); Equal("Ctrl+Q", settings.Shortcut); Equal(81u, settings.VirtualKey); });
        Test("settings reject reserved copy key", () => Equal(false, new InspectorSettings { InspectKey = "c" }.IsValid()));
        Test("settings reject invalid shortcut", () => { foreach (var key in new[] { "", "DD", "1", "ß" }) Equal(false, new InspectorSettings { InspectKey = key }.IsValid()); });
        Test("settings reject unsupported schema", () => Equal(false, new InspectorSettings { SchemaVersion = 2 }.IsValid()));
        Test("settings serialization roundtrip omits computed fields", () => { var json = JsonSerializer.Serialize(new InspectorSettings { InspectKey = "Q", Interactive = false }); Equal(false, json.Contains("VirtualKey")); Equal(false, json.Contains("Shortcut")); var settings = JsonSerializer.Deserialize<InspectorSettings>(json)!; Equal(true, settings.IsValid()); Equal("Ctrl+Q", settings.Shortcut); Equal(false, settings.Interactive); });
    }
}
