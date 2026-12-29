// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using DivineTrade.Core;
using System.Windows;
using System.Windows.Controls;

namespace DivineTrade.Windows;

public partial class MainWindow
{
    internal void RunSetupIfNeeded()
    {
        if (!_priceSettings.SetupComplete && _priceSettingsWarning == null) QuickSetup();
    }

    private void QuickSetup()
    {
        if (_priceSettingsOpen || _highlightEditorOpen || _chatSettingsOpen || _exiting) return;
        _priceSettingsOpen = true;
        try
        {
            var current = _priceSettings;
            var chat = ChatHotkeySettings.Load(out var warning);
            var active = chat.HideoutKey != 0 || chat.CharacterSelectionKey != 0;
            var dialog = new Window { Title="Welcome to DivineTrade", Width=480, Height=640, MinWidth=340 };
            DialogLayout.Apply(dialog);
            var panel = new StackPanel { Margin=DialogLayout.Inset };
            dialog.Content = new ScrollViewer { Content=panel, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
            panel.Children.Add(DialogLayout.Heading("Ready for your first price check?"));
            void Note(string text) => panel.Children.Add(new TextBlock { Text=text, TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,5,0,4) });
            Note("In PoE 2, hover an item and press Ctrl+D. Find DivineTrade in the Windows tray when the overlay is hidden.");
            var name = new TextBox { Text=current.ContributorName, MaxLength=50 };
            Note("Nickname (optional) · credited on new rules you share");
            panel.Children.Add(name);
            var league = new ComboBox { IsEditable=true, IsTextSearchEnabled=false, ItemsSource=_tradeLeagues.Choices(current.League), Text=current.League };
            Note("League"); panel.Children.Add(league);
            var listing = new ComboBox { ItemsSource=PriceCheckSettings.ListingLabels, SelectedIndex=Array.IndexOf(PriceCheckSettings.ListingValues,current.Listing) };
            Note("Listing status"); panel.Children.Add(listing);
            var minimum = new TextBox { Text=current.ManualMinimumPercent.ToString(), MaxLength=3 };
            Note("Manual minimum (%) · 90 turns a roll of 100 into a minimum of 90");
            panel.Children.Add(minimum);
            CheckBox Option(string text,bool value)
            {
                var box = new CheckBox { Content=text, IsChecked=value, Margin=new Thickness(0,9,0,0) };
                panel.Children.Add(box);
                return box;
            }
            var history = Option("Save my last 200 manual searches on this PC",current.SaveSearchHistory);
            var keys = Option(active ? "Keep my current chat hotkeys enabled" : "Enable F5 for /hideout in PoE 2 (use with chat closed)",active);
            keys.IsEnabled = warning == null;
            var updates = MainWindow.SupportsUpdates ? Option("Update DivineTrade automatically on exit",current.AutoUpdateApp) : null;
            var rules = Option("Automatically update the Default Rule Set",current.AutoUpdateRules);
            Note("Update checks contact GitHub. Personal rules stay on this PC.");
            var status = new TextBlock { Text=warning ?? "Change search and update preferences in Settings.", TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,10,0,8) };
            panel.Children.Add(status);
            var buttons = new WrapPanel();
            panel.Children.Add(buttons);
            var save = DialogLayout.ActionButton("Start DivineTrade");
            var later = DialogLayout.ActionButton("Maybe later");
            buttons.Children.Add(save);
            buttons.Children.Add(later);
            later.Click += (_,_) => dialog.Close();
            save.Click += (_,_) =>
            {
                if (!int.TryParse(minimum.Text,out var percent) || percent is <1 or >100 || listing.SelectedIndex<0)
                { status.Text="Choose a listing status and a percentage from 1 to 100."; return; }
                var next = current with {
                    ContributorKey=name.Text.Trim().Length==0 ? null : name.Text.Trim()==current.ContributorName ? current.ContributorKey ?? Guid.NewGuid() : Guid.NewGuid(),
                    AutoUpdateApp=updates?.IsChecked ?? current.AutoUpdateApp, AutoUpdateRules=rules.IsChecked==true,
                    SetupComplete=true, ContributorName=name.Text.Trim(), League=league.Text.Trim(),
                    Listing=PriceCheckSettings.ListingValues[listing.SelectedIndex],
                    ManualMinimumPercent=percent, SaveSearchHistory=history.IsChecked==true
                };
                if (!next.IsValid()) { status.Text="Check your league and nickname."; return; }
                try
                {
                    if (next.ContributorKey is {} key && key!=current.ContributorKey)
                    {
                        var draft=new CommunityRuleEditorDraft(_highlightStore.EditorText(),_highlightStore.DefaultText());
                        if (System.Linq.Enumerable.Any(draft.Creators,c=>c.Name.Equals(next.ContributorName,StringComparison.OrdinalIgnoreCase)))
                        {
                            status.Text="This nickname is already listed. Pick another or leave it blank and choose the existing profile in the editor.";
                            return;
                        }
                    }
                    next.Save(PriceCheckSettings.FilePath);
                    _priceSettings=next;
                    UpdatePreferencesChanged();
                    if (keys.IsEnabled && (keys.IsChecked==true)!=active)
                    {
                        var updated=active ? ChatHotkeySettings.Disabled : new ChatHotkeySettings(5);
                        updated.Save();
                        _hotkey?.UpdateChatHotkeys(updated);
                    }
                    dialog.DialogResult=true;
                }
                catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException)
                { status.Text=ex.Message; }
            };
            dialog.ShowDialog();
        }
        finally { _priceSettingsOpen=false; }
    }
}
