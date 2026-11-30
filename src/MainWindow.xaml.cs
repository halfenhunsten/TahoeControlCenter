using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using TahoeControlCenter.Controls;
using TahoeControlCenter.Services;
using Drawing = System.Drawing;

namespace TahoeControlCenter;

public partial class MainWindow : Window
{
    public const string WindowTitleId = "TahoeControlCenter_HostWindow";
    private const uint WM_APP_TOGGLE = 0x8000 + 42;
    private const uint WM_HOTKEY = 0x0312;
    private const uint WM_SETTINGCHANGE = 0x001A;
    private const int HOTKEY_ID = 0x5443;
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_WIN = 0x0008;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint VK_C = 0x43;
    private const uint MONITOR_DEFAULTTOPRIMARY = 0x00000001;
    private const int DWMWA_CLOAK = 13;

    private const double ColWidth = 70.0;
    private const double Gap = 11.0;
    private const double Pill2x1Width = ColWidth * 2 + Gap; // 151.0
    private const double FullWidth = ColWidth * 4 + Gap * 3; // 313.0
    private const double PillHeight = 70.0;
    private const double MediaHeight = PillHeight * 2 + Gap; // 151.0
    private const double SliderHeight = 68.0;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("Shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private static void SetWindowCloaked(IntPtr hwnd, bool cloaked)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            int val = cloaked ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DWMWA_CLOAK, ref val, sizeof(int));
        }
        catch
        {
        }
    }

    private readonly LayoutService _layout;
    private readonly ThemeService _theme;
    private readonly NetworkService _network;
    private readonly BluetoothService _bluetooth;
    private readonly FocusService _focus;
    private readonly ProjectionService _projection;
    private readonly MonitorService _monitor;
    private readonly AudioService _audio;
    private readonly MediaService _media;
    private readonly DwmBackdropHost _dwmBackdrop = new();
    private readonly bool _screenshotMode;
    private readonly bool _forceLightScreenshot;

    private readonly List<LiquidGlassCard> _allCards = new();
    private WriteableBitmap? _previewBackdrop;
    private double _previewCaptureWidthDip = 349;
    private double _previewCaptureHeightDip = 700;

    private IntPtr _hwnd;
    private bool _isHandleReady;
    private bool _isEditMode;
    private string? _activeDrawer; // null, "bluetooth", "projection", "monitor", "audio", "network", "network_details"
    private bool _suppressDeactivateClose;
    private DateTime _lastDeactivatedHideUtc;
    private DateTime _lastToggleUtc;
    private bool _isOpening;
    private int _openSequence;
    private DateTime _lastOpenedUtc;
    private bool? _previewLightModeOverride;
    private AppearanceSettingsWindow? _appearanceWindow;

    // Live hardware state caches
    private NetworkAdapterInfo? _primaryAdapter;
    private NetworkAdapterDetails? _networkDetails;
    private WifiScanResult? _wifiScan;
    private string? _wifiPasswordPromptSsid;
    private string? _wifiConnectError;
    private bool _isWifiConnecting;
    private bool _isNetworkBusy;
    private bool _netBadgeClickHandled;
    private bool _btRadioOn;
    private bool _btBadgeClickHandled;
    private List<BluetoothDeviceItem> _btDevices = new();
    private bool _focusActive;
    private ProjectionMode _projMode = ProjectionMode.Internal;
    private MonitorState _monitorState = new("Monitor", 50, 0, 100, 0x0F, "DisplayPort", new());
    private int _volumePercent = 50;
    private bool _isMuted;
    private string _defaultOutputName = "Som";
    private bool _isDraggingBrightness;
    private bool _isDraggingVolume;

    // Drag reorder state
    private Point _dragStartPoint;
    private string? _draggingModuleId;
    private string? _draggingKind;
    private bool _isDraggingNow;

    // Dynamic UI references
    private readonly List<TextBlock> _primaryTextBlocks = new();
    private readonly List<TextBlock> _secondaryTextBlocks = new();
    private readonly List<System.Windows.Shapes.Path> _primaryIconPaths = new();
    private readonly List<System.Windows.Shapes.Path> _chevronPaths = new();
    private readonly List<Border> _sliderTrackBackgrounds = new();
    private readonly List<Border> _sliderFillBars = new();

    private TextBlock? _netTitle, _netSub;
    private Border? _netBadge;
    private System.Windows.Shapes.Path? _netIcon;

    private TextBlock? _btTitle, _btSub;
    private Border? _btBadge;
    private System.Windows.Shapes.Path? _btIcon;

    private TextBlock? _focusTitle, _focusSub;
    private Border? _focusBadge;
    private System.Windows.Shapes.Path? _focusIcon;
    private LiquidGlassCard? _focusCard;

    private LiquidGlassCard? _projCard;
    private System.Windows.Shapes.Path? _projIcon;

    private LiquidGlassCard? _darkCard;
    private System.Windows.Shapes.Path? _darkIcon;

    private TextBlock? _monSub;
    private Border? _monBadge;
    private System.Windows.Shapes.Path? _monIcon;

    private TextBlock? _audioSub;
    private Border? _audioBadge;
    private Viewbox? _audioBadgeIcon;

    private Image? _mediaArtImg;
    private Border? _mediaArtPlaceholder;
    private Border? _mediaAirPlayBtn;
    private Viewbox? _mediaAirPlayIcon;
    private TextBlock? _mediaTitle, _mediaArtist;
    private System.Windows.Shapes.Path? _mediaPlayIcon;

    private TextBlock? _brightnessPctText;
    private Border? _brightnessFill;
    private Grid? _brightnessTrackGrid;

    private TextBlock? _volumePctText;
    private Border? _volumeFill;
    private Grid? _volumeTrackGrid;
    private System.Windows.Shapes.Path? _volumeSpeakerIcon;
    private Border? _volumeAirPlayBtn;
    private Viewbox? _volumeAirPlayIcon;

    public MainWindow(
        LayoutService layout,
        ThemeService theme,
        NetworkService network,
        BluetoothService bluetooth,
        FocusService focus,
        ProjectionService projection,
        MonitorService monitor,
        AudioService audio,
        MediaService media,
        bool screenshotMode = false,
        bool forceLightScreenshot = false)
    {
        InitializeComponent();

        _layout = layout;
        _theme = theme;
        _network = network;
        _bluetooth = bluetooth;
        _focus = focus;
        _projection = projection;
        _monitor = monitor;
        _audio = audio;
        _media = media;
        _screenshotMode = screenshotMode;
        _forceLightScreenshot = forceLightScreenshot;

        _media.MediaChanged += snap => Dispatcher.Invoke(() => UpdateMediaUi(snap));
        _theme.ThemeChanged += _ => Dispatcher.Invoke(() =>
        {
            ApplyThemeToAllCards(animate: IsVisible && !_screenshotMode);
            if (_activeDrawer != null)
                RenderDrawer(_activeDrawer);
        });

        Activated += (_, _) =>
        {
            if (IsVisible && !_screenshotMode)
                _dwmBackdrop.EnsureZOrderBehind(_hwnd);
        };

        SizeChanged += (_, _) =>
        {
            if (IsVisible && !_screenshotMode && !_isOpening)
                SyncDwmBackdropAndPills();
        };

        Deactivated += (_, _) =>
        {
            if (_screenshotMode || _suppressDeactivateClose || _isEditMode || !IsVisible || _isOpening)
                return;

            if ((DateTime.UtcNow - _lastOpenedUtc).TotalMilliseconds < 220)
            {
                Dispatcher.BeginInvoke(() =>
                {
                    if (IsVisible && !_isOpening)
                    {
                        Activate();
                        SetForegroundWindow(_hwnd);
                    }
                }, DispatcherPriority.Input);
                return;
            }

            _lastDeactivatedHideUtc = DateTime.UtcNow;
            HidePopup();
        };

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                if (_activeDrawer != null)
                {
                    CloseDrawer();
                    e.Handled = true;
                }
                else if (_isEditMode)
                {
                    _isEditMode = false;
                    RebuildGrid();
                    e.Handled = true;
                }
                else
                {
                    HidePopup();
                    e.Handled = true;
                }
            }
        };

        ApplyConfiguredAlphas(_layout.Config.LightOpacityPercent, _layout.Config.DarkOpacityPercent);
        RebuildGrid();
        _ = _media.InitializeAsync();
    }

    public void EnsureHandleInitialized()
    {
        if (_isHandleReady) return;
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        var src = HwndSource.FromHwnd(_hwnd);
        src?.AddHook(WndProc);

        if (!_screenshotMode)
        {
            _dwmBackdrop.Initialize((float)_layout.Config.BlurAmount, _layout.Config.SaturationPercent / 100f);
            RegisterHotKey(_hwnd, HOTKEY_ID, MOD_ALT | MOD_WIN | MOD_NOREPEAT, VK_C);
        }

        _isHandleReady = true;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_APP_TOGGLE || (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID))
        {
            TogglePopup();
            handled = true;
        }
        else if (msg == WM_SETTINGCHANGE)
        {
            _theme.Refresh();
        }
        return IntPtr.Zero;
    }

    public void HandleTrayClick()
    {
        if (IsVisible)
            return;
        if ((DateTime.UtcNow - _lastDeactivatedHideUtc).TotalMilliseconds < 420)
            return;
        ShowPopup();
    }

    public void TogglePopup()
    {
        var now = DateTime.UtcNow;
        if ((now - _lastToggleUtc).TotalMilliseconds < 250)
            return;
        _lastToggleUtc = now;

        if (IsVisible)
            HidePopup();
        else
            ShowPopup();
    }

    public void OpenInEditMode()
    {
        _activeDrawer = null;
        _isEditMode = true;
        RebuildGrid();
        if (!IsVisible) ShowPopup();
    }

    public void ShowPopup()
    {
        EnsureHandleInitialized();
        _isOpening = true;
        int openSeq = ++_openSequence;

        _activeDrawer = null;
        DrawerOverlay.Visibility = Visibility.Collapsed;
        MainLayoutPanel.Visibility = Visibility.Visible;
        _theme.Refresh();

        PositionTopRight();
        ApplyThemeToAllCards();

        RootCanvas.BeginAnimation(OpacityProperty, null);
        RootCanvas.Opacity = 0;
        SetWindowCloaked(_hwnd, true);

        Show();
        UpdateLayout();
        PositionTopRight();
        PrepareDwmPillsOnly();

        Dispatcher.BeginInvoke(() =>
        {
            if (openSeq != _openSequence || !IsVisible)
                return;

            _lastOpenedUtc = DateTime.UtcNow;
            Activate();
            SetForegroundWindow(_hwnd);

            UpdateLayout();
            var (dpiX, dpiY) = GetMonitorDpiScale();
            double wDip = ActualWidth > 10 ? ActualWidth : Width;
            double hDip = ActualHeight > 10 ? ActualHeight : 540;
            int xPx = (int)Math.Round(Left * dpiX);
            int yPx = (int)Math.Round(Top * dpiY);
            int wPx = (int)Math.Round(wDip * dpiX);
            int hPx = (int)Math.Round(hDip * dpiY);

            PrepareDwmPillsOnly();
            _dwmBackdrop.ShowBehind(_hwnd, xPx, yPx, wPx, hPx);

            SetWindowCloaked(_hwnd, false);
            RootCanvas.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
            _isOpening = false;
        }, DispatcherPriority.Loaded);

        _ = RefreshAllHardwareAsync();
    }

    public void HidePopup()
    {
        _openSequence++;
        _isOpening = false;
        SetWindowCloaked(_hwnd, true);
        RootCanvas.BeginAnimation(OpacityProperty, null);
        RootCanvas.Opacity = 0;
        _activeDrawer = null;
        _isEditMode = false;
        _dwmBackdrop.Hide();
        Hide();
    }

    private void PositionTopRight()
    {
        UpdateLayout();
        double screenW = SystemParameters.PrimaryScreenWidth;
        double w = Width;
        Left = Math.Max(8, screenW - w - 8);
        Top = 30;
    }

    private (double DpiX, double DpiY) GetMonitorDpiScale()
    {
        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget != null)
            return (source.CompositionTarget.TransformToDevice.M11, source.CompositionTarget.TransformToDevice.M22);

        try
        {
            IntPtr hMon = MonitorFromPoint(new POINT { X = 0, Y = 0 }, MONITOR_DEFAULTTOPRIMARY);
            if (hMon != IntPtr.Zero && GetDpiForMonitor(hMon, 0, out uint dx, out uint dy) == 0 && dx > 0 && dy > 0)
                return (dx / 96.0, dy / 96.0);
        }
        catch
        {
        }
        return (1.0, 1.0);
    }

    private void PrepareDwmPillsOnly()
    {
        if (_screenshotMode || !IsVisible || !_dwmBackdrop.IsReady || _hwnd == IntPtr.Zero)
            return;

        UpdateLayout();
        var (dpiX, dpiY) = GetMonitorDpiScale();
        var pills = new List<PillBackdropRect>(_allCards.Count);
        foreach (var card in _allCards)
        {
            if (!card.IsVisible || card.ActualWidth < 2 || card.ActualHeight < 2)
                continue;
            try
            {
                Point tl = card.TranslatePoint(new Point(0, 0), this);
                float cx = (float)(tl.X * dpiX);
                float cy = (float)(tl.Y * dpiY);
                float cw = (float)(card.ActualWidth * dpiX);
                float ch = (float)(card.ActualHeight * dpiY);
                float cr = (float)(Math.Min(card.CardCornerRadius, Math.Min(card.ActualWidth, card.ActualHeight) * 0.5) * dpiX);
                pills.Add(new PillBackdropRect(cx, cy, cw, ch, cr));
            }
            catch
            {
            }
        }
        _dwmBackdrop.SyncPills(pills);
    }

    private void SyncDwmBackdropAndPills()
    {
        if (_screenshotMode)
        {
            SyncPreviewBackdrops();
            return;
        }

        if (_isOpening || !IsVisible || !_dwmBackdrop.IsReady || _hwnd == IntPtr.Zero)
            return;

        PrepareDwmPillsOnly();

        var (dpiX, dpiY) = GetMonitorDpiScale();
        double wDip = ActualWidth > 10 ? ActualWidth : Width;
        double hDip = ActualHeight > 10 ? ActualHeight : 540;

        int xPx = (int)Math.Round(Left * dpiX);
        int yPx = (int)Math.Round(Top * dpiY);
        int wPx = (int)Math.Round(wDip * dpiX);
        int hPx = (int)Math.Round(hDip * dpiY);

        _dwmBackdrop.ShowBehind(_hwnd, xPx, yPx, wPx, hPx);
    }

    private void SyncPreviewBackdrops()
    {
        if (_previewBackdrop == null) return;
        foreach (var card in _allCards)
        {
            card.SetPreviewBackdrop(_previewBackdrop, this, _previewCaptureWidthDip, _previewCaptureHeightDip);
        }
    }

    public async Task RefreshAllHardwareAsync()
    {
        var netTask = _network.GetPrimaryAdapterAsync();
        var btRadioTask = _bluetooth.IsRadioEnabledAsync();
        var btDevTask = _bluetooth.GetPairedDevicesAsync();
        var monTask = _monitor.GetStateAsync();
        var mediaTask = _media.RefreshAsync();

        bool focus = await Task.Run(() => _focus.IsFocusActive());
        var proj = await Task.Run(() => _projection.GetCurrentMode());
        var vol = await Task.Run(() => _audio.GetMasterVolumeState());

        _primaryAdapter = await netTask;
        _btRadioOn = await btRadioTask;
        _btDevices = await btDevTask;
        _monitorState = await monTask;
        await mediaTask;

        _focusActive = focus;
        _projMode = proj;
        _volumePercent = vol.VolumePercent;
        _isMuted = vol.IsMuted;
        _defaultOutputName = vol.DefaultOutputName;

        UpdateAllDynamicUi();
        if (_activeDrawer != null)
            RenderDrawer(_activeDrawer);
    }

    public async Task CaptureScreenshotAndExitAsync(string outputPath)
    {
        EnsureHandleInitialized();
        PositionTopRight();

        await RefreshAllHardwareAsync();
        ApplyThemeToAllCards();

        RootCanvas.BeginAnimation(OpacityProperty, null);
        RootCanvas.Opacity = 1;
        SetWindowCloaked(_hwnd, false);
        Show();
        UpdateLayout();
        await Task.Delay(250);
        UpdateLayout();

        string? dir = System.IO.Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var (dpiX, dpiY) = GetMonitorDpiScale();
        int pw = Math.Max(1, (int)Math.Round(ActualWidth * dpiX));
        int ph = Math.Max(1, (int)Math.Round(ActualHeight * dpiY));

        var sampleBg = CreateSampleTahoeBackdrop(pw, ph, EffectiveLightMode);
        _previewBackdrop = sampleBg;
        _previewCaptureWidthDip = ActualWidth;
        _previewCaptureHeightDip = ActualHeight;
        SyncPreviewBackdrops();
        ApplyThemeToAllCards();
        UpdateLayout();

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawImage(sampleBg, new Rect(0, 0, ActualWidth, ActualHeight));
            dc.DrawRectangle(new VisualBrush(RootCanvas), null,
                new Rect(RootCanvas.Margin.Left, RootCanvas.Margin.Top, RootCanvas.ActualWidth, RootCanvas.ActualHeight));
        }
        var rtb = new RenderTargetBitmap(pw, ph, 96 * dpiX, 96 * dpiY, PixelFormats.Pbgra32);
        rtb.Render(dv);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(outputPath);
        encoder.Save(fs);
        Hide();
    }

    private static WriteableBitmap CreateSampleTahoeBackdrop(int w, int h, bool light)
    {
        var wb = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null);
        byte[] buf = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            double ny = (double)y / Math.Max(1, h - 1);
            for (int x = 0; x < w; x++)
            {
                double nx = (double)x / Math.Max(1, w - 1);
                double wave = Math.Sin(nx * 3.1 + ny * 2.2) * 0.5 + 0.5;
                byte r, g, b;
                if (light)
                {
                    r = (byte)Math.Clamp(72 + wave * 68 + (1 - ny) * 32, 0, 255);
                    g = (byte)Math.Clamp(135 + wave * 58 + nx * 24, 0, 255);
                    b = (byte)Math.Clamp(190 + (1 - ny) * 42 + wave * 18, 0, 255);
                }
                else
                {
                    r = (byte)Math.Clamp(16 + wave * 34 + (1 - ny) * 24, 0, 255);
                    g = (byte)Math.Clamp(44 + wave * 52 + nx * 28, 0, 255);
                    b = (byte)Math.Clamp(110 + (1 - ny) * 85 + wave * 32, 0, 255);
                }
                int idx = (y * w + x) * 4;
                buf[idx] = b;
                buf[idx + 1] = g;
                buf[idx + 2] = r;
                buf[idx + 3] = 255;
            }
        }
        wb.WritePixels(new Int32Rect(0, 0, w, h), buf, w * 4, 0);
        return wb;
    }

    private bool EffectiveLightMode => _screenshotMode
        ? _forceLightScreenshot
        : (_previewLightModeOverride ?? _layout.Config.ThemeOverride switch
        {
            "Light" => true,
            "Dark" => false,
            _ => _theme.IsLightMode
        });

    private static void ApplyConfiguredAlphas(int lightOpacityPercent, int darkOpacityPercent)
    {
        LiquidGlassCard.LightGlassTintAlpha = (byte)Math.Round(Math.Clamp(lightOpacityPercent, 0, 100) * 2.55);
        LiquidGlassCard.DarkGlassTintAlpha = (byte)Math.Round(Math.Clamp(darkOpacityPercent, 0, 100) * 2.55);
    }

    private void ApplyGlassSettingsLive(double blurAmount, int saturationPercent, int lightOpacityPercent, int darkOpacityPercent)
    {
        ApplyConfiguredAlphas(lightOpacityPercent, darkOpacityPercent);
        _dwmBackdrop.UpdateEffectParameters((float)blurAmount, saturationPercent / 100f);
        ApplyThemeToAllCards(animate: false);
        if (_activeDrawer != null)
            RenderDrawer(_activeDrawer);
    }

    public void OpenAppearanceSettings()
    {
        if (_appearanceWindow != null)
        {
            _appearanceWindow.Activate();
            return;
        }

        _suppressDeactivateClose = true;
        if (!IsVisible)
            ShowPopup();

        var cfg = _layout.Config;
        var win = new AppearanceSettingsWindow(
            cfg.BlurAmount,
            cfg.SaturationPercent,
            cfg.LightOpacityPercent,
            cfg.DarkOpacityPercent,
            onLiveChange: (blur, sat, lightOp, darkOp) =>
                Dispatcher.Invoke(() => ApplyGlassSettingsLive(blur, sat, lightOp, darkOp)),
            onPreviewThemeChange: previewLight => Dispatcher.Invoke(() =>
            {
                _previewLightModeOverride = previewLight;
                ApplyThemeToAllCards(animate: false);
                if (_activeDrawer != null)
                    RenderDrawer(_activeDrawer);
            }),
            onSave: (blur, sat, lightOp, darkOp) => Dispatcher.Invoke(() =>
            {
                _layout.Config.BlurAmount = blur;
                _layout.Config.SaturationPercent = sat;
                _layout.Config.LightOpacityPercent = lightOp;
                _layout.Config.DarkOpacityPercent = darkOp;
                _layout.Save();
                ApplyGlassSettingsLive(blur, sat, lightOp, darkOp);
            }));

        win.Left = Math.Max(12, Left - win.Width - 12);
        win.Top = Top;
        win.Closed += (_, _) =>
        {
            _appearanceWindow = null;
            _previewLightModeOverride = null;
            var c = _layout.Config;
            ApplyGlassSettingsLive(c.BlurAmount, c.SaturationPercent, c.LightOpacityPercent, c.DarkOpacityPercent);
            _suppressDeactivateClose = false;
            if (IsVisible)
            {
                Activate();
                SetForegroundWindow(_hwnd);
            }
        };

        _appearanceWindow = win;
        win.Show();
        win.Activate();
    }

    // Always white text & icons in both Light and Dark mode (matching macOS Tahoe reference)
    private static readonly Color PrimaryWhite = Color.FromArgb(248, 255, 255, 255);
    private static readonly Color SecondaryWhite = Color.FromArgb(208, 255, 255, 255);
    private Color InactiveBadgeBg => EffectiveLightMode ? Color.FromArgb(52, 255, 255, 255) : Color.FromArgb(48, 255, 255, 255);
    private static readonly Color ActiveBlue = Color.FromRgb(10, 132, 255);

    private static DropShadowEffect CreateSubtleTextShadow()
    {
        var fx = new DropShadowEffect
        {
            Color = Colors.Black,
            BlurRadius = 4,
            ShadowDepth = 0.8,
            Direction = 270,
            Opacity = 0.28
        };
        fx.Freeze();
        return fx;
    }

    private void ApplyThemeToAllCards(bool animate = false)
    {
        bool light = EffectiveLightMode;
        foreach (var card in _allCards)
            card.ApplyTheme(light, animate);
        UpdateAllDynamicUi(animate);
    }

    // =========================================================================
    // GRID BUILDER & REORDERABLE MODULES
    // =========================================================================

    private void RebuildGrid()
    {
        _allCards.Clear();
        _primaryTextBlocks.Clear();
        _secondaryTextBlocks.Clear();
        _primaryIconPaths.Clear();
        _chevronPaths.Clear();
        _sliderTrackBackgrounds.Clear();
        _sliderFillBars.Clear();
        MainLayoutPanel.Children.Clear();

        var cfg = _layout.Config;
        foreach (string rowId in cfg.RowOrder)
        {
            UIElement? rowElem = rowId switch
            {
                "top_block" => BuildTopBlock(cfg),
                "row_focus_circles" => BuildFocusCirclesRow(cfg),
                "row_monitor_audio" => BuildMonitorAudioRow(cfg),
                "slider_display" => WrapRowWithEditHandle("slider_display", BuildDisplaySliderCard()),
                "slider_sound" => WrapRowWithEditHandle("slider_sound", BuildSoundSliderCard()),
                _ => null
            };

            if (rowElem != null)
                MainLayoutPanel.Children.Add(rowElem);
        }

        MainLayoutPanel.Children.Add(BuildFooterBar());

        ApplyThemeToAllCards();
        UpdateAllDynamicUi();
        Dispatcher.BeginInvoke(SyncDwmBackdropAndPills, DispatcherPriority.Loaded);
    }

    private UIElement WrapRowWithEditHandle(string rowId, FrameworkElement content)
    {
        var container = new Grid { Margin = new Thickness(0, 0, 0, Gap), Tag = rowId, ClipToBounds = false };
        container.Children.Add(content);

        if (_isEditMode)
        {
            var arrows = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 4, 8, 0)
            };
            arrows.Children.Add(CreateMiniRowMoveBtn("↑", () => MoveRowDelta(rowId, -1)));
            arrows.Children.Add(CreateMiniRowMoveBtn("↓", () => MoveRowDelta(rowId, 1)));
            container.Children.Add(arrows);
        }

        return container;
    }

    private Button CreateMiniRowMoveBtn(string label, Action onClick)
    {
        var b = new Button
        {
            Content = label,
            Width = 20,
            Height = 20,
            Margin = new Thickness(2, 0, 0, 0),
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromArgb(145, 25, 30, 40)),
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand
        };
        b.Click += (_, e) => { e.Handled = true; onClick(); };
        return b;
    }

    private void MoveRowDelta(string rowId, int delta)
    {
        var order = _layout.Config.RowOrder;
        int idx = order.IndexOf(rowId);
        int next = idx + delta;
        if (idx < 0 || next < 0 || next >= order.Count) return;
        _layout.MoveRow(rowId, order[next]);
        RebuildGrid();
    }

    private UIElement BuildTopBlock(ControlLayoutConfig cfg)
    {
        var grid = new Grid { Width = FullWidth, ClipToBounds = false };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Pill2x1Width) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gap) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Pill2x1Width) });

        var leftStack = new StackPanel { Orientation = Orientation.Vertical, ClipToBounds = false };
        var p0 = Create2x1ModuleCard(cfg.TopLeftPills[0]);
        p0.Margin = new Thickness(0, 0, 0, Gap);
        var p1 = Create2x1ModuleCard(cfg.TopLeftPills[1]);
        leftStack.Children.Add(p0);
        leftStack.Children.Add(p1);

        var mediaCard = BuildMediaCard();

        int stackCol = cfg.SwapTopColumns ? 2 : 0;
        int mediaCol = cfg.SwapTopColumns ? 0 : 2;
        Grid.SetColumn(leftStack, stackCol);
        Grid.SetColumn(mediaCard, mediaCol);

        grid.Children.Add(leftStack);
        grid.Children.Add(mediaCard);

        return WrapRowWithEditHandle("top_block", grid);
    }

    private UIElement BuildFocusCirclesRow(ControlLayoutConfig cfg)
    {
        var grid = new Grid { Width = FullWidth, ClipToBounds = false };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Pill2x1Width) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gap) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Pill2x1Width) });

        var pillCard = Create2x1ModuleCard(cfg.MiddleRow2x1Pills[0]);

        var circlesGrid = new Grid { Width = Pill2x1Width, ClipToBounds = false };
        circlesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ColWidth) });
        circlesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gap) });
        circlesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ColWidth) });

        var c0 = Create1x1CircleCard(cfg.CircleButtons[0]);
        var c1 = Create1x1CircleCard(cfg.CircleButtons[1]);
        Grid.SetColumn(c0, 0);
        Grid.SetColumn(c1, 2);
        circlesGrid.Children.Add(c0);
        circlesGrid.Children.Add(c1);

        Grid.SetColumn(pillCard, cfg.FocusRowCirclesOnLeft ? 2 : 0);
        Grid.SetColumn(circlesGrid, cfg.FocusRowCirclesOnLeft ? 0 : 2);

        grid.Children.Add(pillCard);
        grid.Children.Add(circlesGrid);

        return WrapRowWithEditHandle("row_focus_circles", grid);
    }

    private UIElement BuildMonitorAudioRow(ControlLayoutConfig cfg)
    {
        var grid = new Grid { Width = FullWidth, ClipToBounds = false };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Pill2x1Width) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gap) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Pill2x1Width) });

        var leftCard = Create2x1ModuleCard(cfg.MiddleRow2x1Pills[1]);
        var rightCard = Create2x1ModuleCard(cfg.MiddleRow2x1Pills[2]);
        Grid.SetColumn(leftCard, 0);
        Grid.SetColumn(rightCard, 2);
        grid.Children.Add(leftCard);
        grid.Children.Add(rightCard);

        return WrapRowWithEditHandle("row_monitor_audio", grid);
    }

    private LiquidGlassCard Create2x1ModuleCard(string moduleId) => moduleId switch
    {
        "network" => BuildNetworkCard(),
        "bluetooth" => BuildBluetoothCard(),
        "focus" => BuildFocusCard(),
        "monitor" => BuildMonitorCard(),
        "audio" => BuildAudioCard(),
        _ => BuildFocusCard()
    };

    private LiquidGlassCard Create1x1CircleCard(string moduleId) => moduleId switch
    {
        "projection" => BuildProjectionCard(),
        "darkmode" => BuildDarkModeCard(),
        _ => BuildProjectionCard()
    };

    private LiquidGlassCard CreateBaseCard(string moduleId, string dragKind, double w, double h, double cornerRadius, bool isInteractiveTile = true)
    {
        var card = new LiquidGlassCard
        {
            ModuleId = moduleId,
            DragKind = dragKind,
            Width = w,
            Height = h,
            CardCornerRadius = cornerRadius,
            IsInteractiveTile = isInteractiveTile,
            IsEditMode = _isEditMode,
            AllowDrop = _isEditMode
        };
        card.ApplyTheme(EffectiveLightMode);
        WireDragReorder(card);
        _allCards.Add(card);
        return card;
    }

    private (Grid Root, Border Badge, System.Windows.Shapes.Path Icon, TextBlock Title, TextBlock Sub) CreatePill2x1Layout(
        Geometry iconGeom, string title, string subtitle, bool hasChevron = false)
    {
        var root = new Grid { Margin = new Thickness(9, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (hasChevron)
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });

        var badge = new Border
        {
            Width = 46,
            Height = 46,
            CornerRadius = new CornerRadius(23),
            VerticalAlignment = VerticalAlignment.Center
        };
        var icon = new System.Windows.Shapes.Path
        {
            Data = iconGeom,
            Width = 19,
            Height = 19,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        badge.Child = icon;
        Grid.SetColumn(badge, 0);

        var textStack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Effect = CreateSubtleTextShadow()
        };
        var titleTb = new TextBlock
        {
            Text = title,
            FontSize = 11.8,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var subTb = new TextBlock
        {
            Text = subtitle,
            FontSize = 11.2,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 1, 0, 0)
        };
        _primaryTextBlocks.Add(titleTb);
        _secondaryTextBlocks.Add(subTb);
        textStack.Children.Add(titleTb);
        textStack.Children.Add(subTb);
        Grid.SetColumn(textStack, 2);

        root.Children.Add(badge);
        root.Children.Add(textStack);

        if (hasChevron)
        {
            var chev = new System.Windows.Shapes.Path
            {
                Data = TahoeIcons.ChevronRight,
                Width = 7,
                Height = 11,
                Stroke = new SolidColorBrush(SecondaryWhite),
                StrokeThickness = 1.8,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            _chevronPaths.Add(chev);
            Grid.SetColumn(chev, 3);
            root.Children.Add(chev);
        }

        return (root, badge, icon, titleTb, subTb);
    }

    private LiquidGlassCard BuildNetworkCard()
    {
        var card = CreateBaseCard("network", "2x1", Pill2x1Width, PillHeight, PillHeight / 2);
        var (root, badge, icon, title, sub) = CreatePill2x1Layout(TahoeIcons.NetworkCable, Loc.T("Rede", "Network"), Loc.T("Conectado", "Connected"), hasChevron: true);
        badge.Cursor = Cursors.Hand;
        badge.ToolTip = Loc.T("Clique para ativar/desativar · Clique no card para ver detalhes", "Click badge to toggle · Click card for details");
        _netBadge = badge;
        _netIcon = icon;
        _netTitle = title;
        _netSub = sub;
        card.Content = root;

        badge.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (_isEditMode) return;
            _netBadgeClickHandled = true;
            e.Handled = true;
            card.CancelOuterClickPulse();
        };

        badge.PreviewMouseLeftButtonUp += async (_, e) =>
        {
            if (_isEditMode || _isDraggingNow) return;
            if (!_netBadgeClickHandled) return;
            _netBadgeClickHandled = false;
            e.Handled = true;
            await TogglePrimaryNetworkAdapterAsync();
        };

        card.MouseLeftButtonUp += (_, e) =>
        {
            if (_netBadgeClickHandled)
            {
                _netBadgeClickHandled = false;
                return;
            }
            if (_isEditMode || _isDraggingNow) return;
            e.Handled = true;
            OpenDrawer("network_details");
        };

        card.MouseRightButtonUp += (_, e) =>
        {
            if (_isEditMode) return;
            e.Handled = true;
            OpenDrawer("network");
        };

        return card;
    }

    private async Task TogglePrimaryNetworkAdapterAsync()
    {
        if (_isNetworkBusy) return;
        var target = _primaryAdapter?.Name ?? _layout.Config.PreferredNetworkAdapter;
        _isNetworkBusy = true;
        if (_netSub != null) _netSub.Text = Loc.T("Alternando...", "Switching...");
        var res = await _network.ToggleAdapterAsync(target);
        _primaryAdapter = res.Updated ?? await _network.GetPrimaryAdapterAsync();
        _isNetworkBusy = false;
        UpdateNetworkUi();
    }

    private LiquidGlassCard BuildBluetoothCard()
    {
        var card = CreateBaseCard("bluetooth", "2x1", Pill2x1Width, PillHeight, PillHeight / 2);
        var (root, badge, icon, title, sub) = CreatePill2x1Layout(TahoeIcons.Bluetooth, "Bluetooth", Loc.T("Ativado", "On"), hasChevron: true);
        _btBadge = badge;
        _btIcon = icon;
        _btTitle = title;
        _btSub = sub;
        badge.Cursor = Cursors.Hand;
        badge.ToolTip = Loc.T("Clique para ligar/desligar Bluetooth · Clique no card para ver dispositivos", "Click badge to toggle Bluetooth · Click card for devices");
        card.Content = root;

        badge.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (_isEditMode) return;
            _btBadgeClickHandled = true;
            e.Handled = true;
            card.CancelOuterClickPulse();
        };

        badge.PreviewMouseLeftButtonUp += async (_, e) =>
        {
            if (_isEditMode || _isDraggingNow) return;
            if (!_btBadgeClickHandled) return;
            _btBadgeClickHandled = false;
            e.Handled = true;
            await _bluetooth.SetRadioEnabledAsync(!_btRadioOn);
            _btRadioOn = await _bluetooth.IsRadioEnabledAsync();
            _btDevices = await _bluetooth.GetPairedDevicesAsync();
            UpdateBluetoothUi();
        };

        card.MouseLeftButtonUp += (_, e) =>
        {
            if (_btBadgeClickHandled)
            {
                _btBadgeClickHandled = false;
                return;
            }
            if (_isEditMode || _isDraggingNow) return;
            e.Handled = true;
            OpenDrawer("bluetooth");
        };

        return card;
    }

    private LiquidGlassCard BuildFocusCard()
    {
        var card = CreateBaseCard("focus", "2x1", Pill2x1Width, PillHeight, PillHeight / 2);
        var (root, badge, icon, title, sub) = CreatePill2x1Layout(TahoeIcons.Moon, Loc.T("Foco", "Focus"), Loc.T("Desativado", "Off"));
        badge.IsHitTestVisible = false;
        _focusCard = card;
        _focusBadge = badge;
        _focusIcon = icon;
        _focusTitle = title;
        _focusSub = sub;
        title.FontSize = 13.0;
        card.Content = root;

        card.MouseLeftButtonUp += async (_, e) =>
        {
            if (_isEditMode || _isDraggingNow) return;
            e.Handled = true;
            _focusActive = await Task.Run(() => _focus.ToggleFocus());
            UpdateFocusUi();
        };

        return card;
    }

    private LiquidGlassCard BuildProjectionCard()
    {
        var card = CreateBaseCard("projection", "1x1", ColWidth, PillHeight, ColWidth / 2);
        var icon = new System.Windows.Shapes.Path
        {
            Data = TahoeIcons.Projection,
            Width = 24,
            Height = 24,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        _projCard = card;
        _projIcon = icon;
        card.ToolTip = Loc.T("Projetar / Espelhar Tela", "Screen Mirroring");
        card.Content = icon;

        card.MouseLeftButtonUp += (_, e) =>
        {
            if (_isEditMode || _isDraggingNow) return;
            e.Handled = true;
            OpenDrawer("projection");
        };

        return card;
    }

    private LiquidGlassCard BuildDarkModeCard()
    {
        var card = CreateBaseCard("darkmode", "1x1", ColWidth, PillHeight, ColWidth / 2);
        var icon = new System.Windows.Shapes.Path
        {
            Data = TahoeIcons.DarkMode,
            Width = 24,
            Height = 24,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        _darkCard = card;
        _darkIcon = icon;
        card.ToolTip = Loc.T("Alternar Modo Claro / Escuro", "Toggle Light / Dark Mode");
        card.Content = icon;

        card.MouseLeftButtonUp += (_, e) =>
        {
            if (_isEditMode || _isDraggingNow) return;
            e.Handled = true;
            _theme.ToggleDarkMode();
        };

        return card;
    }

    private LiquidGlassCard BuildMonitorCard()
    {
        var card = CreateBaseCard("monitor", "2x1", Pill2x1Width, PillHeight, PillHeight / 2);
        var (root, badge, icon, title, sub) = CreatePill2x1Layout(TahoeIcons.MonitorInput, Loc.T("Monitor", "Display"), "DisplayPort", hasChevron: true);
        badge.IsHitTestVisible = false;
        _monBadge = badge;
        _monIcon = icon;
        _monSub = sub;
        card.Content = root;

        card.MouseLeftButtonUp += (_, e) =>
        {
            if (_isEditMode || _isDraggingNow) return;
            e.Handled = true;
            OpenDrawer("monitor");
        };

        return card;
    }

    private LiquidGlassCard BuildAudioCard()
    {
        var card = CreateBaseCard("audio", "2x1", Pill2x1Width, PillHeight, PillHeight / 2);
        var (root, badge, dummyIcon, title, sub) = CreatePill2x1Layout(TahoeIcons.SpeakerHigh, Loc.T("Áudio", "Sound"), Loc.T("Alto-falantes", "Speakers"), hasChevron: true);
        badge.IsHitTestVisible = false;
        _audioBadgeIcon = TahoeIcons.CreateAirPlayAudioIcon(20, new SolidColorBrush(ActiveBlue));
        badge.Child = _audioBadgeIcon;
        _audioBadge = badge;
        _audioSub = sub;
        card.Content = root;

        card.MouseLeftButtonUp += (_, e) =>
        {
            if (_isEditMode || _isDraggingNow) return;
            e.Handled = true;
            OpenDrawer("audio");
        };

        return card;
    }

    private LiquidGlassCard BuildMediaCard()
    {
        var card = CreateBaseCard("media", "media", Pill2x1Width, MediaHeight, 30, isInteractiveTile: false);

        var grid = new Grid { Margin = new Thickness(13) };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });

        var topRow = new Grid();
        var artContainer = new Grid
        {
            Width = 46,
            Height = 46,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
        _mediaArtPlaceholder = new Border
        {
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(InactiveBadgeBg)
        };
        _mediaArtImg = new Image
        {
            Stretch = Stretch.UniformToFill,
            Clip = new RectangleGeometry(new Rect(0, 0, 46, 46), 12, 12),
            Visibility = Visibility.Collapsed
        };
        artContainer.Children.Add(_mediaArtPlaceholder);
        artContainer.Children.Add(_mediaArtImg);

        _mediaAirPlayIcon = TahoeIcons.CreateAirPlayAudioIcon(16, new SolidColorBrush(PrimaryWhite));
        _mediaAirPlayBtn = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(15),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Background = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
            Cursor = Cursors.Hand,
            ToolTip = Loc.T("Escolher Saída e Entrada de Áudio", "Choose Audio Output & Input"),
            Child = _mediaAirPlayIcon
        };
        WireSmoothButtonFeedback(_mediaAirPlayBtn, () =>
        {
            if (!_isEditMode) OpenDrawer("audio");
            return Task.CompletedTask;
        });

        topRow.Children.Add(artContainer);
        topRow.Children.Add(_mediaAirPlayBtn);
        Grid.SetRow(topRow, 0);

        var textStack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Effect = CreateSubtleTextShadow()
        };
        _mediaTitle = new TextBlock
        {
            Text = Loc.T("Não Reproduzindo", "Not Playing"),
            FontSize = 13.2,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        _mediaArtist = new TextBlock
        {
            Text = string.Empty,
            FontSize = 11.4,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 1, 0, 0)
        };
        textStack.Children.Add(_mediaTitle);
        textStack.Children.Add(_mediaArtist);
        Grid.SetRow(textStack, 1);

        var transport = new Grid { VerticalAlignment = VerticalAlignment.Bottom };
        transport.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        transport.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        transport.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var prevBtn = CreateMediaIconButton(TahoeIcons.Previous, 16, async () =>
        {
            if (!_isEditMode) await _media.PreviousAsync();
        });
        _mediaPlayIcon = new System.Windows.Shapes.Path
        {
            Data = TahoeIcons.Play,
            Width = 18,
            Height = 18,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        var playBtn = CreateMediaIconButtonFromPath(_mediaPlayIcon, async () =>
        {
            if (!_isEditMode) await _media.TogglePlayPauseAsync();
        });
        var nextBtn = CreateMediaIconButton(TahoeIcons.Next, 16, async () =>
        {
            if (!_isEditMode) await _media.NextAsync();
        });

        Grid.SetColumn(prevBtn, 0);
        Grid.SetColumn(playBtn, 1);
        Grid.SetColumn(nextBtn, 2);
        transport.Children.Add(prevBtn);
        transport.Children.Add(playBtn);
        transport.Children.Add(nextBtn);
        Grid.SetRow(transport, 2);

        grid.Children.Add(topRow);
        grid.Children.Add(textStack);
        grid.Children.Add(transport);
        card.Content = grid;
        return card;
    }

    private Border CreateMediaIconButton(Geometry geom, double size, Func<Task> onClick)
    {
        var path = new System.Windows.Shapes.Path
        {
            Data = geom,
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        return CreateMediaIconButtonFromPath(path, onClick);
    }

    private Border CreateMediaIconButtonFromPath(System.Windows.Shapes.Path path, Func<Task> onClick)
    {
        _primaryIconPaths.Add(path);
        var b = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0, 255, 255, 255)),
            Height = 32,
            CornerRadius = new CornerRadius(10),
            Cursor = Cursors.Hand,
            Child = path
        };
        WireSmoothButtonFeedback(b, onClick, baseOpacity: 0.0, hoverOpacity: 0.14, clickOpacity: 0.28);
        return b;
    }

    private void WireSmoothButtonFeedback(Border btn, Func<Task> onClick, double baseOpacity = 0.18, double hoverOpacity = 0.30, double clickOpacity = 0.44)
    {
        void AnimateBgAlpha(byte alpha, int ms)
        {
            var col = Color.FromArgb(alpha, 255, 255, 255);
            if (btn.Background is not SolidColorBrush sb || sb.IsFrozen)
            {
                sb = new SolidColorBrush(col);
                btn.Background = sb;
            }
            sb.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(col, TimeSpan.FromMilliseconds(ms)));
        }

        byte baseA = (byte)Math.Round(baseOpacity * 255);
        byte hoverA = (byte)Math.Round(hoverOpacity * 255);
        byte clickA = (byte)Math.Round(clickOpacity * 255);

        btn.MouseEnter += (_, _) => AnimateBgAlpha(hoverA, 140);
        btn.MouseLeave += (_, _) => AnimateBgAlpha(baseA, 180);
        btn.PreviewMouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            AnimateBgAlpha(clickA, 65);
        };
        btn.PreviewMouseLeftButtonUp += async (_, e) =>
        {
            e.Handled = true;
            AnimateBgAlpha(btn.IsMouseOver ? hoverA : baseA, 200);
            await onClick();
        };
    }

    private LiquidGlassCard BuildDisplaySliderCard()
    {
        var card = CreateBaseCard("slider_display", "4x1", FullWidth, SliderHeight, 25, isInteractiveTile: false);

        var root = new Grid { Margin = new Thickness(15, 10, 15, 11) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new Grid { Effect = CreateSubtleTextShadow() };
        var label = new TextBlock { Text = Loc.T("Tela", "Display"), FontSize = 13, FontWeight = FontWeights.SemiBold };
        _primaryTextBlocks.Add(label);
        _brightnessPctText = new TextBlock
        {
            Text = "50%",
            FontSize = 11.5,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        _secondaryTextBlocks.Add(_brightnessPctText);
        header.Children.Add(label);
        header.Children.Add(_brightnessPctText);
        Grid.SetRow(header, 0);

        var barRow = new Grid { Margin = new Thickness(0, 5, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        barRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        barRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        barRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        barRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        barRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });

        var sunSmall = new System.Windows.Shapes.Path
        {
            Data = TahoeIcons.Sun,
            Width = 13,
            Height = 13,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center
        };
        var sunLarge = new System.Windows.Shapes.Path
        {
            Data = TahoeIcons.Sun,
            Width = 17,
            Height = 17,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryIconPaths.Add(sunSmall);
        _primaryIconPaths.Add(sunLarge);

        (_brightnessTrackGrid, _brightnessFill) = CreateTahoeSliderTrack(
            onSlideStart: () => _isDraggingBrightness = true,
            onSlideChange: pct =>
            {
                _monitorState = _monitorState with { Brightness = pct };
                UpdateBrightnessSliderVisual(pct);
                _monitor.QueueBrightness(pct);
            },
            onSlideEnd: () => _isDraggingBrightness = false);

        Grid.SetColumn(sunSmall, 0);
        Grid.SetColumn(_brightnessTrackGrid, 2);
        Grid.SetColumn(sunLarge, 4);
        barRow.Children.Add(sunSmall);
        barRow.Children.Add(_brightnessTrackGrid);
        barRow.Children.Add(sunLarge);
        Grid.SetRow(barRow, 1);

        root.Children.Add(header);
        root.Children.Add(barRow);
        card.Content = root;
        return card;
    }

    private LiquidGlassCard BuildSoundSliderCard()
    {
        var card = CreateBaseCard("slider_sound", "4x1", FullWidth, SliderHeight, 25, isInteractiveTile: false);

        var root = new Grid { Margin = new Thickness(15, 10, 12, 11) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new Grid { Effect = CreateSubtleTextShadow() };
        var label = new TextBlock { Text = Loc.T("Som", "Sound"), FontSize = 13, FontWeight = FontWeights.SemiBold };
        _primaryTextBlocks.Add(label);
        _volumePctText = new TextBlock
        {
            Text = "50%",
            FontSize = 11.5,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 0, 38, 0)
        };
        _secondaryTextBlocks.Add(_volumePctText);
        header.Children.Add(label);
        header.Children.Add(_volumePctText);
        Grid.SetRow(header, 0);

        var barRow = new Grid { Margin = new Thickness(0, 5, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        barRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        barRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        barRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        barRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        barRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        barRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        barRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });

        _volumeSpeakerIcon = new System.Windows.Shapes.Path
        {
            Data = TahoeIcons.SpeakerLow,
            Width = 14,
            Height = 14,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryIconPaths.Add(_volumeSpeakerIcon);
        var muteBtn = new Border
        {
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = Loc.T("Ativar / Desativar Mudo", "Mute / Unmute"),
            Child = _volumeSpeakerIcon
        };
        muteBtn.MouseLeftButtonUp += (_, e) =>
        {
            if (_isEditMode) return;
            e.Handled = true;
            _isMuted = _audio.ToggleMute();
            UpdateVolumeSliderVisual();
        };

        (_volumeTrackGrid, _volumeFill) = CreateTahoeSliderTrack(
            onSlideStart: () => _isDraggingVolume = true,
            onSlideChange: pct =>
            {
                _volumePercent = pct;
                _isMuted = pct == 0;
                UpdateVolumeSliderVisual();
                _audio.SetMasterVolume(pct);
            },
            onSlideEnd: () => _isDraggingVolume = false);

        var speakerHigh = new System.Windows.Shapes.Path
        {
            Data = TahoeIcons.SpeakerHigh,
            Width = 16,
            Height = 16,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryIconPaths.Add(speakerHigh);

        _volumeAirPlayIcon = TahoeIcons.CreateAirPlayAudioIcon(16, new SolidColorBrush(PrimaryWhite));
        _volumeAirPlayBtn = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(15),
            Background = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
            Cursor = Cursors.Hand,
            ToolTip = Loc.T("Escolher dispositivo de Saída e Entrada", "Choose Output & Input device"),
            Child = _volumeAirPlayIcon
        };
        WireSmoothButtonFeedback(_volumeAirPlayBtn, () =>
        {
            if (!_isEditMode) OpenDrawer("audio");
            return Task.CompletedTask;
        });

        Grid.SetColumn(muteBtn, 0);
        Grid.SetColumn(_volumeTrackGrid, 2);
        Grid.SetColumn(speakerHigh, 4);
        Grid.SetColumn(_volumeAirPlayBtn, 6);

        barRow.Children.Add(muteBtn);
        barRow.Children.Add(_volumeTrackGrid);
        barRow.Children.Add(speakerHigh);
        barRow.Children.Add(_volumeAirPlayBtn);
        Grid.SetRow(barRow, 1);

        root.Children.Add(header);
        root.Children.Add(barRow);
        card.Content = root;
        return card;
    }

    // Thumb-less Tahoe capsule slider that smoothly thickens on drag and shrinks back on release
    private (Grid Track, Border Fill) CreateTahoeSliderTrack(
        Action onSlideStart, Action<int> onSlideChange, Action onSlideEnd)
    {
        const double restHeight = 5.5;
        const double activeHeight = 11.0;

        var track = new Grid
        {
            Height = 24,
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center
        };

        var bg = new Border
        {
            Height = restHeight,
            CornerRadius = new CornerRadius(restHeight / 2.0),
            VerticalAlignment = VerticalAlignment.Center
        };

        var fill = new Border
        {
            Height = restHeight,
            Width = 80,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(restHeight / 2.0),
            Background = Brushes.White
        };

        bg.SizeChanged += (_, _) => bg.CornerRadius = new CornerRadius(bg.ActualHeight / 2.0);
        fill.SizeChanged += (_, _) => fill.CornerRadius = new CornerRadius(fill.ActualHeight / 2.0);

        _sliderTrackBackgrounds.Add(bg);
        _sliderFillBars.Add(fill);

        track.Children.Add(bg);
        track.Children.Add(fill);

        void AnimateThickness(double targetH, int ms)
        {
            var animBg = new DoubleAnimation(targetH, TimeSpan.FromMilliseconds(ms))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            var animFill = new DoubleAnimation(targetH, TimeSpan.FromMilliseconds(ms))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            bg.BeginAnimation(HeightProperty, animBg);
            fill.BeginAnimation(HeightProperty, animFill);
        }

        void ApplyPointer(Point pt)
        {
            if (track.ActualWidth <= 1) return;
            double ratio = Math.Clamp(pt.X / track.ActualWidth, 0.0, 1.0);
            int pct = (int)Math.Round(ratio * 100.0);
            onSlideChange(pct);
        }

        track.MouseLeftButtonDown += (_, e) =>
        {
            if (_isEditMode) return;
            e.Handled = true;
            onSlideStart();
            AnimateThickness(activeHeight, 130);
            track.CaptureMouse();
            ApplyPointer(e.GetPosition(track));
        };

        track.MouseMove += (_, e) =>
        {
            if (track.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
                ApplyPointer(e.GetPosition(track));
        };

        track.MouseLeftButtonUp += (_, e) =>
        {
            if (!track.IsMouseCaptured) return;
            e.Handled = true;
            ApplyPointer(e.GetPosition(track));
            track.ReleaseMouseCapture();
            AnimateThickness(restHeight, 180);
            onSlideEnd();
        };

        track.LostMouseCapture += (_, _) =>
        {
            AnimateThickness(restHeight, 180);
            onSlideEnd();
        };

        track.SizeChanged += (_, _) =>
        {
            UpdateBrightnessSliderVisual(_monitorState.Brightness);
            UpdateVolumeSliderVisual();
        };

        return (track, fill);
    }

    private UIElement BuildFooterBar()
    {
        var stack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 1, 0, 0),
            ClipToBounds = false
        };

        var editCard = CreateBaseCard("footer_edit", "footer", _isEditMode ? 120 : 148, 32, 16);
        var editLabel = new TextBlock
        {
            Text = _isEditMode ? Loc.T("Concluído", "Done") : Loc.T("Editar Controles", "Edit Controls"),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Effect = CreateSubtleTextShadow()
        };
        _primaryTextBlocks.Add(editLabel);
        editCard.Content = editLabel;
        editCard.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            _isEditMode = !_isEditMode;
            RebuildGrid();
        };
        stack.Children.Add(editCard);

        if (_isEditMode)
        {
            var resetCard = CreateBaseCard("footer_reset", "footer", 104, 32, 16);
            resetCard.Margin = new Thickness(8, 0, 0, 0);
            var resetLabel = new TextBlock
            {
                Text = Loc.T("Restaurar", "Reset"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                Effect = CreateSubtleTextShadow()
            };
            _primaryTextBlocks.Add(resetLabel);
            resetCard.Content = resetLabel;
            resetCard.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                _layout.ResetToDefault();
                RebuildGrid();
            };
            stack.Children.Add(resetCard);
        }

        return stack;
    }

    // =========================================================================
    // DRAG-AND-DROP REORDER MODE
    // =========================================================================

    private void WireDragReorder(LiquidGlassCard card)
    {
        if (!_isEditMode || card.DragKind == "footer")
            return;

        card.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _dragStartPoint = e.GetPosition(this);
            _draggingModuleId = card.ModuleId;
            _draggingKind = card.DragKind;
            _isDraggingNow = false;
        };

        card.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || _draggingModuleId != card.ModuleId)
                return;

            var pos = e.GetPosition(this);
            if (Math.Abs(pos.X - _dragStartPoint.X) > 6 || Math.Abs(pos.Y - _dragStartPoint.Y) > 6)
            {
                _isDraggingNow = true;
                var data = new DataObject();
                data.SetData("ModuleId", card.ModuleId);
                data.SetData("DragKind", card.DragKind);
                DragDrop.DoDragDrop(card, data, DragDropEffects.Move);
                _isDraggingNow = false;
                _draggingModuleId = null;
            }
        };

        card.DragEnter += (_, e) =>
        {
            if (CanDropOn(card, e.Data))
                card.SetEditHighlight(true);
        };

        card.DragLeave += (_, _) => card.SetEditHighlight(false);

        card.Drop += (_, e) =>
        {
            card.SetEditHighlight(false);
            if (!e.Data.GetDataPresent("ModuleId")) return;
            string srcId = (string)e.Data.GetData("ModuleId");
            string srcKind = (string)e.Data.GetData("DragKind");
            if (srcId == card.ModuleId) return;

            bool changed = false;
            if (srcKind == "2x1" && card.DragKind == "2x1")
            {
                changed = _layout.Swap2x1Pills(srcId, card.ModuleId);
            }
            else if (srcKind == "1x1" && card.DragKind == "1x1")
            {
                changed = _layout.SwapCircles(srcId, card.ModuleId);
            }
            else if ((srcKind == "media" && card.DragKind == "2x1" && _layout.Config.TopLeftPills.Contains(card.ModuleId)) ||
                     (srcKind == "2x1" && _layout.Config.TopLeftPills.Contains(srcId) && card.DragKind == "media"))
            {
                _layout.Config.SwapTopColumns = !_layout.Config.SwapTopColumns;
                _layout.Save();
                changed = true;
            }
            else if ((srcKind == "2x1" && _layout.Config.MiddleRow2x1Pills.Count > 0 && srcId == _layout.Config.MiddleRow2x1Pills[0] && card.DragKind == "1x1") ||
                     (srcKind == "1x1" && card.DragKind == "2x1" && _layout.Config.MiddleRow2x1Pills.Count > 0 && card.ModuleId == _layout.Config.MiddleRow2x1Pills[0]))
            {
                _layout.Config.FocusRowCirclesOnLeft = !_layout.Config.FocusRowCirclesOnLeft;
                _layout.Save();
                changed = true;
            }
            else if (srcKind == "4x1" && card.DragKind == "4x1")
            {
                _layout.MoveRow(srcId, card.ModuleId);
                changed = true;
            }

            if (changed)
                RebuildGrid();
        };
    }

    private bool CanDropOn(LiquidGlassCard target, IDataObject data)
    {
        if (!data.GetDataPresent("ModuleId") || !data.GetDataPresent("DragKind"))
            return false;
        string srcId = (string)data.GetData("ModuleId");
        string srcKind = (string)data.GetData("DragKind");
        if (srcId == target.ModuleId) return false;

        if (srcKind == "2x1" && target.DragKind == "2x1") return true;
        if (srcKind == "1x1" && target.DragKind == "1x1") return true;
        if (srcKind == "4x1" && target.DragKind == "4x1") return true;
        if ((srcKind == "media" && _layout.Config.TopLeftPills.Contains(target.ModuleId)) ||
            (target.DragKind == "media" && _layout.Config.TopLeftPills.Contains(srcId)))
            return true;
        if (_layout.Config.MiddleRow2x1Pills.Count > 0 &&
            ((srcId == _layout.Config.MiddleRow2x1Pills[0] && target.DragKind == "1x1") ||
             (srcKind == "1x1" && target.ModuleId == _layout.Config.MiddleRow2x1Pills[0])))
            return true;
        return false;
    }

    // =========================================================================
    // LIVE UI REFRESH
    // =========================================================================

    private void UpdateAllDynamicUi(bool animate = false)
    {
        UpdateTextPalette();
        UpdateNetworkUi();
        UpdateBluetoothUi();
        UpdateFocusUi();
        UpdateProjectionUi();
        UpdateDarkModeUi(animate);
        UpdateMonitorUi();
        UpdateAudioUi();
        UpdateMediaUi(_media.Current);
        if (!_isDraggingBrightness)
            UpdateBrightnessSliderVisual(_monitorState.Brightness);
        if (!_isDraggingVolume)
            UpdateVolumeSliderVisual();
    }

    private void UpdateTextPalette()
    {
        var fg = new SolidColorBrush(PrimaryWhite);
        var sub = new SolidColorBrush(SecondaryWhite);

        foreach (var tb in _primaryTextBlocks)
            tb.Foreground = fg;
        foreach (var tb in _secondaryTextBlocks)
            tb.Foreground = sub;
        foreach (var p in _primaryIconPaths)
            p.Fill = fg;
        foreach (var ch in _chevronPaths)
            ch.Stroke = sub;

        var trackBg = new SolidColorBrush(EffectiveLightMode
            ? Color.FromArgb(62, 255, 255, 255)
            : Color.FromArgb(56, 255, 255, 255));
        foreach (var tb in _sliderTrackBackgrounds)
            tb.Background = trackBg;

        foreach (var fb in _sliderFillBars)
            fb.Background = Brushes.White;

        if (_mediaArtPlaceholder != null)
            _mediaArtPlaceholder.Background = new SolidColorBrush(InactiveBadgeBg);
        if (_mediaAirPlayBtn != null)
            _mediaAirPlayBtn.Background = new SolidColorBrush(Color.FromArgb(48, 255, 255, 255));
        if (_volumeAirPlayBtn != null)
            _volumeAirPlayBtn.Background = new SolidColorBrush(Color.FromArgb(48, 255, 255, 255));

        TahoeIcons.SetAirPlayIconBrush(_mediaAirPlayIcon, fg);
        TahoeIcons.SetAirPlayIconBrush(_volumeAirPlayIcon, fg);

        if (_mediaTitle != null) _mediaTitle.Foreground = fg;
        if (_mediaArtist != null) _mediaArtist.Foreground = sub;
    }

    private void ApplyBadgeStyle(Border? badge, System.Windows.Shapes.Path? icon, bool isActive)
    {
        if (badge == null || icon == null) return;
        if (isActive)
        {
            badge.Background = Brushes.White;
            icon.Fill = new SolidColorBrush(ActiveBlue);
        }
        else
        {
            badge.Background = new SolidColorBrush(InactiveBadgeBg);
            icon.Fill = new SolidColorBrush(PrimaryWhite);
        }
    }

    private void UpdateNetworkUi()
    {
        bool isWifi = _primaryAdapter?.IsWifi == true;
        bool enabled = _primaryAdapter?.IsAdminEnabled ?? false;
        bool connected = _primaryAdapter?.IsConnected ?? false;

        if (_netIcon != null)
            _netIcon.Data = isWifi ? TahoeIcons.Wifi : TahoeIcons.NetworkCable;

        if (_netTitle != null)
            _netTitle.Text = isWifi ? "Wi-Fi" : (_primaryAdapter?.Name ?? Loc.T("Rede", "Network"));

        if (_netSub != null)
        {
            if (!enabled)
                _netSub.Text = Loc.T("Desativado", "Off");
            else if (isWifi)
                _netSub.Text = connected && !string.IsNullOrWhiteSpace(_primaryAdapter?.ConnectedSsid)
                    ? _primaryAdapter.ConnectedSsid!
                    : (connected ? Loc.T("Conectado", "Connected") : Loc.T("Desconectado", "Not Connected"));
            else
                _netSub.Text = connected ? Loc.T("Conectado", "Connected") : Loc.T("Desconectado", "Disconnected");
        }

        ApplyBadgeStyle(_netBadge, _netIcon, enabled);
    }

    private void UpdateBluetoothUi()
    {
        if (_btTitle != null) _btTitle.Text = "Bluetooth";
        if (_btSub != null)
        {
            if (!_btRadioOn)
                _btSub.Text = Loc.T("Desativado", "Off");
            else
            {
                var firstConn = _btDevices.FirstOrDefault(d => d.IsConnected);
                _btSub.Text = firstConn != null ? firstConn.Name : Loc.T("Ativado", "On");
            }
        }
        ApplyBadgeStyle(_btBadge, _btIcon, _btRadioOn);
    }

    private void UpdateFocusUi()
    {
        if (_focusCard == null || _focusBadge == null || _focusIcon == null || _focusSub == null)
            return;

        _focusCard.Tone = _focusActive ? GlassTone.BlueActive : GlassTone.Neutral;
        _focusSub.Text = _focusActive ? Loc.T("Ativado", "On") : Loc.T("Desativado", "Off");

        if (_focusActive)
        {
            _focusBadge.Background = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255));
            _focusIcon.Fill = Brushes.White;
            if (_focusTitle != null) _focusTitle.Foreground = Brushes.White;
            _focusSub.Foreground = new SolidColorBrush(Color.FromArgb(230, 255, 255, 255));
        }
        else
        {
            _focusBadge.Background = new SolidColorBrush(InactiveBadgeBg);
            _focusIcon.Fill = new SolidColorBrush(PrimaryWhite);
            if (_focusTitle != null) _focusTitle.Foreground = new SolidColorBrush(PrimaryWhite);
            _focusSub.Foreground = new SolidColorBrush(SecondaryWhite);
        }
    }

    private void UpdateProjectionUi()
    {
        if (_projCard == null || _projIcon == null) return;
        bool active = _projMode != ProjectionMode.Internal;
        _projCard.Tone = active ? GlassTone.BlueActive : GlassTone.Neutral;
        _projIcon.Fill = Brushes.White;
    }

    private void UpdateDarkModeUi(bool animate = false)
    {
        if (_darkCard == null || _darkIcon == null) return;
        bool isDarkModeOn = !EffectiveLightMode;
        _darkCard.SetTone(isDarkModeOn ? GlassTone.WhiteBright : GlassTone.Neutral, animate);

        Color targetIconCol = isDarkModeOn ? Color.FromRgb(22, 24, 30) : PrimaryWhite;
        if (!animate)
        {
            _darkIcon.Fill = new SolidColorBrush(targetIconCol);
            return;
        }

        if (_darkIcon.Fill is not SolidColorBrush sb || sb.IsFrozen)
        {
            sb = new SolidColorBrush(targetIconCol);
            _darkIcon.Fill = sb;
        }
        sb.BeginAnimation(SolidColorBrush.ColorProperty,
            new ColorAnimation(targetIconCol, TimeSpan.FromMilliseconds(280))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
    }

    private void UpdateMonitorUi()
    {
        if (_monSub != null)
            _monSub.Text = _monitorState.CurrentInputName;
        ApplyBadgeStyle(_monBadge, _monIcon, true);
    }

    private void UpdateAudioUi()
    {
        if (_audioSub != null)
            _audioSub.Text = _defaultOutputName;
        if (_audioBadge != null)
            _audioBadge.Background = Brushes.White;
        TahoeIcons.SetAirPlayIconBrush(_audioBadgeIcon, new SolidColorBrush(ActiveBlue));
    }

    private void UpdateMediaUi(MediaSnapshot snap)
    {
        if (_mediaTitle != null)
            _mediaTitle.Text = snap.HasSession ? snap.Title : Loc.T("Não Reproduzindo", "Not Playing");
        if (_mediaArtist != null)
        {
            _mediaArtist.Text = snap.HasSession ? snap.Artist : string.Empty;
            _mediaArtist.Visibility = string.IsNullOrWhiteSpace(snap.Artist) ? Visibility.Collapsed : Visibility.Visible;
        }
        if (_mediaPlayIcon != null)
            _mediaPlayIcon.Data = snap.IsPlaying ? TahoeIcons.Pause : TahoeIcons.Play;

        if (_mediaArtImg != null && _mediaArtPlaceholder != null)
        {
            if (snap.Thumbnail != null)
            {
                _mediaArtImg.Source = snap.Thumbnail;
                _mediaArtImg.Visibility = Visibility.Visible;
                _mediaArtPlaceholder.Visibility = Visibility.Collapsed;
            }
            else
            {
                _mediaArtImg.Source = null;
                _mediaArtImg.Visibility = Visibility.Collapsed;
                _mediaArtPlaceholder.Visibility = Visibility.Visible;
            }
        }
    }

    private void UpdateBrightnessSliderVisual(int pct)
    {
        pct = Math.Clamp(pct, 0, 100);
        if (_brightnessPctText != null) _brightnessPctText.Text = $"{pct}%";
        PositionSliderVisual(_brightnessTrackGrid, _brightnessFill, pct);
    }

    private void UpdateVolumeSliderVisual()
    {
        int pct = _isMuted ? 0 : Math.Clamp(_volumePercent, 0, 100);
        if (_volumePctText != null) _volumePctText.Text = _isMuted ? Loc.T("Mudo", "Muted") : $"{pct}%";
        if (_volumeSpeakerIcon != null)
        {
            _volumeSpeakerIcon.Data = _isMuted || pct == 0 ? TahoeIcons.SpeakerMuted : TahoeIcons.SpeakerLow;
            _volumeSpeakerIcon.Fill = new SolidColorBrush(PrimaryWhite);
        }
        PositionSliderVisual(_volumeTrackGrid, _volumeFill, pct);
    }

    private static void PositionSliderVisual(Grid? track, Border? fill, int pct)
    {
        if (track == null || fill == null) return;
        double w = track.ActualWidth;
        if (w <= 10) return;

        double ratio = Math.Clamp(pct / 100.0, 0.0, 1.0);
        if (pct == 0)
        {
            fill.Width = 0;
            return;
        }
        double minW = Math.Max(5.5, fill.ActualHeight);
        fill.Width = Math.Max(minW, ratio * w);
    }

    // =========================================================================
    // INLINE LIQUID GLASS DRAWERS (Bluetooth, Projeção, Monitor, Áudio, Rede)
    // =========================================================================

    private void OpenDrawer(string drawerName)
    {
        _activeDrawer = drawerName;
        _wifiPasswordPromptSsid = null;
        _wifiConnectError = null;
        if (drawerName == "network_details")
            _wifiScan = null;
        MainLayoutPanel.Visibility = Visibility.Collapsed;
        DrawerOverlay.Visibility = Visibility.Visible;
        RenderDrawer(drawerName);
        _ = RefreshAllHardwareForDrawerAsync(drawerName);
    }

    private async Task RefreshAllHardwareForDrawerAsync(string drawerName)
    {
        if (drawerName == "bluetooth")
        {
            _btRadioOn = await _bluetooth.IsRadioEnabledAsync();
            _btDevices = await _bluetooth.GetPairedDevicesAsync();
        }
        else if (drawerName == "monitor")
        {
            _monitorState = await _monitor.GetStateAsync();
        }
        else if (drawerName == "projection")
        {
            _projMode = await Task.Run(() => _projection.GetCurrentMode());
        }
        else if (drawerName == "network_details")
        {
            var target = _primaryAdapter?.Name ?? _layout.Config.PreferredNetworkAdapter;
            _networkDetails = await _network.GetAdapterDetailsAsync(target);
            _primaryAdapter = await _network.GetPrimaryAdapterAsync();
            if (_networkDetails.IsWifi)
                _wifiScan = await _network.ScanWifiNetworksAsync(_networkDetails.Name);
        }

        if (_activeDrawer == drawerName)
            RenderDrawer(drawerName);
    }

    private void CloseDrawer()
    {
        _activeDrawer = null;
        _wifiPasswordPromptSsid = null;
        _wifiConnectError = null;
        DrawerOverlay.Visibility = Visibility.Collapsed;
        MainLayoutPanel.Visibility = Visibility.Visible;
        RebuildGrid();
    }

    private void RenderDrawer(string drawerName)
    {
        _allCards.Clear();
        DrawerOverlay.Children.Clear();

        var container = new LiquidGlassCard
        {
            Width = FullWidth,
            CardCornerRadius = 28,
            IsInteractiveTile = false,
            Margin = new Thickness(0)
        };
        container.ApplyTheme(EffectiveLightMode);
        _allCards.Add(container);

        var body = new StackPanel { Margin = new Thickness(16, 14, 16, 16) };

        var header = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        var backBtn = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = new SolidColorBrush(InactiveBadgeBg),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(10, 5, 12, 5),
            Cursor = Cursors.Hand
        };
        var backRow = new StackPanel { Orientation = Orientation.Horizontal, Effect = CreateSubtleTextShadow() };
        backRow.Children.Add(new System.Windows.Shapes.Path
        {
            Data = TahoeIcons.ChevronLeft,
            Width = 7,
            Height = 11,
            Stroke = new SolidColorBrush(PrimaryWhite),
            StrokeThickness = 2,
            Stretch = Stretch.Uniform,
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        backRow.Children.Add(new TextBlock
        {
            Text = Loc.T("Voltar", "Back"),
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(PrimaryWhite)
        });
        backBtn.Child = backRow;
        backBtn.MouseLeftButtonUp += (_, e) => { e.Handled = true; CloseDrawer(); };

        string netTitle = (_networkDetails?.IsWifi == true || _primaryAdapter?.IsWifi == true)
            ? "Wi-Fi"
            : (_primaryAdapter?.Name ?? Loc.T("Rede", "Network"));

        string titleText = drawerName switch
        {
            "bluetooth" => "Bluetooth",
            "projection" => Loc.T("Projetar Tela", "Screen Mirroring"),
            "monitor" => $"{Loc.T("Entrada", "Input")} · {_monitorState.Description}",
            "audio" => Loc.T("Dispositivos de Áudio", "Audio Devices"),
            "network" => Loc.T("Adaptadores de Rede", "Network Adapters"),
            "network_details" => netTitle,
            _ => Loc.T("Detalhes", "Details")
        };
        var titleTb = new TextBlock
        {
            Text = titleText,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(PrimaryWhite),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            MaxWidth = 200,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Effect = CreateSubtleTextShadow()
        };

        header.Children.Add(backBtn);
        header.Children.Add(titleTb);
        body.Children.Add(header);

        if (drawerName == "bluetooth")
            BuildBluetoothDrawerBody(body);
        else if (drawerName == "projection")
            BuildProjectionDrawerBody(body);
        else if (drawerName == "monitor")
            BuildMonitorDrawerBody(body);
        else if (drawerName == "audio")
            BuildAudioDrawerBody(body);
        else if (drawerName == "network")
            BuildNetworkDrawerBody(body);
        else if (drawerName == "network_details")
            BuildNetworkDetailsDrawerBody(body);

        container.Content = body;
        DrawerOverlay.Children.Add(container);
        Dispatcher.BeginInvoke(SyncDwmBackdropAndPills, DispatcherPriority.Loaded);
    }

    private void BuildBluetoothDrawerBody(StackPanel body)
    {
        var toggleRow = CreateDrawerOptionRow(
            _btRadioOn ? Loc.T("Bluetooth Ativado", "Bluetooth On") : Loc.T("Bluetooth Desativado", "Bluetooth Off"),
            _btRadioOn ? Loc.T("Clique para desligar o rádio", "Click to turn off radio") : Loc.T("Clique para ligar o rádio", "Click to turn on radio"),
            isSelected: _btRadioOn,
            actionLabel: _btRadioOn ? Loc.T("Desligar", "Turn Off") : Loc.T("Ligar", "Turn On"),
            onClick: async () =>
            {
                await _bluetooth.SetRadioEnabledAsync(!_btRadioOn);
                _btRadioOn = await _bluetooth.IsRadioEnabledAsync();
                _btDevices = await _bluetooth.GetPairedDevicesAsync();
                if (_activeDrawer == "bluetooth") RenderDrawer("bluetooth");
            });
        body.Children.Add(toggleRow);

        body.Children.Add(CreateSectionHeader(Loc.T("DISPOSITIVOS EMPARELHADOS", "PAIRED DEVICES")));

        if (_btDevices.Count == 0)
        {
            body.Children.Add(new TextBlock
            {
                Text = Loc.T("Nenhum dispositivo emparelhado encontrado.", "No paired devices found."),
                FontSize = 12,
                Foreground = new SolidColorBrush(SecondaryWhite),
                Margin = new Thickness(4, 6, 4, 6)
            });
            return;
        }

        foreach (var dev in _btDevices)
        {
            string connText = Loc.T("Conectado", "Connected");
            string sub = dev.IsConnected
                ? (dev.BatteryPercent.HasValue ? $"{connText} · {dev.BatteryPercent}%" : connText)
                : Loc.T("Emparelhado", "Paired");
            string? actionLabel = dev.CanToggleConnection
                ? (dev.IsConnected ? Loc.T("Desconectar", "Disconnect") : (dev.IsAudio ? Loc.T("Conectar", "Connect") : null))
                : null;

            var row = CreateDrawerOptionRow(
                dev.Name,
                sub,
                isSelected: dev.IsConnected,
                actionLabel: actionLabel,
                onClick: async () =>
                {
                    if (!dev.CanToggleConnection) return;
                    if (dev.IsConnected)
                        await _bluetooth.DisconnectDeviceAsync(dev);
                    else if (dev.IsAudio)
                        await _bluetooth.ConnectDeviceAsync(dev);

                    await Task.Delay(500);
                    _btDevices = await _bluetooth.GetPairedDevicesAsync();
                    if (_activeDrawer == "bluetooth") RenderDrawer("bluetooth");
                });
            body.Children.Add(row);
        }
    }

    private void BuildProjectionDrawerBody(StackPanel body)
    {
        var modes = new (ProjectionMode Mode, string Title, string Sub)[]
        {
            (ProjectionMode.Internal, Loc.T("Somente tela do computador", "PC screen only"), Loc.T("Usa apenas o monitor principal", "Use main display only")),
            (ProjectionMode.Clone, Loc.T("Duplicar", "Duplicate"), Loc.T("Mesma imagem em todas as telas", "Same image on all displays")),
            (ProjectionMode.Extend, Loc.T("Estender", "Extend"), Loc.T("Área de trabalho contínua entre telas", "Extended desktop across displays")),
            (ProjectionMode.External, Loc.T("Somente segunda tela", "Second screen only"), Loc.T("Exibe apenas no monitor secundário", "Show on secondary display only"))
        };

        foreach (var (mode, title, sub) in modes)
        {
            bool active = _projMode == mode;
            body.Children.Add(CreateDrawerOptionRow(title, sub, active, null, async () =>
            {
                bool ok = await Task.Run(() => _projection.SetMode(mode));
                if (ok) _projMode = mode;
                await Task.Delay(250);
                _projMode = await Task.Run(() => _projection.GetCurrentMode());
                if (_activeDrawer == "projection") RenderDrawer("projection");
            }));
        }
    }

    private void BuildMonitorDrawerBody(StackPanel body)
    {
        body.Children.Add(CreateSectionHeader(Loc.T("SELECIONAR ENTRADA DE VÍDEO", "SELECT VIDEO INPUT")));
        foreach (var opt in _monitorState.Inputs)
        {
            bool active = _monitorState.CurrentInputCode == opt.Code;
            body.Children.Add(CreateDrawerOptionRow(
                opt.Name,
                active ? Loc.T("Entrada ativa", "Active input") : string.Empty,
                active,
                null,
                async () =>
                {
                    bool ok = await _monitor.SetInputSourceAsync(opt.Code);
                    if (ok)
                    {
                        _monitorState = _monitorState with
                        {
                            CurrentInputCode = opt.Code,
                            CurrentInputName = opt.Name
                        };
                    }
                    if (_activeDrawer == "monitor") RenderDrawer("monitor");
                }));
        }
    }

    private void BuildAudioDrawerBody(StackPanel body)
    {
        var outputs = _audio.GetActiveOutputDevices();
        var inputs = _audio.GetActiveInputDevices();

        body.Children.Add(CreateSectionHeader(Loc.T("SAÍDA DE ÁUDIO (ATIVOS)", "OUTPUT DEVICES (ACTIVE)")));
        if (outputs.Count == 0)
        {
            body.Children.Add(new TextBlock
            {
                Text = Loc.T("Nenhuma saída ativa disponível.", "No active output devices."),
                FontSize = 12,
                Foreground = new SolidColorBrush(SecondaryWhite),
                Margin = new Thickness(4, 4, 4, 8)
            });
        }
        else
        {
            foreach (var o in outputs)
            {
                body.Children.Add(CreateDrawerOptionRow(
                    o.Name,
                    o.IsDefault ? Loc.T("Dispositivo padrão de saída", "Default output device") : Loc.T("Clique para usar como saída", "Click to set as output"),
                    o.IsDefault,
                    null,
                    () =>
                    {
                        _audio.SetDefaultEndpoint(o.Id);
                        var vol = _audio.GetMasterVolumeState();
                        _volumePercent = vol.VolumePercent;
                        _isMuted = vol.IsMuted;
                        _defaultOutputName = vol.DefaultOutputName;
                        if (_activeDrawer == "audio") RenderDrawer("audio");
                        return Task.CompletedTask;
                    }));
            }
        }

        body.Children.Add(CreateSectionHeader(Loc.T("ENTRADA / MICROFONE (ATIVOS)", "INPUT / MICROPHONE (ACTIVE)")));
        if (inputs.Count == 0)
        {
            body.Children.Add(new TextBlock
            {
                Text = Loc.T("Nenhuma entrada ativa disponível.", "No active input devices."),
                FontSize = 12,
                Foreground = new SolidColorBrush(SecondaryWhite),
                Margin = new Thickness(4, 4, 4, 4)
            });
        }
        else
        {
            foreach (var inp in inputs)
            {
                body.Children.Add(CreateDrawerOptionRow(
                    inp.Name,
                    inp.IsDefault ? Loc.T("Dispositivo padrão de entrada", "Default input device") : Loc.T("Clique para usar como entrada", "Click to set as input"),
                    inp.IsDefault,
                    null,
                    () =>
                    {
                        _audio.SetDefaultEndpoint(inp.Id);
                        if (_activeDrawer == "audio") RenderDrawer("audio");
                        return Task.CompletedTask;
                    }));
            }
        }
    }

    private void BuildNetworkDetailsDrawerBody(StackPanel body)
    {
        var target = _primaryAdapter?.Name ?? _layout.Config.PreferredNetworkAdapter;
        bool isEnabled = _networkDetails?.IsAdminEnabled ?? _primaryAdapter?.IsAdminEnabled ?? true;
        bool isConnected = _networkDetails?.IsConnected ?? _primaryAdapter?.IsConnected ?? false;
        bool isWifi = _networkDetails?.IsWifi ?? _primaryAdapter?.IsWifi ?? false;
        string displayTitle = string.IsNullOrWhiteSpace(target) ? Loc.T("Adaptador Principal", "Primary Adapter") : target;

        string statusSub = _isNetworkBusy
            ? Loc.T("Alternando estado do adaptador...", "Switching adapter state...")
            : !isEnabled
                ? Loc.T("Adaptador desativado", "Adapter disabled")
                : isConnected
                    ? (isWifi && !string.IsNullOrWhiteSpace(_networkDetails?.ConnectedSsid ?? _primaryAdapter?.ConnectedSsid)
                        ? $"{Loc.T("Conectado em", "Connected to")} {_networkDetails?.ConnectedSsid ?? _primaryAdapter?.ConnectedSsid}"
                        : Loc.T("Adaptador ativado e conectado", "Adapter enabled and connected"))
                    : Loc.T("Adaptador ativado · Sem conexão", "Adapter enabled · Not connected");

        body.Children.Add(CreateDrawerOptionRow(
            displayTitle,
            statusSub,
            isSelected: isEnabled,
            actionLabel: _isNetworkBusy ? "..." : (isEnabled ? Loc.T("Desativar", "Disable") : Loc.T("Ativar", "Enable")),
            onClick: async () =>
            {
                if (_isNetworkBusy) return;
                _isNetworkBusy = true;
                if (_activeDrawer == "network_details") RenderDrawer("network_details");
                var res = await _network.ToggleAdapterAsync(target);
                _primaryAdapter = res.Updated ?? await _network.GetPrimaryAdapterAsync();
                _networkDetails = await _network.GetAdapterDetailsAsync(_primaryAdapter?.Name ?? target);
                if (_networkDetails.IsWifi && _networkDetails.IsAdminEnabled)
                    _wifiScan = await _network.ScanWifiNetworksAsync(_networkDetails.Name);
                else
                    _wifiScan = null;
                _isNetworkBusy = false;
                if (_activeDrawer == "network_details") RenderDrawer("network_details");
            }));

        string loading = Loc.T("Carregando...", "Loading...");
        body.Children.Add(CreateSectionHeader(Loc.T("DETALHES DA CONEXÃO", "CONNECTION DETAILS")));

        var infoCard = new Border
        {
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 2, 0, 8)
        };
        var infoStack = new StackPanel();
        if (isWifi && !string.IsNullOrWhiteSpace(_networkDetails?.ConnectedSsid))
            infoStack.Children.Add(CreateNetworkInfoRow("SSID", _networkDetails.ConnectedSsid));
        infoStack.Children.Add(CreateNetworkInfoRow(Loc.T("Velocidade do link", "Link speed"), _networkDetails?.LinkSpeedDisplay ?? loading));
        infoStack.Children.Add(CreateNetworkInfoRow(Loc.T("Perfil de rede", "Network profile"), _networkDetails?.NetworkCategoryDisplay ?? loading));
        infoStack.Children.Add(CreateNetworkInfoRow("IPv4", _networkDetails?.IPv4 ?? loading));
        infoStack.Children.Add(CreateNetworkInfoRow("IPv6", _networkDetails?.IPv6 ?? loading, isLast: true));
        infoCard.Child = infoStack;
        body.Children.Add(infoCard);

        if (isWifi && isEnabled)
            BuildWifiSection(body);

        body.Children.Add(CreateDrawerOptionRow(
            Loc.T("Configurações de Rede do Windows", "Windows Network Settings"),
            isWifi
                ? Loc.T("Abrir configurações de Wi-Fi e propriedades", "Open Wi-Fi settings and properties")
                : Loc.T("Abrir Ethernet e propriedades do adaptador", "Open Ethernet and adapter properties"),
            isSelected: false,
            actionLabel: Loc.T("Abrir", "Open"),
            onClick: () =>
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                        isWifi ? "ms-settings:network-wifi" : "ms-settings:network-ethernet")
                    {
                        UseShellExecute = true
                    });
                }
                catch
                {
                }
                HidePopup();
                return Task.CompletedTask;
            }));
    }

    private void BuildWifiSection(StackPanel body)
    {
        body.Children.Add(CreateSectionHeader(Loc.T("REDES WI-FI DISPONÍVEIS", "AVAILABLE WI-FI NETWORKS")));

        if (_wifiScan == null)
        {
            body.Children.Add(new TextBlock
            {
                Text = Loc.T("Procurando redes próximas...", "Scanning nearby networks..."),
                FontSize = 11.8,
                Foreground = new SolidColorBrush(SecondaryWhite),
                Margin = new Thickness(4, 4, 4, 8)
            });
            return;
        }

        if (_wifiScan.LocationPermissionRequired)
        {
            body.Children.Add(new TextBlock
            {
                Text = Loc.T(
                    "O Windows 11 exige a permissão de Localização ligada para listar redes Wi-Fi próximas.",
                    "Windows 11 requires Location services enabled to scan nearby Wi-Fi networks."),
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(SecondaryWhite),
                Margin = new Thickness(4, 2, 4, 6)
            });
            body.Children.Add(CreateDrawerOptionRow(
                Loc.T("Ativar Localização do Windows", "Enable Windows Location"),
                Loc.T("Abrir Privacidade > Localização", "Open Privacy > Location"),
                isSelected: false,
                actionLabel: Loc.T("Abrir", "Open"),
                onClick: () =>
                {
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:privacy-location")
                        {
                            UseShellExecute = true
                        });
                    }
                    catch { }
                    HidePopup();
                    return Task.CompletedTask;
                }));
            return;
        }

        if (!string.IsNullOrEmpty(_wifiScan.ErrorMessage) && _wifiScan.Networks.Count == 0)
        {
            body.Children.Add(new TextBlock
            {
                Text = _wifiScan.ErrorMessage,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(SecondaryWhite),
                Margin = new Thickness(4, 4, 4, 8)
            });
            return;
        }

        if (_wifiScan.Networks.Count == 0)
        {
            body.Children.Add(new TextBlock
            {
                Text = Loc.T("Nenhuma rede Wi-Fi encontrada.", "No Wi-Fi networks found."),
                FontSize = 11.8,
                Foreground = new SolidColorBrush(SecondaryWhite),
                Margin = new Thickness(4, 4, 4, 8)
            });
            return;
        }

        var scroll = new ScrollViewer
        {
            MaxHeight = 195,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 0, 0, 8)
        };
        var listStack = new StackPanel();

        foreach (var net in _wifiScan.Networks)
        {
            string netSub = net.IsConnected
                ? $"{Loc.T("Conectado", "Connected")} · {net.SignalPercent}%"
                : net.HasSavedProfile
                    ? $"{net.SignalPercent}% · {Loc.T("Salva", "Saved")}"
                    : net.IsSecured
                        ? $"{net.SignalPercent}% · {Loc.T("Protegida", "Secured")}"
                        : $"{net.SignalPercent}% · {Loc.T("Aberta", "Open")}";

            string? actionLabel = net.IsConnected
                ? null
                : (_isWifiConnecting && _wifiPasswordPromptSsid == net.Ssid ? "..." : Loc.T("Conectar", "Connect"));

            var row = CreateDrawerOptionRow(
                net.Ssid,
                netSub,
                isSelected: net.IsConnected,
                actionLabel: actionLabel,
                onClick: async () =>
                {
                    if (net.IsConnected || _isWifiConnecting)
                        return;

                    if (!net.IsSecured || net.HasSavedProfile)
                    {
                        await ConnectToWifiFromUiAsync(net.Ssid, null);
                    }
                    else
                    {
                        _wifiPasswordPromptSsid = net.Ssid;
                        _wifiConnectError = null;
                        if (_activeDrawer == "network_details") RenderDrawer("network_details");
                    }
                });

            listStack.Children.Add(row);

            if (string.Equals(_wifiPasswordPromptSsid, net.Ssid, StringComparison.Ordinal))
                listStack.Children.Add(BuildWifiPasswordPromptCard(net.Ssid));
        }

        scroll.Content = listStack;
        body.Children.Add(scroll);
    }

    private Border BuildWifiPasswordPromptCard(string ssid)
    {
        var promptCard = new Border
        {
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(4, 2, 4, 6)
        };

        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = Loc.T($"Senha para \"{ssid}\":", $"Password for \"{ssid}\":"),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(PrimaryWhite),
            Margin = new Thickness(0, 0, 0, 5)
        });

        var pwdBox = new PasswordBox
        {
            FontSize = 12,
            Padding = new Thickness(6, 4, 6, 4),
            Background = new SolidColorBrush(Color.FromArgb(210, 20, 24, 34)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            IsEnabled = !_isWifiConnecting
        };
        pwdBox.Loaded += (_, _) => pwdBox.Focus();
        pwdBox.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter && !_isWifiConnecting)
            {
                e.Handled = true;
                await ConnectToWifiFromUiAsync(ssid, pwdBox.Password);
            }
        };
        stack.Children.Add(pwdBox);

        if (!string.IsNullOrEmpty(_wifiConnectError))
        {
            stack.Children.Add(new TextBlock
            {
                Text = _wifiConnectError,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(255, 110, 100)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
        }

        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 7, 0, 0)
        };

        Border MakeBtn(string lbl, Color bg, Func<Task> onTap)
        {
            var b = new Border
            {
                Background = new SolidColorBrush(bg),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(6, 0, 0, 0),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = lbl,
                    FontSize = 11.2,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.White
                }
            };
            b.MouseLeftButtonUp += async (_, e) =>
            {
                e.Handled = true;
                _suppressDeactivateClose = true;
                try { await onTap(); }
                finally { _suppressDeactivateClose = false; }
            };
            return b;
        }

        btnRow.Children.Add(MakeBtn(Loc.T("Cancelar", "Cancel"), Color.FromArgb(52, 255, 255, 255), () =>
        {
            _wifiPasswordPromptSsid = null;
            _wifiConnectError = null;
            if (_activeDrawer == "network_details") RenderDrawer("network_details");
            return Task.CompletedTask;
        }));
        btnRow.Children.Add(MakeBtn(
            _isWifiConnecting ? "..." : Loc.T("Conectar", "Connect"),
            ActiveBlue,
            async () =>
            {
                if (_isWifiConnecting) return;
                await ConnectToWifiFromUiAsync(ssid, pwdBox.Password);
            }));

        stack.Children.Add(btnRow);
        promptCard.Child = stack;
        return promptCard;
    }

    private async Task ConnectToWifiFromUiAsync(string ssid, string? password)
    {
        _isWifiConnecting = true;
        _wifiConnectError = null;
        if (_activeDrawer == "network_details") RenderDrawer("network_details");

        var (ok, msg) = await _network.ConnectWifiAsync(ssid, password);
        if (ok)
        {
            _wifiPasswordPromptSsid = null;
            await Task.Delay(500);
            var target = _primaryAdapter?.Name ?? _layout.Config.PreferredNetworkAdapter;
            _networkDetails = await _network.GetAdapterDetailsAsync(target);
            _primaryAdapter = await _network.GetPrimaryAdapterAsync();
            _wifiScan = await _network.ScanWifiNetworksAsync(_networkDetails.Name);
        }
        else
        {
            _wifiPasswordPromptSsid = ssid;
            _wifiConnectError = msg;
        }

        _isWifiConnecting = false;
        if (_activeDrawer == "network_details") RenderDrawer("network_details");
    }

    private Border CreateNetworkInfoRow(string label, string value, bool isLast = false)
    {
        var row = new Border
        {
            Padding = new Thickness(2, 6, 2, isLast ? 4 : 7),
            BorderBrush = isLast ? null : new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
            BorderThickness = isLast ? new Thickness(0) : new Thickness(0, 0, 0, 1),
            Cursor = Cursors.Hand,
            ToolTip = Loc.T("Clique para copiar", "Click to copy")
        };

        var g = new Grid { Effect = CreateSubtleTextShadow() };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var labelTb = new TextBlock
        {
            Text = label,
            FontSize = 11.8,
            Foreground = new SolidColorBrush(SecondaryWhite),
            VerticalAlignment = VerticalAlignment.Center
        };
        var valueTb = new TextBlock
        {
            Text = value,
            FontSize = 12.0,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(PrimaryWhite),
            HorizontalAlignment = HorizontalAlignment.Right,
            TextAlignment = TextAlignment.Right,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };

        Grid.SetColumn(labelTb, 0);
        Grid.SetColumn(valueTb, 2);
        g.Children.Add(labelTb);
        g.Children.Add(valueTb);
        row.Child = g;

        row.MouseLeftButtonUp += async (_, e) =>
        {
            e.Handled = true;
            if (string.IsNullOrWhiteSpace(value) ||
                value == Loc.T("Carregando...", "Loading...") ||
                value == Loc.T("Indisponível", "Unavailable"))
                return;
            try
            {
                System.Windows.Clipboard.SetText(value);
                string orig = value;
                valueTb.Text = Loc.T("Copiado!", "Copied!");
                await Task.Delay(900);
                valueTb.Text = orig;
            }
            catch
            {
            }
        };

        return row;
    }

    private void BuildNetworkDrawerBody(StackPanel body)
    {
        body.Children.Add(CreateSectionHeader(Loc.T("ESCOLHER ADAPTADOR PRINCIPAL", "SELECT PRIMARY ADAPTER")));
        _ = LoadNetworkDrawerAsync(body);
    }

    private async Task LoadNetworkDrawerAsync(StackPanel body)
    {
        var list = await _network.GetAdaptersAsync();
        if (_activeDrawer != "network") return;
        foreach (var ad in list)
        {
            bool isPref = string.Equals(ad.Name, _primaryAdapter?.Name ?? _layout.Config.PreferredNetworkAdapter, StringComparison.OrdinalIgnoreCase);
            string st = !ad.IsAdminEnabled
                ? Loc.T("Desativado", "Disabled")
                : (ad.IsConnected
                    ? (ad.IsWifi && !string.IsNullOrWhiteSpace(ad.ConnectedSsid) ? $"{Loc.T("Conectado", "Connected")} ({ad.ConnectedSsid})" : Loc.T("Conectado", "Connected"))
                    : Loc.T("Desconectado", "Disconnected"));
            body.Children.Add(CreateDrawerOptionRow(
                ad.Name,
                string.IsNullOrWhiteSpace(ad.Description) ? st : $"{st} · {ad.Description}",
                isPref,
                null,
                () =>
                {
                    _layout.Config.PreferredNetworkAdapter = ad.Name;
                    _layout.Save();
                    _primaryAdapter = ad;
                    CloseDrawer();
                    return Task.CompletedTask;
                }));
        }
    }

    private TextBlock CreateSectionHeader(string text)
    {
        return new TextBlock
        {
            Text = text,
            FontSize = 10.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(SecondaryWhite),
            Margin = new Thickness(4, 8, 4, 4),
            Effect = CreateSubtleTextShadow()
        };
    }

    private Border CreateDrawerOptionRow(
        string title,
        string subtitle,
        bool isSelected,
        string? actionLabel,
        Func<Task> onClick)
    {
        Color baseBg = isSelected
            ? Color.FromArgb(62, 10, 132, 255)
            : Color.FromArgb(26, 255, 255, 255);
        Color hoverBg = isSelected
            ? Color.FromArgb(88, 10, 132, 255)
            : Color.FromArgb(48, 255, 255, 255);

        var row = new Border
        {
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(11, 8, 11, 8),
            Margin = new Thickness(0, 2, 0, 2),
            Background = new SolidColorBrush(baseBg),
            Cursor = Cursors.Hand
        };

        row.MouseEnter += (_, _) => row.Background = new SolidColorBrush(hoverBg);
        row.MouseLeave += (_, _) => row.Background = new SolidColorBrush(baseBg);

        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var ts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Effect = CreateSubtleTextShadow() };
        ts.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 12.8,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(PrimaryWhite),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            ts.Children.Add(new TextBlock
            {
                Text = subtitle,
                FontSize = 11,
                Foreground = new SolidColorBrush(SecondaryWhite),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }
        Grid.SetColumn(ts, 0);
        g.Children.Add(ts);

        if (!string.IsNullOrEmpty(actionLabel))
        {
            var pill = new Border
            {
                Background = new SolidColorBrush(isSelected ? Color.FromArgb(190, 255, 69, 58) : ActiveBlue),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(9, 4, 9, 4),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
                Child = new TextBlock
                {
                    Text = actionLabel,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.White
                }
            };
            Grid.SetColumn(pill, 1);
            g.Children.Add(pill);
        }
        else if (isSelected)
        {
            var check = new System.Windows.Shapes.Path
            {
                Data = TahoeIcons.Checkmark,
                Width = 14,
                Height = 14,
                Stroke = Brushes.White,
                StrokeThickness = 2.2,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 2, 0)
            };
            Grid.SetColumn(check, 1);
            g.Children.Add(check);
        }

        row.Child = g;
        row.MouseLeftButtonUp += async (_, e) =>
        {
            e.Handled = true;
            _suppressDeactivateClose = true;
            try { await onClick(); }
            finally { _suppressDeactivateClose = false; }
        };
        return row;
    }

    protected override void OnClosed(EventArgs e)
    {
        _appearanceWindow?.Close();
        if (_isHandleReady && _hwnd != IntPtr.Zero && !_screenshotMode)
            UnregisterHotKey(_hwnd, HOTKEY_ID);
        _dwmBackdrop.Dispose();
        base.OnClosed(e);
    }
}
