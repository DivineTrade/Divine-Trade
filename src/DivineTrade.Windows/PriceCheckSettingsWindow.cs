// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using DivineTrade.Core;

namespace DivineTrade.Windows;

internal sealed class PriceCheckSettingsWindow : Window
{
    private readonly InspectorSettings _inspector;
    private readonly CheckBox _indicator=new(){ Content="Show in-game icon (top right)", Margin=new Thickness(0,4,0,6),
        ToolTip="Show the DivineTrade indicator in PoE 2. The Windows tray icon stays available." };
    private readonly PriceCheckSettings _current;
    private readonly ComboBox _market = new() { ItemsSource = new[] { "Auto", "Exalted", "Chaos", "Divine" }, ToolTip="Auto uses Exalted below one Divine. A different currency is used for self-quotes." };
    private readonly ComboBox _league = new() { IsEditable = true, IsTextSearchEnabled = false };
    private readonly ComboBox _listing = new() { ItemsSource = PriceCheckSettings.ListingLabels };
    private readonly ComboBox _corruption = new() { ItemsSource = new[] { "Any", "Yes", "No" } };
    private readonly CheckBox _appUpdates=new(){Content="Update DivineTrade automatically on exit"};
    private readonly CheckBox _ruleUpdates=new(){Content="Automatically update the Default Rule Set"};
    private readonly CheckBox _history=new(){Content="Save manual searches locally (last 200)",ToolTip="Off by default. Turning off stops writes and keeps the existing file. No account data or clipboard text."};
    private readonly CheckBox _autoCommunity = new() { Content = "Auto-search Community rule hits", Margin = new Thickness(0, 5, 0, 2),
        ToolTip = "Search once after a matching inspection. Filter changes, closing, and rate limits cancel the automatic attempt." };
    private readonly CheckBox _autoUniques = new() { Content = "Auto-search uniques after inspection", Margin = new Thickness(0, 5, 0, 2),
        ToolTip = "One delayed search after inspecting an identified unique. Never retries automatically; disable to use Search only." };
    private readonly CheckBox _autoEndgame = new() { Content = "Auto-search endgame items after inspection",
        ToolTip = "Search exact Tablet / Waystone / Relic or other recognized endgame identity once, using current filters." };
    private readonly CheckBox _economyReferences = new() { Content = "Show poe.ninja market references",
        ToolTip = "Fetch cached public prices for Currency, Lineage Gems and Tablets when inspected. No trade session is sent." };
    private readonly CheckBox _highlightAnimation = new() { Content="Animate detected category" };
    private readonly CheckBox _highlightSound = new() { Content="Play sound for enabled rules" };
    private readonly CheckBox _highlightOnce = new() { Content="Only once per item per session" };
    private readonly TextBox _highlightVolume = new() { MaxLength=3 };
    private string? _soundPath;
    private readonly TextBlock _soundFile = new() { Text="Bundled sound",VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis };

    private readonly HighlightBurstLayer _previewBurst = new();
    private readonly HighlightFeedbackAudio _previewAudio = new();
    private readonly TextBox _minimum = new() { MaxLength = 3 };
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) };
    public PriceCheckSettings? Saved { get; private set; }
    public PriceCheckSettingsWindow(PriceCheckSettings current, InspectorSettings inspector, TradeLeagueOptions leagues, Action hotkeys, Action rawSettings, Action highlightRules)
    {
        Title = "DivineTrade · Settings"; Width = 460; SizeToContent = SizeToContent.Height;
        MaxHeight=SystemParameters.WorkArea.Height;
        _current=current; _inspector=inspector;
        DialogLayout.Apply(this);
        var panel=new StackPanel {Margin=DialogLayout.Inset};
        panel.Children.Add(DialogLayout.Heading("Price check"));
        _league.ItemsSource = leagues.Choices(current.League);
        foreach (var combo in new[] { _league, _listing, _corruption, _market }) combo.Style = (Style)Application.Current.FindResource("CompactCombo");
        _minimum.Style = (Style)Application.Current.FindResource("CompactField");
        _highlightVolume.Style = (Style)Application.Current.FindResource("CompactField");
        foreach (var check in new[] {_autoUniques,_autoCommunity,_history,_autoEndgame,_economyReferences,_highlightAnimation,_highlightSound,_highlightOnce})
        {
            check.Style=(Style)Application.Current.FindResource("CompactCheck");
            check.Margin=new Thickness(0,4,0,4);
        }
        Add("League", _league); Add("Listing status", _listing); Add("Corrupted", _corruption); Add("Manual minimum (%)", _minimum);
        panel.Children.Add(_autoUniques);
        panel.Children.Add(_autoCommunity); panel.Children.Add(_history);
        panel.Children.Add(_autoEndgame);
        panel.Children.Add(_economyReferences);
        Add("Market currency", _market);
        panel.Children.Add(new TextBlock { Text = "Changes apply to the next item or Reset. Minimums are based on the actual item value.", Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("Muted"), Margin = new Thickness(0, 6, 0, 8) });
        panel.Children.Add(new Border { Background=(System.Windows.Media.Brush)Application.Current.FindResource("Rule"),Height=1,Margin=new Thickness(0,8,0,8) });
        panel.Children.Add(_indicator);
        var feedbackHeader=new DockPanel { Margin=new Thickness(0,0,0,3) };
        var test=Button("Test effect",PreviewFeedback);DockPanel.SetDock(test,Dock.Right);feedbackHeader.Children.Add(test);
        feedbackHeader.Children.Add(new TextBlock { Text="Community highlights", FontSize=16,VerticalAlignment=VerticalAlignment.Center,
            Foreground=(System.Windows.Media.Brush)Application.Current.FindResource("Gold") });panel.Children.Add(feedbackHeader);
        panel.Children.Add(_highlightAnimation);panel.Children.Add(_highlightSound);
        Add("Sound volume (%)",_highlightVolume);
        var soundRow=new DockPanel { Margin=new Thickness(0,2,0,3) };
        var defaultSound=Button("Default",()=>SetSoundPath(null));
        DockPanel.SetDock(defaultSound,Dock.Right);soundRow.Children.Add(defaultSound);
        var chooseSound=Button("Choose…",ChooseSound);
        DockPanel.SetDock(chooseSound,Dock.Right);soundRow.Children.Add(chooseSound);
        soundRow.Children.Add(_soundFile);
        panel.Children.Add(soundRow);
        panel.Children.Add(_highlightOnce);
        _highlightOnce.ToolTip="Automatic sound and animation play once per identical item text in this session. Click the item badge to replay the animation silently.";
        _highlightAnimation.ToolTip="Show the category emblem and fragment effect; controlled by this setting independently of Windows UI animations.";
        panel.Children.Add(new Border { Background=(System.Windows.Media.Brush)Application.Current.FindResource("Rule"),Height=1,Margin=new Thickness(0,8,0,8) });
        panel.Children.Add(DialogLayout.Heading("Updates via GitHub"));
        if(MainWindow.SupportsUpdates) panel.Children.Add(_appUpdates);
        panel.Children.Add(_ruleUpdates);
        var extra = new WrapPanel(); panel.Children.Add(extra);
        extra.Children.Add(Button("Chat hotkeys…", hotkeys)); extra.Children.Add(Button("General JSON…", rawSettings));
        extra.Children.Add(Button("Community rules…", highlightRules));
        _error.SetResourceReference(TextBlock.ForegroundProperty, "Warning"); panel.Children.Add(_error);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        actions.Children.Add(Button("Defaults", () => Fill(new PriceCheckSettings(leagues.DefaultLeague.Length != 0 ? leagues.DefaultLeague : current.League))));
        var cancel = Button("Cancel", () => DialogResult = false); cancel.IsCancel = true; actions.Children.Add(cancel);
        var save = Button("Save", Save); save.IsDefault = true; actions.Children.Add(save); panel.Children.Add(actions);
        var root=new Grid { ClipToBounds=true };
        root.Children.Add(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        root.Children.Add(_previewBurst);Content=root;Fill(current); _indicator.IsChecked=inspector.ShowRunningIndicator;
        Closed+=(_,_)=>{_previewBurst.Stop();_previewAudio.Dispose();};
        void Add(string label, Control field)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(145) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(field, 1); row.Children.Add(field); panel.Children.Add(row);
            System.Windows.Automation.AutomationProperties.SetName(field, label);
        }
    }
    private void Fill(PriceCheckSettings value)
    {
        _league.SelectedItem = null; _league.Text = value.League;
        _listing.SelectedIndex = Array.IndexOf(PriceCheckSettings.ListingValues,value.Listing);
        _corruption.SelectedIndex = value.Corruption switch { "true" => 1, "false" => 2, _ => 0 };
        _minimum.Text = value.ManualMinimumPercent.ToString(CultureInfo.InvariantCulture);
        _autoUniques.IsChecked = value.AutoSearchUniques;
        _appUpdates.IsChecked=value.AutoUpdateApp; _ruleUpdates.IsChecked=value.AutoUpdateRules;
        _indicator.IsChecked=true;
        _history.IsChecked=value.SaveSearchHistory;
        _autoCommunity.IsChecked = value.AutoSearchCommunity;
        _autoEndgame.IsChecked = value.AutoSearchEndgame;
        _market.SelectedItem = value.MarketCurrency;
        _economyReferences.IsChecked = value.ShowEconomyReferences;
        _highlightAnimation.IsChecked=value.HighlightAnimation;
        _highlightSound.IsChecked=value.HighlightSound;
        _highlightVolume.Text=value.HighlightVolumePercent.ToString(CultureInfo.InvariantCulture);
        SetSoundPath(value.HighlightSoundPath);
        _highlightOnce.IsChecked=value.HighlightOncePerItem;
    }
    private void Save()
    {
        if (_listing.SelectedIndex<0 ||
            !int.TryParse(_minimum.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int percent) ||
            !TryVolume(out int volume)) { _error.Text = "Choose valid defaults (volume 0–100)."; return; }
        var value = new PriceCheckSettings(_league.Text.Trim(), SmartSearchMode.Category, PriceCheckSettings.ListingValues[_listing.SelectedIndex], _corruption.SelectedIndex switch { 1 => "true", 2 => "false", _ => "any" }, percent) {
            ContributorKey=_current.ContributorKey, SetupComplete=_current.SetupComplete, ContributorName=_current.ContributorName,
            AutoSearchUniques = _autoUniques.IsChecked == true,
            AutoUpdateApp=_appUpdates.IsChecked==true, AutoUpdateRules=_ruleUpdates.IsChecked==true,
            SaveSearchHistory=_history.IsChecked==true,
            AutoSearchCommunity = _autoCommunity.IsChecked == true,
            AutoSearchEndgame = _autoEndgame.IsChecked == true,
            MarketCurrency = _market.SelectedItem as string ?? "Auto",
            ShowEconomyReferences = _economyReferences.IsChecked == true,
            HighlightAnimation = _highlightAnimation.IsChecked == true,
            HighlightSound = _highlightSound.IsChecked == true,
            HighlightVolumePercent=volume,
            HighlightSoundPath=_soundPath,
            HighlightOncePerItem=_highlightOnce.IsChecked==true
        };
        try { value.Save(PriceCheckSettings.FilePath); _inspector.SaveIndicator(_indicator.IsChecked==true,InspectorSettings.FilePath); Saved = value; DialogResult = true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or System.Text.Json.JsonException) { _error.Text = ex.Message; }
    }
    private void SetSoundPath(string? path)
    {
        _soundPath=string.IsNullOrWhiteSpace(path)?null:path;
        _soundFile.Text=_soundPath is null?"Bundled sound":Path.GetFileName(_soundPath);
        _soundFile.ToolTip=_soundPath is null?"Original built-in DivineTrade alert.":_soundPath+"\nIf unavailable, the bundled sound is used.";
    }
    private void ChooseSound()
    {
        var dialog=new Microsoft.Win32.OpenFileDialog
        {
            Title="Choose local highlight sound (Divine drop or your own alert)",
            Filter="Audio (*.wav;*.mp3)|*.wav;*.mp3",
            CheckFileExists=true,Multiselect=false
        };
        if(dialog.ShowDialog(this)!=true)return;
        if(!HighlightFeedbackAudio.IsSupportedLocalFile(dialog.FileName))
        { _error.Text="Choose a local WAV or MP3 alert (max. 4 MB, max. 6 seconds).";return; }
        SetSoundPath(dialog.FileName);_error.Text="";
    }
    private bool TryVolume(out int volume)=>int.TryParse(_highlightVolume.Text,NumberStyles.None,CultureInfo.InvariantCulture,out volume)&&volume is >=0 and <=100;
    private void PreviewFeedback()
    {
        if(!TryVolume(out int volume)){_error.Text="Volume must be 0–100.";return;}
        _error.Text="";
        _previewBurst.Stop();
        bool animate=_highlightAnimation.IsChecked==true;
        _previewAudio.Configure(_highlightSound.IsChecked==true,volume,_soundPath);
        if(animate)_previewBurst.Start("crafting-base");
        if(_previewAudio.IsReady)_previewAudio.Play();
        if(!animate&&!_previewAudio.IsReady)
            _error.Text="Enable animation or sound to preview.";
    }
    private static Button Button(string text, Action action)
    {
        var b = DialogLayout.ActionButton(text); b.Click += (_, _) => action(); return b;
    }
}
