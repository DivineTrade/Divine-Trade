// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace DivineTrade.Windows;

internal sealed class ChatHotkeyWindow : Window
{
    private readonly ComboBox _hideout = new(), _exit = new();
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    internal ChatHotkeySettings? SavedSettings { get; private set; }
    internal ChatHotkeyWindow(ChatHotkeySettings settings)
    {
        Title = "DivineTrade · Chat hotkeys";
        DialogLayout.Apply(this);
        Width = 440; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        var panel = new StackPanel { Margin = DialogLayout.Inset };
        panel.Children.Add(DialogLayout.Heading("Chat hotkeys"));
        panel.Children.Add(new TextBlock { Text = "Only active in PoE 2. Use with chat closed and Enter assigned to open chat. Each press submits one command. Close other trade overlays to avoid conflicts.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        AddRow(panel, "Hideout   /hideout", _hideout, settings.HideoutKey);
        AddRow(panel, "Character selection   /exit", _exit, settings.CharacterSelectionKey);
        panel.Children.Add(new TextBlock { Text = "Exit can immediately leave your current session. Disabled by default.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
        _error.SetResourceReference(TextBlock.ForegroundProperty, "Warning");
        panel.Children.Add(_error);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var reset = new Button { Content = "Defaults", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 0) };
        reset.Click += (_, _) => { _hideout.SelectedIndex = 0; _exit.SelectedIndex = 0; _error.Text = ""; };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 0) };
        var save = new Button { Content = "Save", IsDefault = true, Padding = new Thickness(10, 5, 10, 5) };
        save.Click += (_, _) => Save();
        buttons.Children.Add(reset); buttons.Children.Add(cancel); buttons.Children.Add(save);
        panel.Children.Add(buttons); Content = panel;
    }
    private static void AddRow(StackPanel panel, string label, ComboBox box, int selected)
    {
        var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
        box.Width = 105; box.Items.Add("Disabled");
        for (int i = 1; i <= 11; i++) box.Items.Add("F" + i);
        box.SelectedIndex = selected; DockPanel.SetDock(box, Dock.Right); row.Children.Add(box);
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }); panel.Children.Add(row);
    }
    private void Save()
    {
        var value = new ChatHotkeySettings(_hideout.SelectedIndex, _exit.SelectedIndex);
        if (!value.IsValid()) { _error.Text = "Choose different keys, or disable one command."; return; }
        try { value.Save(); SavedSettings = value; DialogResult = true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _error.Text = "Could not save chat hotkeys: " + ex.Message; }
    }
}
