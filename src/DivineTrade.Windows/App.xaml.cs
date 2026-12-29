// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Threading;
using System.Windows;

namespace DivineTrade.Windows;

public partial class App : Application
{
    private Mutex? _instance;
    private bool _ownsInstance;
    private TrayHost? _tray;
    private MainWindow? _inspector;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _instance = new Mutex(true, @"Local\DivineTrade.ItemInspector", out _ownsInstance);
        if (!_ownsInstance)
        {
            MessageBox.Show("DivineTrade is already running. Use its icon in the notification area.", "DivineTrade");
            Shutdown(); return;
        }
        var inspector = new MainWindow();
        _inspector = inspector;
        MainWindow = inspector;
        inspector.RunSetupIfNeeded();
        // Ensure tray callbacks execute on the WPF dispatcher, even if a different
        // Windows Forms synchronization context is installed in future.
        _tray = new TrayHost(
            () => Dispatcher.BeginInvoke(new Action(inspector.OpenInspector)),
            () => inspector.UpdateLabel,
            () => Dispatcher.BeginInvoke(new Action(inspector.RunUpdateAction)),
            () => Dispatcher.BeginInvoke(new Action(inspector.OpenSettings)),
            () => Dispatcher.BeginInvoke(new Action(inspector.OpenChatHotkeys)),
            () => Dispatcher.BeginInvoke(new Action(ExitFromTray)));
        inspector.Notification += message => _tray?.Notify(message);
        inspector.StartBackground();
    }
    private void ExitFromTray()
    {
        _inspector?.PrepareExit();
        _tray?.Dispose(); _tray = null;
        Shutdown();
    }
    protected override void OnExit(ExitEventArgs e)
    {
        _inspector?.PrepareExit();
        _tray?.Dispose();
        if (_ownsInstance) _instance?.ReleaseMutex();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
