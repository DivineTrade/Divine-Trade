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

    internal string? UpdateLabel => !SupportsUpdates ? null :
        _ready != null ? $"Restart and update to {_ready.Version}" :
        _checking != null ? "Checking for updates…" : "Check for updates";

    internal void RunUpdateAction()
    {
        if (_exiting || !SupportsUpdates) return;
        if (_ready == null)
        {
            if (_checking != null) Notification?.Invoke("An update check is already running.");
            else CheckUpdates(true);
            return;
        }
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
        if (!_priceSettings.AutoUpdateApp) _ready=null;
        if (_checking==null) CheckUpdates(false);
    }

    private async void CheckUpdates(bool manual)
    {
        if (_checking!=null || _exiting) return;
        var settings=_priceSettings;
        using var check=new CancellationTokenSource();
        _checking=check;
        try
        {
            if (!manual && settings.AutoUpdateRules && settings.SetupComplete)
                await CheckCommunityAsync(check.Token);
            if (check.IsCancellationRequested || _exiting || !SupportsUpdates ||
                (!manual && !(settings.SetupComplete && settings.AutoUpdateApp))) return;
            var manager=Manager.Value;
            var update=await Task.Run(()=>manager.CheckForUpdatesAsync());
            if (check.IsCancellationRequested || _exiting) return;
            if (update==null)
            {
                if (manual) Notification?.Invoke("DivineTrade is up to date.");
                return;
            }
            var asset=update.TargetFullRelease;
            if (update.IsDowngrade || asset.Version<=manager.CurrentVersion) return;
            if (manual && MessageBox.Show($"Download DivineTrade {asset.Version} and install on exit?",
                "DivineTrade",MessageBoxButton.YesNo)!=MessageBoxResult.Yes) return;
            await manager.DownloadUpdatesAsync(update,null,check.Token);
            if (check.IsCancellationRequested || _exiting) return;
            _ready=asset;
            Notification?.Invoke($"DivineTrade {asset.Version} ready. Exit to install or choose Restart and update in the tray");
        }
        catch(Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("App update skipped: "+ex.Message);
            if (manual && !check.IsCancellationRequested) Notification?.Invoke("Could not verify or download the update.");
        }
        finally
        {
            _checking=null;
            if (check.IsCancellationRequested && !_exiting) _=Dispatcher.InvokeAsync(()=>CheckUpdates(false));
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
        catch(Exception ex) { System.Diagnostics.Trace.TraceWarning("Update skipped: "+ex.Message); }
    }
}
