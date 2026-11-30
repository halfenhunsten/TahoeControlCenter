using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TahoeControlCenter.Services;

public sealed class TrayIconService : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private readonly NotifyIcon _notifyIcon;
    private Icon? _currentIcon;
    private bool _isLightBar;
    private DateTime _lastLeftClickUtc;
    private readonly System.Windows.Forms.Timer _barThemeTimer;
    private IntPtr _hdcMem;
    private IntPtr _hBitmap;
    private IntPtr _hOldBitmap;
    private IntPtr _bitsPtr;
    private readonly byte[] _pixelBuf = new byte[SampleWidth * SampleHeight * 4];
    private readonly Action _onToggle;
    private readonly Action _onEditLayout;
    private readonly Action _onOpenAppearance;
    private readonly Action _onRefresh;
    private readonly Action _onIntegrateMyDock;
    private readonly Action _onRevertMyDock;
    private readonly Action _onInstallLocalAppData;
    private readonly Action _onInstallAdminStartup;
    private readonly Action _onExit;

    private const int SampleWidth = 240;
    private const int SampleHeight = 10;

    public TrayIconService(
        bool isLightBar,
        Action onToggle,
        Action onEditLayout,
        Action onOpenAppearance,
        Action onRefresh,
        Action onIntegrateMyDock,
        Action onRevertMyDock,
        Action onInstallLocalAppData,
        Action onInstallAdminStartup,
        Action onExit)
    {
        _onToggle = onToggle;
        _onEditLayout = onEditLayout;
        _onOpenAppearance = onOpenAppearance;
        _onRefresh = onRefresh;
        _onIntegrateMyDock = onIntegrateMyDock;
        _onRevertMyDock = onRevertMyDock;
        _onInstallLocalAppData = onInstallLocalAppData;
        _onInstallAdminStartup = onInstallAdminStartup;
        _onExit = onExit;

        var menu = new ContextMenuStrip();
        menu.Items.Add(Loc.T("Abrir Central de Controle", "Open Control Center"), null, (_, _) => _onToggle());
        menu.Items.Add(Loc.T("Editar / Reordenar Controles", "Edit / Reorder Controls"), null, (_, _) => _onEditLayout());
        menu.Items.Add(Loc.T("Personalizar Vidro e Blur...", "Customize Glass & Blur..."), null, (_, _) => _onOpenAppearance());
        menu.Items.Add(Loc.T("Atualizar Dispositivos", "Refresh Devices"), null, (_, _) => _onRefresh());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Loc.T("Integrar ao MyDockFinder", "Integrate with MyDockFinder"), null, (_, _) => _onIntegrateMyDock());
        menu.Items.Add(Loc.T("Restaurar Central Original do MyDockFinder", "Restore MyDockFinder Control Center"), null, (_, _) => _onRevertMyDock());
        menu.Items.Add(Loc.T("Instalar em %LocalAppData%", "Install to %LocalAppData%"), null, (_, _) => _onInstallLocalAppData());
        menu.Items.Add(Loc.T("Instalar Início Automático (Admin)", "Install Auto-Start (Admin)"), null, (_, _) => _onInstallAdminStartup());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Loc.T("Sair", "Quit"), null, (_, _) => _onExit());

        _isLightBar = SampleTopBarIsLight(isLightBar);
        _currentIcon = CreateControlCenterIcon(_isLightBar);
        _notifyIcon = new NotifyIcon
        {
            Icon = _currentIcon,
            Text = Loc.T("Central de Controle (Tahoe)", "Tahoe Control Center"),
            ContextMenuStrip = menu,
            Visible = true
        };

        _notifyIcon.MouseUp += (_, e) =>
        {
            if (e.Button != MouseButtons.Left)
                return;

            var now = DateTime.UtcNow;
            if ((now - _lastLeftClickUtc).TotalMilliseconds < 350)
                return;
            _lastLeftClickUtc = now;

            _onToggle();
        };

        _barThemeTimer = new System.Windows.Forms.Timer { Interval = 500 };
        _barThemeTimer.Tick += (_, _) =>
        {
            bool next = SampleTopBarIsLight(_isLightBar);
            if (next != _isLightBar)
            {
                _isLightBar = next;
                UpdateTheme(_isLightBar);
            }
        };
        _barThemeTimer.Start();
    }

    public void UpdateTheme(bool isLightBar)
    {
        _isLightBar = isLightBar;
        var oldIcon = _currentIcon;
        _currentIcon = CreateControlCenterIcon(isLightBar);
        _notifyIcon.Icon = _currentIcon;
        oldIcon?.Dispose();
    }

    private bool SampleTopBarIsLight(bool currentState)
    {
        IntPtr hdcScreen = IntPtr.Zero;
        try
        {
            hdcScreen = GetDC(IntPtr.Zero);
            if (hdcScreen == IntPtr.Zero)
                return currentState;

            if (_hdcMem == IntPtr.Zero)
            {
                _hdcMem = CreateCompatibleDC(hdcScreen);
                if (_hdcMem == IntPtr.Zero)
                    return currentState;

                var bmi = new BITMAPINFOHEADER
                {
                    biSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<BITMAPINFOHEADER>(),
                    biWidth = SampleWidth,
                    biHeight = -SampleHeight, // top-down
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = 0
                };

                _hBitmap = CreateDIBSection(_hdcMem, ref bmi, 0, out _bitsPtr, IntPtr.Zero, 0);
                if (_hBitmap == IntPtr.Zero || _bitsPtr == IntPtr.Zero)
                {
                    CleanupGdi();
                    return currentState;
                }

                _hOldBitmap = SelectObject(_hdcMem, _hBitmap);
            }

            int screenW = GetSystemMetrics(0);
            int w = Math.Min(SampleWidth, Math.Max(1, screenW));
            int x = Math.Max(0, screenW - 360);
            int y = 6;

            if (!BitBlt(_hdcMem, 0, 0, w, SampleHeight, hdcScreen, x, y, 0x00CC0020))
                return currentState;

            int pixelCount = w * SampleHeight;
            System.Runtime.InteropServices.Marshal.Copy(_bitsPtr, _pixelBuf, 0, SampleWidth * SampleHeight * 4);

            Span<int> hist = stackalloc int[256];
            int stride = SampleWidth * 4;
            for (int row = 0; row < SampleHeight; row++)
            {
                int rowOffset = row * stride;
                for (int col = 0; col < w; col++)
                {
                    int idx = rowOffset + col * 4;
                    int b = _pixelBuf[idx];
                    int g = _pixelBuf[idx + 1];
                    int r = _pixelBuf[idx + 2];
                    int lum = (77 * r + 150 * g + 29 * b) >> 8;
                    hist[lum]++;
                }
            }

            int target = pixelCount / 2;
            int accum = 0;
            int median = 128;
            for (int i = 0; i < 256; i++)
            {
                accum += hist[i];
                if (accum >= target)
                {
                    median = i;
                    break;
                }
            }

            if (median >= 140) return true;
            if (median <= 122) return false;
            return currentState;
        }
        catch
        {
            return currentState;
        }
        finally
        {
            if (hdcScreen != IntPtr.Zero)
                ReleaseDC(IntPtr.Zero, hdcScreen);
        }
    }

    private void CleanupGdi()
    {
        if (_hdcMem != IntPtr.Zero && _hOldBitmap != IntPtr.Zero)
        {
            SelectObject(_hdcMem, _hOldBitmap);
            _hOldBitmap = IntPtr.Zero;
        }
        if (_hBitmap != IntPtr.Zero)
        {
            DeleteObject(_hBitmap);
            _hBitmap = IntPtr.Zero;
        }
        if (_hdcMem != IntPtr.Zero)
        {
            DeleteDC(_hdcMem);
            _hdcMem = IntPtr.Zero;
        }
        _bitsPtr = IntPtr.Zero;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern bool BitBlt(IntPtr hdcDest, int x, int y, int cx, int cy, IntPtr hdcSrc, int x1, int y1, uint rop);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);

    private static Icon CreateControlCenterIcon(bool isLightBar)
    {
        const int sz = 64;
        using var bmp = new Bitmap(sz, sz);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            Color fg = isLightBar ? Color.FromArgb(245, 22, 22, 24) : Color.FromArgb(248, 255, 255, 255);
            using var strokePen = new Pen(fg, 5.2f) { LineJoin = LineJoin.Round };
            using var fillBrush = new SolidBrush(fg);

            // Large full-bleed geometry so MyFinder renders the same visual size as adjacent icons
            DrawTogglePill(g, strokePen, fillBrush, x: 3f, y: 4f, w: 58f, h: 25f, knobOnRight: true);
            DrawTogglePill(g, strokePen, fillBrush, x: 3f, y: 35f, w: 58f, h: 25f, knobOnRight: false);
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private static void DrawTogglePill(Graphics g, Pen strokePen, Brush fillBrush, float x, float y, float w, float h, bool knobOnRight)
    {
        using var path = new GraphicsPath();
        float r = h;
        path.AddArc(x, y, r, r, 90, 180);
        path.AddArc(x + w - r, y, r, r, 270, 180);
        path.CloseFigure();

        g.DrawPath(strokePen, path);

        float pad = 5.0f;
        float d = h - pad * 2f;
        float kx = knobOnRight ? (x + w - pad - d) : (x + pad);
        float ky = y + pad;
        g.FillEllipse(fillBrush, kx, ky, d, d);
    }

    public void Dispose()
    {
        _barThemeTimer.Stop();
        _barThemeTimer.Dispose();
        CleanupGdi();
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _currentIcon?.Dispose();
    }
}
