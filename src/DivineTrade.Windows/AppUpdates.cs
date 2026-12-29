// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Velopack;
using Velopack.Logging;
using Velopack.Sources;
using DivineTrade.Core;

namespace DivineTrade.Windows;

internal static class Bootstrap
{
    [STAThread]
    public static void Main()
    {
        VelopackApp.Build().SetAutoApplyOnStartup(false).Run();
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}

internal sealed class SignedSource(string publicKey) : IUpdateSource
{
    private const string Root = "https://github.com/DivineTrade/Divine-Trade/releases/latest/download/";
    public async Task<VelopackAssetFeed> GetReleaseFeed(IVelopackLogger logger, string? appId, string channel,
        Guid? stagingId, VelopackAsset? latestLocalRelease)
    {
        using var http = new HttpClient(new HttpClientHandler { UseCookies=false })
            { Timeout=TimeSpan.FromSeconds(25), MaxResponseContentBufferSize=128*1024 };
        const string url = Root+"releases.win.json";
        var data = await http.GetByteArrayAsync(url);
        var signature = await http.GetByteArrayAsync(url+".sig");
        UpdateTrust.Verify(publicKey,data,signature);
        var feed = VelopackAssetFeed.FromJson(Encoding.UTF8.GetString(data));
        var target = feed.Assets.Single();
        UpdateTrust.CheckMetadata(target.PackageId,target.FileName,target.SHA256,target.Size);
        return feed;
    }

    public Task DownloadReleaseEntry(IVelopackLogger logger, VelopackAsset release, string localFile,
        Action<int> progress, CancellationToken cancelToken)
        => new SimpleWebSource(Root).DownloadReleaseEntry(logger,release,localFile,progress,cancelToken);
}

public partial class MainWindow
{
    private static readonly string UpdateKey = typeof(MainWindow).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a=>a.Key=="UpdatePublicKey")?.Value ?? "";
    private static readonly Lazy<UpdateManager> Manager = new(()=>new UpdateManager(new SignedSource(UpdateKey)));
    internal static bool SupportsUpdates => UpdateKey.Length>0 && Manager.Value.IsInstalled && !Manager.Value.IsPortable;
    private readonly DispatcherTimer _updateTimer = new() { Interval=TimeSpan.FromHours(16) };
    private CancellationTokenSource? _checking;
    private VelopackAsset? _ready;
    private bool _restart;
    private bool _updatesStarted;

    internal static readonly string VersionLabel = $"DivineTrade v{typeof(MainWindow).Assembly.GetName().Version!.ToString(3)}";
    private UpdateWindow? _feedback;
    private string _status = "Checking for updates…";
    private bool _manualRequested;
    private TaskCompletionSource<bool>? _consent;

    private void ShowFeedback()
    {
        if (_feedback != null) { DialogLayout.ActivateOnce(_feedback); return; }
        _feedback = new UpdateWindow();
        _feedback.Closed += (_, _) =>
        {
            _feedback = null;
            _consent?.TrySetResult(false);
        };
        _feedback.Render(_status, "Hide");
        _feedback.Show();
    }

    private void Report(string text, string dismiss = "Hide", string? label = null, Action? action = null)
    {
        _status = text;
        _feedback?.Render(text, dismiss, label, action);
    }

    private static void LogUpdate(string stage, Exception? error = null)
    {
        try
        {
            var path = Path.Combine(InspectorSettings.RuntimePath, "update.log");
            Directory.CreateDirectory(InspectorSettings.RuntimePath);
            var reason = error?.GetBaseException();
            var line = $"{DateTimeOffset.UtcNow:u} {VersionLabel} {stage} {reason?.GetType().Name} {(reason as HttpRequestException)?.StatusCode}";
            if (File.Exists(path) && new FileInfo(path).Length > 65536) File.Delete(path);
            File.AppendAllText(path, line.TrimEnd() + Environment.NewLine);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    internal string? UpdateLabel => !SupportsUpdates ? null :
        _ready != null ? $"Restart and update to {_ready.Version}" :
        _checking != null ? _status : "Check for updates";

    internal void RunUpdateAction()
    {
        if (_exiting || !SupportsUpdates) return;
        if (_ready == null)
        {
            ShowFeedback();
            if (_checking == null) CheckUpdates(true);
            else _manualRequested = true;
            return;
        }
        _feedback?.Close();
        foreach (Window dialog in Application.Current.Windows)
        {
            if (dialog == this || !dialog.IsVisible || !dialog.ShowActivated) continue;
            DialogLayout.ActivateOnce(dialog);
            Notification?.Invoke("Close open dialogs before restarting DivineTrade.");
            return;
        }
        _restart=true;
        Application.Current.Shutdown();
    }

    private void StartUpdates()
    {
        _updatesStarted=true;
        _updateTimer.Tick+=(_,_)=>CheckUpdates(false);
        _updateTimer.Start();
        CheckUpdates(false);
    }

    private void UpdatePreferencesChanged()
    {
        if (!_updatesStarted) return;
        _checking?.Cancel();
        if (!_priceSettings.AutoUpdateApp && _ready != null)
        {
            _ready = null;
            _feedback?.Close();
        }
        if (_checking==null) CheckUpdates(false);
    }

    private async void CheckUpdates(bool manual)
    {
        if (_checking != null || _exiting) return;
        var settings = _priceSettings;
        using var check = new CancellationTokenSource();
        _checking = check;
        _manualRequested = manual;
        var stage = "Check";
        try
        {
            if (_ready == null && (manual || _feedback == null)) Report("Checking for updates…");
            if (!manual && settings.AutoUpdateRules && settings.SetupComplete)
                await CheckCommunityAsync(check.Token);
            if (check.IsCancellationRequested || _exiting || !SupportsUpdates || _ready != null ||
                (!_manualRequested && !(settings.SetupComplete && settings.AutoUpdateApp))) return;

            LogUpdate("Checking");
            var manager = Manager.Value;
            var update = await Task.Run(() => manager.CheckForUpdatesAsync());
            if (check.IsCancellationRequested || _exiting) return;
            if (update == null || update.IsDowngrade || update.TargetFullRelease.Version <= manager.CurrentVersion)
            {
                LogUpdate("Current");
                Report("You’re up to date.", "Close");
                if (_manualRequested && _feedback == null) Notification?.Invoke("DivineTrade is up to date.");
                return;
            }

            var asset = update.TargetFullRelease;
            if (manual || !settings.AutoUpdateApp || !settings.SetupComplete)
            {
                if (_feedback == null)
                {
                    Notification?.Invoke($"DivineTrade {asset.Version} available. Check again to download.");
                    return;
                }
                var consent = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _consent = consent;
                Report($"Version {asset.Version} available", "Later", "Download", () => consent.TrySetResult(true));
                using var registration = check.Token.Register(() => consent.TrySetCanceled());
                if (!await consent.Task || _exiting || check.IsCancellationRequested) return;
                _consent = null;
            }

            stage = "Download";
            LogUpdate($"Downloading {asset.Version}");
            Report("Downloading… 0%");
            var progress = new Progress<int>(value =>
            {
                if (_checking == check && !check.IsCancellationRequested && _ready == null)
                    Report(value >= 100 ? "Finishing download…" : $"Downloading… {value}%");
            });
            await manager.DownloadUpdatesAsync(update, ((IProgress<int>)progress).Report, check.Token);
            if (check.IsCancellationRequested || _exiting) return;
            _ready = asset;
            LogUpdate($"Ready {asset.Version}");
            Report($"Version {asset.Version} ready. Installs on exit.", "Later", "Restart now", RunUpdateAction);
            if (_feedback == null) Notification?.Invoke($"Version {asset.Version} ready. Restart from the tray or install on exit.");
        }
        catch (Exception ex)
        {
            if (check.IsCancellationRequested || _exiting) return;
            LogUpdate(stage + " failed", ex);
            Report("Update failed.", "Close", "Try again", RunUpdateAction);
            if (_manualRequested && _feedback == null) Notification?.Invoke("Update failed. Check again from the tray.");
        }
        finally
        {
            _consent = null;
            _checking = null;
            if (check.IsCancellationRequested && !_exiting)
            {
                bool retry = _manualRequested && _feedback != null;
                _ = Dispatcher.InvokeAsync(() => CheckUpdates(retry));
            }
        }
    }

    private void InstallOnExit()
    {
        _updateTimer.Stop();
        _checking?.Cancel();
        if (_ready is not {} asset) return;
        try
        {
            var manager=Manager.Value;
            using var file=File.OpenRead(Path.Combine(Velopack.Locators.VelopackLocator.Current.PackagesDir!,asset.FileName));
            UpdateTrust.VerifyPackage(file,asset.SHA256,asset.Size);
            manager.WaitExitThenApplyUpdates(asset,true,_restart);
        }
        catch(Exception ex) { LogUpdate("Install failed", ex); }
    }
}
