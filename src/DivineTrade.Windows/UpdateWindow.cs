// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Windows;
using System.Windows.Controls;

namespace DivineTrade.Windows;

internal sealed class UpdateWindow : Window
{
    private readonly TextBlock _status = DialogLayout.Heading("");
    private readonly Button _primary = DialogLayout.ActionButton("");
    private readonly Button _close = DialogLayout.ActionButton("Hide");
    private Action? _action;

    internal UpdateWindow()
    {
        DialogLayout.Apply(this);
        Title = MainWindow.VersionLabel;
        Width = 340;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        var panel = new StackPanel { Margin = DialogLayout.Inset };
        panel.Children.Add(_status);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(_primary);
        buttons.Children.Add(_close);
        panel.Children.Add(buttons);
        Content = panel;
        _primary.Click += (_, _) => _action?.Invoke();
        _close.Click += (_, _) => Close();
    }

    internal void Render(string text, string dismiss, string? label = null, Action? action = null)
    {
        _status.Text = text;
        _close.Content = dismiss;
        _primary.Content = label;
        _primary.Visibility = action == null ? Visibility.Collapsed : Visibility.Visible;
        _action = action;
    }
}
