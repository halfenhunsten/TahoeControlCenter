using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace TahoeControlCenter.Services;

public sealed class ThemeService : IDisposable
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const int HWND_BROADCAST = 0xFFFF;
    private const uint WM_SETTINGCHANGE = 0x001A;
    private const uint SMTO_ABORTIFHUNG = 0x0002;

    private static readonly UIntPtr HKEY_CURRENT_USER = new(0x80000001u);
    private const uint KEY_NOTIFY = 0x0010;
    private const uint REG_NOTIFY_CHANGE_LAST_SET = 0x00000004;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd,
        uint Msg,
        UIntPtr wParam,
        string lParam,
        uint fuFlags,
        uint uTimeout,
        out UIntPtr lpdwResult);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegOpenKeyExW(
        UIntPtr hKey,
        string lpSubKey,
        uint ulOptions,
        uint samDesired,
        out IntPtr phkResult);

    [DllImport("advapi32.dll")]
    private static extern int RegNotifyChangeKeyValue(
        IntPtr hKey,
        [MarshalAs(UnmanagedType.Bool)] bool bWatchSubtree,
        uint dwNotifyFilter,
        IntPtr hEvent,
        [MarshalAs(UnmanagedType.Bool)] bool fAsynchronous);

    [DllImport("advapi32.dll")]
    private static extern int RegCloseKey(IntPtr hKey);

    public event Action<bool>? ThemeChanged;

    public bool IsLightMode { get; private set; }

    private readonly ManualResetEventSlim _stopEvent = new(false);
    private Thread? _watcherThread;
    private DateTime _suppressWatcherUntilUtc = DateTime.MinValue;
    private bool _disposed;

    public ThemeService(bool startWatcher = true)
    {
        Refresh();
        if (startWatcher)
            StartRegistryWatcher();
    }

    public bool Refresh()
    {
        if (DateTime.UtcNow < _suppressWatcherUntilUtc)
            return IsLightMode;

        bool light = ReadIsLightModeFromRegistry();
        bool changed = light != IsLightMode;
        IsLightMode = light;
        if (changed)
            ThemeChanged?.Invoke(IsLightMode);
        return IsLightMode;
    }

    private static bool ReadIsLightModeFromRegistry()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey, writable: false);
            if (key != null)
            {
                var apps = key.GetValue("AppsUseLightTheme");
                if (apps is int a)
                    return a == 1;

                var sys = key.GetValue("SystemUsesLightTheme");
                if (sys is int s)
                    return s == 1;
            }
        }
        catch
        {
        }
        return false;
    }

    public bool ToggleDarkMode()
    {
        // Flip immediately in-memory and notify UI at 0ms; apply Registry + Windows broadcast in background
        bool nextLight = !IsLightMode;
        IsLightMode = nextLight;
        _suppressWatcherUntilUtc = DateTime.UtcNow.AddMilliseconds(900);
        ThemeChanged?.Invoke(nextLight);

        int nextVal = nextLight ? 1 : 0;
        _ = Task.Run(() =>
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey, writable: true)
                    ?? Registry.CurrentUser.CreateSubKey(PersonalizeKey, writable: true);

                key?.SetValue("AppsUseLightTheme", nextVal, RegistryValueKind.DWord);
                key?.SetValue("SystemUsesLightTheme", nextVal, RegistryValueKind.DWord);

                SendMessageTimeout(
                    new IntPtr(HWND_BROADCAST),
                    WM_SETTINGCHANGE,
                    UIntPtr.Zero,
                    "ImmersiveColorSet",
                    SMTO_ABORTIFHUNG,
                    1500,
                    out _);
            }
            catch
            {
            }
        });

        return nextLight;
    }

    private void StartRegistryWatcher()
    {
        _watcherThread = new Thread(() =>
        {
            if (RegOpenKeyExW(HKEY_CURRENT_USER, PersonalizeKey, 0, KEY_NOTIFY, out IntPtr hKey) != 0 || hKey == IntPtr.Zero)
                return;

            using var regEvent = new AutoResetEvent(false);
            var handles = new WaitHandle[] { _stopEvent.WaitHandle, regEvent };

            try
            {
                while (!_stopEvent.IsSet)
                {
                    int rc = RegNotifyChangeKeyValue(
                        hKey,
                        false,
                        REG_NOTIFY_CHANGE_LAST_SET,
                        regEvent.SafeWaitHandle.DangerousGetHandle(),
                        true);
                    if (rc != 0)
                        break;

                    int signaled = WaitHandle.WaitAny(handles);
                    if (signaled == 0 || _stopEvent.IsSet)
                        break;

                    Refresh();
                }
            }
            catch
            {
            }
            finally
            {
                RegCloseKey(hKey);
            }
        })
        {
            IsBackground = true,
            Name = "ThemeRegistryWatcher"
        };
        _watcherThread.Start();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stopEvent.Set();
        _watcherThread?.Join(400);
        _stopEvent.Dispose();
    }
}
