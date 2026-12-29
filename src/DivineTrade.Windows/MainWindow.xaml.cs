// SPDX-License-Identifier: GPL-3.0-only
using System.Linq;
using System.Diagnostics;
using System.ComponentModel;
using System;
using System.IO;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Collections.Generic;
using System.Windows.Interop;
using System.Windows.Threading;
using DivineTrade.Core;
namespace DivineTrade.Windows;

public partial class MainWindow : Window
{
    private readonly RuleActivity _ruleActivity=new(Path.Combine(InspectorSettings.RuntimePath,"rule-activity.jsonl"));
    private readonly GameCatalogs _gameCatalogs=GameCatalogs.Default;
    private ItemParser? _parser;
    private WeaponDps? _calculator;
    private TradeStatCatalog? _catalog;
    private TradeMappings? _tradeMappings;
    private string _mappingStatus = "No reviewed local trade mappings installed.";
    private readonly CommunityUpdates _communityUpdates;
    private readonly HighlightRuleStore _highlightStore = new(
        Path.Combine(AppContext.BaseDirectory, "data", "community-rules.json"),
        Path.Combine(InspectorSettings.DirectoryPath, "community-rules.json"));
    private HighlightEvaluation _highlights = HighlightEvaluation.Empty;
    private readonly HighlightFeedbackGate _feedbackGate = new();
    private readonly HighlightBurstLayer _highlightBurst = new();
    private readonly HighlightFeedbackAudio _highlightAudio = new();
    private readonly DispatcherTimer _highlightCloseTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private readonly PoeNinjaReferenceClient _economy = new();
    private readonly TradePricingClient _pricing = new(Path.Combine(InspectorSettings.RuntimePath, "pricing-budget.json"));
    private ItemAnalysis? _analysis;
    private ParsedItem? _tradeItem;
    private DpsResult? _tradeDps;
    private TradeLeagueOptions _tradeLeagues = TradeLeagueOptions.Empty;
    private static string TradeLeaguePath => Path.Combine(InspectorSettings.DirectoryPath, "trade-league.txt");
    private GameWindowSettings? _gameSettings;
    private InspectionHotkey? _hotkey;
    private CaptureTiming? _pendingFrame;
    private bool _exiting, _chatSettingsOpen, _priceSettingsOpen, _highlightEditorOpen;
    private PriceCheckSettings _priceSettings = new("");
    private string? _priceSettingsWarning;
    private OverlayController? _overlay;
    private GamePresenceIndicator? _presence;
    private readonly InspectorSettings _settings;
    private readonly InspectionLog _log;
    private readonly string? _settingsWarning;
    public event Action<string>? Notification;
    private string _catalogStatus = "No trade snapshot loaded; original text retained.";
    private string DataPath(string name) => Path.Combine(AppContext.BaseDirectory, "data", name);
    public MainWindow()
    {
        InitializeComponent();
        InspectorScroll.ScrollChanged += (_,e) =>
        {
            if(e.ExtentHeightChange!=0 || e.ExtentWidthChange!=0) QueueInspectorResize();
        };
        foreach(var element in new FrameworkElement[]{InspectorTitleBar,InspectorHeader,TradeToolbarHost,TradeFooterHost,DiagnosticFooter})
            element.SizeChanged += (_,e) => { if(e.HeightChanged)QueueInspectorResize(); };
        SizeChanged += (_,e) => { if(e.WidthChanged)QueueInspectorResize(); };
        IsVisibleChanged += (_,_) => { if(IsVisible)QueueInspectorResize(); };
        _communityUpdates=new CommunityUpdates(_highlightStore);
        _communityUpdates.LoadInstalled();
        _highlightCloseTimer.Tick += (_, _) =>
        {
            _highlightCloseTimer.Stop();
            if(!HighlightSummary.IsMouseOver && !HighlightFlyout.IsMouseOver) SlideHighlight(false);
        };
        LocationChanged += (_,_) => HighlightPopup.IsOpen=false;
        InspectorRoot.Children.Add(_highlightBurst);
        IsVisibleChanged += (_, _) => { if (!IsVisible) { _highlightCloseTimer.Stop(); HighlightPopup.IsOpen=false; StopNudge(); _highlightBurst.Stop(); _highlightAudio.CancelPending(); } };
        _settings = InspectorSettings.Load(out var warning);
        _settingsWarning = warning;
        try { _tradeLeagues = TradeLeagueOptions.Load(DataPath("trade-leagues.json")); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException)
        { /* Manual league entry remains available if the offline list is unavailable. */ }
        var fallbackLeague = File.Exists(PriceCheckSettings.FilePath) ? _tradeLeagues.DefaultLeague : _tradeLeagues.LoadSelection(TradeLeaguePath);
        _priceSettings = PriceCheckSettings.Load(PriceCheckSettings.FilePath, fallbackLeague, out _priceSettingsWarning);
        _highlightAudio.Configure(_priceSettings.HighlightSound,_priceSettings.HighlightVolumePercent,_priceSettings.HighlightSoundPath);
        _log = new InspectionLog(_settings.EnableLocalLogs);
        ShortcutHint.Text = $"{_settings.Shortcut} preview · Ctrl+Alt+{_settings.InspectKey.ToUpperInvariant()} pin · Esc";
        NativeMethods.FitInspectorToWorkArea(this, null);
        TimingStatus.Visibility = _settings.ShowTimings ? Visibility.Visible : Visibility.Collapsed;
        try
        {
            _parser = _gameCatalogs.Parser; _calculator = _gameCatalogs.Calculator;
            _gameSettings = GameWindowSettings.Load(DataPath("windows.json"));
        }
        catch (Exception ex) { Status.Text = "Configuration error: " + ex.Message; return; }
        _catalog = _gameCatalogs.Trade;
        _catalogStatus = _gameCatalogs.TradeStatus;
        // Warm the same snapshot used by the inspector and rule editor.
        _ = _gameCatalogs.Pseudo;
        var mappingPath = Path.Combine(InspectorSettings.DirectoryPath, "trade-mappings.en.json");
        if (File.Exists(mappingPath))
        {
            try { _tradeMappings = TradeMappings.Load(mappingPath); _mappingStatus = $"Local mappings: {_tradeMappings.Count} · {_tradeMappings.Revision} · league-scoped"; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or ArgumentException or NotSupportedException)
            { _mappingStatus = "Trade mappings rejected: " + ex.Message; }
        }
        var overrides=TradeStatOverrides.Default;
        if(_catalog is not null)
        {
            var missing=overrides.MissingIds(_catalog);
            _catalogStatus += $"\nReviewed overrides: {overrides.Document.ContextRules.Length} contextual rules"
                +(missing.Length==0?" · IDs checked":$" · {missing.Length} missing modifiers");
        }
        if(overrides.Warning is not null)_catalogStatus+="\n"+overrides.Warning;
        _catalogStatus += "\n" + _mappingStatus;
        foreach(var warningText in new[]{_gameCatalogs.BaseWarning,_gameCatalogs.PseudoWarning})
            if(warningText is not null)_catalogStatus+="\n"+warningText;
        CompactCategory.ToolTip = _catalogStatus;
    }
    public void StartBackground()
    {
        if (_gameSettings is null || _parser is null || _calculator is null)
        { Notification?.Invoke(Status.Text); OpenInspector(); return; }
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        var source = HwndSource.FromHwnd(hwnd);
        if (source is null) { ReportFailure("Could not initialize the hotkey window. Use Paste item."); OpenInspector(); return; }
        WarmInspectorLayout();
        _highlightBurst.Warm();
        _log.Write(InspectionEvent.Startup);
        if(_communityUpdates.Warning is {} warning)Notification?.Invoke(warning);
        StartUpdates();
        var communityConfig=_highlightStore.Load();
        if(communityConfig.Warning is not null) Notification?.Invoke(communityConfig.Warning);
        if (_settingsWarning is not null) { _log.Write(InspectionEvent.SettingsInvalid); Notification?.Invoke(_settingsWarning); }
        if (_priceSettingsWarning is not null) Notification?.Invoke(_priceSettingsWarning);
        _overlay = new OverlayController(this, _gameSettings, _log);
        _overlay.Hidden += StopFrameMeasurement;
        _overlay.Hidden += CancelPendingAutoSearch;
        _overlay.ActivationDenied += () => { Status.Text = "Click inspector to interact."; DiagnosticFooter.Visibility = Visibility.Visible; };
        _hotkey = new InspectionHotkey(source, _gameSettings, _settings, _log);
        _hotkey.RulesRequested+=OpenHighlightRules;
        PreviewKeyDown+=(_,e)=>{
            if((e.Key==Key.System?e.SystemKey:e.Key)==Key.R && Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Alt))
            {e.Handled=true;if(!e.IsRepeat)OpenHighlightRules();}
        };
        _hotkey.CaptureStarted += _overlay.BeginCapture;
        _hotkey.CaptureCancelled += _overlay.CaptureCancelled;
        _hotkey.ItemReceived += InspectFromGame;
        _hotkey.Failed += ReportFailure;
        _hotkey.TimingMeasured += RecordTiming;
        _hotkey.ForegroundChanged += _overlay.ForegroundChanged;
        if (_settings.ShowRunningIndicator)
        {
            _presence = new GamePresenceIndicator(message => Notification?.Invoke(message));
            _hotkey.ForegroundChanged += RefreshPresence;
        }
        _hotkey.Start();
        RefreshPresence(); // PoE may already be foreground at app startup.

    }
    private void RefreshPresence() => _presence?.Refresh(_hotkey?.ActiveGameWindow ?? IntPtr.Zero);
    // Instantiate templates and perform the first layout before any game hotkey.
    // Keep the native window hidden: no startup flash or temporary focus theft.
    // The compositor still needs to draw the first visible frame on demand.
    private void WarmInspectorLayout()
    {
        if (Content is FrameworkElement root)
        {
            var size = new Size(Width, MaxHeight);
            root.Measure(size);
            // Warm templates only. The empty startup header must not determine
            // the first arranged height of the inspector.
            root.InvalidateMeasure();
        }
    }
    private string _inspectionBreakdown = "";
    private void RecordTiming(CaptureTiming timing)
    {
        StopFrameMeasurement();
        if (!_settings.ShowTimings) return;
        TimingStatus.Text = $"{timing.DispatchMs + timing.ClipboardMs + timing.UiMs:0} ms";
        TimingStatus.ToolTip = $"{_settings.Shortcut}: {TimingStatus.Text} | dispatch {timing.DispatchMs:0} | clipboard {timing.ClipboardMs:0} | UI {timing.UiMs:0}"+_inspectionBreakdown;
        UpdateInspectorDiagnosticsTooltip();
        if (!IsVisible) return;
        _pendingFrame = timing;
        CompositionTarget.Rendering += OnNextFrame;
    }
    private void OnNextFrame(object? sender, EventArgs e)
    {
        var timing = _pendingFrame;
        StopFrameMeasurement();
        if (timing is not { } t || !IsVisible) return;
        // Rendering callback is a frame preparation marker, not actual screen presentation.
        TimingStatus.ToolTip = $"{TimingStatus.ToolTip} | frame callback {Stopwatch.GetElapsedTime(t.StartedAt).TotalMilliseconds:0} ms";
        UpdateInspectorDiagnosticsTooltip();
    }
    private void StopFrameMeasurement()
    {
        CompositionTarget.Rendering -= OnNextFrame;
        _pendingFrame = null;
    }
    private void ReportFailure(string message) { TimingStatus.Text = ""; Status.Text = message; DiagnosticFooter.Visibility = Visibility.Visible; Notification?.Invoke(message); }
    private CaptureOutcome InspectFromGame(string text, IntPtr gameWindow, NativeMethods.Point? cursor, bool pinned)
    {
        if (!TryInspect(text, "PoE 2")) return CaptureOutcome.InvalidItem;
        _overlay?.ShowItem(gameWindow, cursor, pinned);
        if (IsVisible)
        {
            PlayHighlightFeedback();
            if (TradePanelHost.Content is TradeFilterPanel panel) panel.ScheduleInspectionAutoSearch();
        }
        return IsVisible ? CaptureOutcome.Shown : CaptureOutcome.NotShown;
    }
    public void HideInspector()
    {
        _hotkey?.CancelCapture();
        CancelPendingAutoSearch();
        if (_overlay is not null) _overlay.Hide(true); else Hide();
    }
    public void OpenInspector()
    {
        _hotkey?.CancelCapture(); StopFrameMeasurement(); CancelPendingAutoSearch();
        if (_overlay is not null) _overlay.OpenManual();
        else { ShowActivated = true; WindowState = WindowState.Normal; if (!IsVisible) Show(); Activate(); }
    }
    private void CancelPendingAutoSearch()
    {
        if (TradePanelHost.Content is TradeFilterPanel panel) panel.CancelPendingAutoSearch();
    }
    public void OpenChatHotkeys()
    {
        CancelPendingAutoSearch();
        if (_chatSettingsOpen || _exiting) return;
        _chatSettingsOpen = true;
        try
        {
            var settings = ChatHotkeySettings.Load(out _);
            var dialog = new ChatHotkeyWindow(settings);
            if (dialog.ShowDialog() == true && dialog.SavedSettings is { } saved && !_exiting)
                _hotkey?.UpdateChatHotkeys(saved);
        }
        finally { _chatSettingsOpen = false; }
    }
    public void OpenSettings()
    {
        CancelPendingAutoSearch();
        if (_priceSettingsOpen || _exiting) return;
        _priceSettingsOpen = true;
        _hotkey?.CancelCapture();
        try
        {
            var dialog = new PriceCheckSettingsWindow(_priceSettings, _tradeLeagues, OpenChatHotkeys, OpenRawSettings, OpenHighlightRules);
            if (dialog.ShowDialog() == true && dialog.Saved is { } saved)
            {
                _priceSettings = saved;
                UpdatePreferencesChanged();
                TradeFilterPanel.History.Configure(saved.SaveSearchHistory);
                _highlightBurst.Stop();
                _highlightAudio.Configure(saved.HighlightSound,saved.HighlightVolumePercent,saved.HighlightSoundPath);
            }
        }
        finally { _priceSettingsOpen = false; }
    }
    private void OpenHighlightRules()=>OpenRuleEditor(null);
    private async System.Threading.Tasks.Task CheckCommunityAsync(System.Threading.CancellationToken token)
    {
        var repo=typeof(MainWindow).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute),false)
            .OfType<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(a=>a.Key=="CommunityRepository")?.Value;
        if(string.IsNullOrEmpty(repo))return;
        try
        {
            if(await System.Threading.Tasks.Task.Run(()=>_communityUpdates.DownloadAsync(repo,token)))
                Notification?.Invoke("Community update downloaded. Restart DivineTrade to apply.");
        }
        catch(Exception ex) when(CommunityUpdates.Recoverable(ex))
        { Trace.TraceWarning("Community update skipped: "+ex.Message); }
    }

    private void OpenRuleEditor(SearchRuleSeed? seed)
    {
        if (_highlightEditorOpen || _exiting) return;
        _highlightEditorOpen = true;
        try
        {
            // Do not hand focus back to the game before opening the editor.
            _hotkey?.CancelCapture();
            CancelPendingAutoSearch();
            if (_overlay is not null) _overlay.Hide(false); else Hide();
            var dialog = new CommunityRulesWindow(_highlightStore, _gameCatalogs, _pricing, _priceSettings,_ruleActivity,seed,_communityUpdates,_tradeMappings);
            dialog.ShowActivated=true; dialog.Topmost=true;
            dialog.ContentRendered+=(_,_) =>
            {
                dialog.Activate();
                NativeMethods.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(dialog).Handle);
            };
            if (dialog.ShowDialog() == true && dialog.SavedMessage is { } message)
            {
                Status.Text = message;
                Notification?.Invoke(message);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException)
        { MessageBox.Show(ex.Message, "DivineTrade · Community rules", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { _highlightEditorOpen = false; }
    }
    private void OpenRawSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = "notepad.exe", Arguments = "\"" + InspectorSettings.FilePath + "\"", UseShellExecute = false });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        { Notification?.Invoke("Could not open settings. Edit "+InspectorSettings.FilePath); }
    }
    public void PrepareExit()
    {
        if (_exiting) return;
        _exiting = true; InstallOnExit();
        StopFrameMeasurement(); CancelPendingAutoSearch();
        _highlightBurst.Stop(); _highlightAudio.Dispose();
        if (_hotkey is not null) _hotkey.ForegroundChanged -= RefreshPresence;
        _presence?.Dispose(); _presence = null;
        _overlay?.Hide(false);
        _economy.Dispose();
        _pricing.Dispose();
        _hotkey?.Dispose(); _hotkey = null;
        _ruleActivity.FlushAsync().Wait(TimeSpan.FromSeconds(1));
        _log.Write(InspectionEvent.Exit);
    }
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!_exiting) { e.Cancel = true; Dispatcher.BeginInvoke(new Action(HideInspector)); }
    }
    protected override void OnClosed(EventArgs e) { PrepareExit(); base.OnClosed(e); }
    private void ViewMenuClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button) return;
        var menu = new ContextMenu { PlacementTarget = button, Style = (Style)Application.Current.FindResource("PopupMenu") };
        void Add(string label, Action action)
        {
            var entry = new MenuItem { Header = label };
            entry.Click += (_, _) => action(); menu.Items.Add(entry);
        }
        Add("Startup animation…",()=>{CancelPendingAutoSearch();HideInspector();StartupBadge.Preview();});
        Add("Paste item from clipboard", () => PasteClick(button, new RoutedEventArgs()));
        if (_ready!=null) Add("Restart and update",()=>{ if (!_highlightEditorOpen && !_priceSettingsOpen && !_chatSettingsOpen) { _restart=true; Application.Current.Shutdown(); } });
        else if (SupportsUpdates) Add("Check for updates",()=>CheckUpdates(true));
        Add("Quick setup…", QuickSetup);
        Add("Chat hotkeys…", OpenChatHotkeys);
        Add("Community rules…   Ctrl+Alt+R", OpenHighlightRules);
        Add("Currency comparison…", () =>
        {
            var league=_priceSettings.League;
            CancelPendingAutoSearch();
            HideInspector();
            var dialog=new CurrencyRatesWindow(league);
            dialog.ContentRendered+=(_,_)=>dialog.Activate();
            dialog.ShowDialog();
        });
        button.ContextMenu = menu; menu.IsOpen = true;
    }
    private void SettingsClick(object sender, RoutedEventArgs e) => OpenSettings();
    private void MinimizeClick(object sender, RoutedEventArgs e) { HideInspector(); }
    private void OnKeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) { HideInspector(); e.Handled = true; } }
}
