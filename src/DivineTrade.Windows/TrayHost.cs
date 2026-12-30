// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.IO;
using Forms = System.Windows.Forms;

namespace DivineTrade.Windows;

internal sealed class TrayHost : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ContextMenuStrip _menu;
    private readonly Stream _iconStream;
    private readonly Icon _brandIcon;
    public TrayHost(Action open, Func<string?> updateLabel, Action update, Action settings, Action chatHotkeys, Action exit)
    {
        _menu = new Forms.ContextMenuStrip();
        _menu.Items.Add("Open DivineTrade", null, (_, _) => open());
        _menu.Items.Add("Chat hotkeys...", null, (_, _) => chatHotkeys());
        _menu.Items.Add("Settings…", null, (_, _) => settings());
        var updates = _menu.Items.Add("Check for updates", null, (_, _) => update());
        _menu.Opening += (_, _) =>
        {
            var label = updateLabel();
            updates.Visible = label != null;
            updates.Text = label ?? "";
        };
        _menu.Items.Add(new Forms.ToolStripSeparator());
        _menu.Items.Add("Exit", null, (_, _) => exit());
        _menu.Items.Add(MainWindow.VersionLabel).Enabled = false;
        _iconStream = System.Windows.Application.GetResourceStream(
            new Uri("pack://application:,,,/DivineTrade;component/Assets/DivineTrade.ico", UriKind.Absolute))?.Stream
            ?? throw new InvalidOperationException("DivineTrade icon resource missing.");
        _brandIcon = new Icon(_iconStream, Forms.SystemInformation.SmallIconSize);
        _icon = new Forms.NotifyIcon { Icon = _brandIcon, Text = $"DivineTrade {typeof(TrayHost).Assembly.GetName().Version?.ToString(3)} · PoE 2 inspector", ContextMenuStrip = _menu };
        _icon.DoubleClick += (_, _) => open();
        _icon.Visible = true;
    }
    public void Notify(string message) => _icon.ShowBalloonTip(4000, "DivineTrade", message, Forms.ToolTipIcon.Info);
    public void Dispose() { _icon.Visible = false; _icon.Dispose(); _menu.Dispose(); _brandIcon.Dispose(); _iconStream.Dispose(); }
}
