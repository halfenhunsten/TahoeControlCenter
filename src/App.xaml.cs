using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using TahoeControlCenter.Services;

namespace TahoeControlCenter;

public partial class App : System.Windows.Application
{
    private const uint WM_APP_TOGGLE = 0x8000 + 42;
    private static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new(-4);
    private static Mutex? _singleInstanceMutex;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? lpClassName, string lpWindowName);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr SetProcessDpiAwarenessContext(IntPtr dpiContext);

    private MainWindow? _mainWindow;
    private TrayIconService? _trayService;
    private ThemeService? _themeService;

    protected override async void OnStartup(StartupEventArgs e)
    {
        try { SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2); } catch { }

        base.OnStartup(e);

        string[] args = e.Args ?? Array.Empty<string>();
        if (IntegrationService.TryHandleCliAction(args, out int cliExit))
        {
            Shutdown(cliExit);
            return;
        }

        bool isSelfTest = Array.Exists(args, a => a.Equals("--self-test", StringComparison.OrdinalIgnoreCase));

        int shotIdx = Array.FindIndex(args, a => a.Equals("--screenshot", StringComparison.OrdinalIgnoreCase));
        int shotLightIdx = Array.FindIndex(args, a => a.Equals("--screenshot-light", StringComparison.OrdinalIgnoreCase));
        bool forceLightScreenshot = shotLightIdx >= 0;
        string? screenshotPath = shotIdx >= 0 && shotIdx + 1 < args.Length
            ? args[shotIdx + 1]
            : (shotLightIdx >= 0 && shotLightIdx + 1 < args.Length ? args[shotLightIdx + 1] : null);

        if (isSelfTest)
        {
            int code = await RunSelfTestAsync();
            Shutdown(code);
            return;
        }

        if (string.IsNullOrEmpty(screenshotPath))
        {
            _singleInstanceMutex = new Mutex(true, @"Local\TahoeControlCenter_SingleInstance", out bool createdNew);
            if (!createdNew)
            {
                IntPtr existing = FindWindow(null, TahoeControlCenter.MainWindow.WindowTitleId);
                if (existing != IntPtr.Zero)
                    PostMessage(existing, WM_APP_TOGGLE, IntPtr.Zero, IntPtr.Zero);
                Shutdown(0);
                return;
            }
        }

        var layoutService = new LayoutService();
        _themeService = new ThemeService(startWatcher: string.IsNullOrEmpty(screenshotPath));
        var networkService = new NetworkService(layoutService);
        var bluetoothService = new BluetoothService();
        var focusService = new FocusService();
        var projectionService = new ProjectionService();
        var monitorService = new MonitorService();
        var audioService = new AudioService();
        var mediaService = new MediaService();

        _mainWindow = new MainWindow(
            layoutService,
            _themeService,
            networkService,
            bluetoothService,
            focusService,
            projectionService,
            monitorService,
            audioService,
            mediaService,
            screenshotMode: !string.IsNullOrEmpty(screenshotPath),
            forceLightScreenshot: forceLightScreenshot);

        if (!string.IsNullOrEmpty(screenshotPath))
        {
            await _mainWindow.CaptureScreenshotAndExitAsync(screenshotPath);
            Shutdown(0);
            return;
        }

        _trayService = new TrayIconService(
            false,
            onToggle: () => Dispatcher.Invoke(() => _mainWindow?.HandleTrayClick()),
            onEditLayout: () => Dispatcher.Invoke(() => _mainWindow?.OpenInEditMode()),
            onOpenAppearance: () => Dispatcher.Invoke(() => _mainWindow?.OpenAppearanceSettings()),
            onRefresh: () => Dispatcher.Invoke(() => _ = _mainWindow?.RefreshAllHardwareAsync()),
            onIntegrateMyDock: () => Dispatcher.Invoke(() => IntegrationService.IntegrateMyDockFinderInteractive()),
            onRevertMyDock: () => Dispatcher.Invoke(() => IntegrationService.RevertMyDockFinderInteractive()),
            onInstallLocalAppData: () => Dispatcher.Invoke(() =>
            {
                if (IntegrationService.InstallToLocalAppDataInteractive(layoutService))
                {
                    _trayService?.Dispose();
                    _themeService?.Dispose();
                    _mainWindow?.Close();
                    Shutdown(0);
                }
            }),
            onInstallAdminStartup: () => Dispatcher.Invoke(() => IntegrationService.InstallAutoStartInteractive()),
            onExit: () => Dispatcher.Invoke(() =>
            {
                _trayService?.Dispose();
                _themeService?.Dispose();
                _mainWindow?.Close();
                Shutdown(0);
            }));

        _mainWindow.EnsureHandleInitialized();
        _ = _mainWindow.RefreshAllHardwareAsync();
    }

    private static async Task<int> RunSelfTestAsync()
    {
        try
        {
            var layout = new LayoutService();
            using var dwm = new DwmBackdropHost();
            var (dwmOk, dwmDetail) = dwm.Initialize((float)layout.Config.BlurAmount, layout.Config.SaturationPercent / 100f);
            bool liveOk = false;
            if (dwmOk)
            {
                // Pump Dispatcher briefly so async CompositionEffectFactory finishes loading
                var frame = new System.Windows.Threading.DispatcherFrame();
                var timer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(250)
                };
                timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
                timer.Start();
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                liveOk = dwm.UpdateEffectParameters(14f, 1.5f);
            }
            Console.WriteLine($"DWM Backdrop Host: {dwmOk} ({dwmDetail}) | PostPump={dwm.GetFactoryLoadState()}");
            Console.WriteLine($"DWM LiveEffectUpdate: {liveOk} | GlassConfig: Blur={layout.Config.BlurAmount}, Sat={layout.Config.SaturationPercent}%, LightOp={layout.Config.LightOpacityPercent}%, DarkOp={layout.Config.DarkOpacityPercent}%");

            using var theme = new ThemeService(startWatcher: false);
            var net = new NetworkService(layout);
            var bt = new BluetoothService();
            var focus = new FocusService();
            var proj = new ProjectionService();
            var mon = new MonitorService();
            var audio = new AudioService();

            var adapters = await net.GetAdaptersAsync();
            var primary = await net.GetPrimaryAdapterAsync();
            var netDetails = await net.GetAdapterDetailsAsync(primary?.Name ?? string.Empty);
            bool btRadio = await bt.IsRadioEnabledAsync();
            var btDevices = await bt.GetPairedDevicesAsync();
            string focusProfile = focus.GetCurrentProfile();
            var projMode = proj.GetCurrentMode();
            var monState = await mon.GetStateAsync();
            var volState = audio.GetMasterVolumeState();
            var outDevs = audio.GetActiveOutputDevices();
            var inDevs = audio.GetActiveInputDevices();

            Console.WriteLine($"Theme LightMode: {theme.IsLightMode}");
            Console.WriteLine($"Layout ConfigPath: {layout.ConfigPath} (exists={File.Exists(layout.ConfigPath)})");
            Console.WriteLine($"Network Adapters: {adapters.Count} | Primary: {primary?.Name} (Enabled={primary?.IsAdminEnabled}, Connected={primary?.IsConnected}, IsWifi={primary?.IsWifi}, SSID={primary?.ConnectedSsid})");
            Console.WriteLine($"Network Details ({netDetails.Name}): Speed={netDetails.LinkSpeedDisplay} | Profile={netDetails.NetworkCategoryDisplay} | IPv4={netDetails.IPv4} | IPv6={netDetails.IPv6}");
            Console.WriteLine($"Bluetooth Radio: {btRadio} | Paired Devices: {btDevices.Count}");
            foreach (var d in btDevices)
                Console.WriteLine($"  BT: {d.Name} | Connected={d.IsConnected} | Classic={d.IsClassic} | Audio={d.IsAudio}");
            Console.WriteLine($"Focus Profile: {focusProfile} (Active={focus.IsFocusActive()})");
            Console.WriteLine($"Projection Mode: {projMode}");
            Console.WriteLine($"Monitor: {monState.Description} | Brightness={monState.Brightness} | Input={monState.CurrentInputName} (0x{monState.CurrentInputCode:X2}) | Inputs={string.Join(", ", monState.Inputs.ConvertAll(i => $"{i.Name}(0x{i.Code:X2})"))}");
            Console.WriteLine($"Audio Master: {volState.VolumePercent}% (Muted={volState.IsMuted}) | Default={volState.DefaultOutputName}");
            Console.WriteLine($"Audio Active Outputs: {outDevs.Count}");
            foreach (var o in outDevs)
                Console.WriteLine($"  OUT: {o.Name} (Default={o.IsDefault})");
            Console.WriteLine($"Audio Active Inputs: {inDevs.Count}");
            foreach (var i in inDevs)
                Console.WriteLine($"  IN: {i.Name} (Default={i.IsDefault})");

            return dwmOk ? 0 : 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Self-test failed: {ex}");
            return 1;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _trayService?.Dispose();
        _themeService?.Dispose();
        base.OnExit(e);
    }
}
