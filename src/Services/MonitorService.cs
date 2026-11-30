using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace TahoeControlCenter.Services;

public sealed record MonitorInputOption(byte Code, string Name);

public sealed record MonitorState(
    string Description,
    int Brightness,
    int MinBrightness,
    int MaxBrightness,
    byte CurrentInputCode,
    string CurrentInputName,
    List<MonitorInputOption> Inputs);

public sealed class MonitorService
{
    private const uint MONITOR_DEFAULTTOPRIMARY = 0x00000001;
    private const byte VCP_INPUT_SOURCE = 0x60;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PHYSICAL_MONITOR
    {
        public IntPtr hPhysicalMonitor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szPhysicalMonitorDescription;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint pdwNumberOfPhysicalMonitors);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint dwPhysicalMonitorArraySize, [Out] PHYSICAL_MONITOR[] pPhysicalMonitorArray);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyPhysicalMonitors(uint dwPhysicalMonitorArraySize, [In] PHYSICAL_MONITOR[] pPhysicalMonitorArray);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorBrightness(IntPtr hMonitor, out uint pdwMinimumBrightness, out uint pdwCurrentBrightness, out uint pdwMaximumBrightness);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetMonitorBrightness(IntPtr hMonitor, uint dwNewBrightness);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr hMonitor, byte bVCPCode, out uint pvct, out uint pdwCurrentValue, out uint pdwMaximumValue);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetVCPFeature(IntPtr hMonitor, byte bVCPCode, uint dwNewValue);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCapabilitiesStringLength(IntPtr hMonitor, out uint pdwCapabilitiesStringLengthInCharacters);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CapabilitiesRequestAndCapabilitiesReply(IntPtr hMonitor, [Out] byte[] pszASCIICapabilitiesString, uint dwCapabilitiesStringLengthInCharacters);

    private readonly object _lock = new();
    private int _pendingBrightness = -1;
    private bool _workerRunning = false;
    private DateTime _lastSendUtc = DateTime.MinValue;

    public static string MapInputName(byte code) => code switch
    {
        0x01 => "VGA 1",
        0x02 => "VGA 2",
        0x03 => "DVI 1",
        0x04 => "DVI 2",
        0x0F => "DisplayPort",
        0x10 => "DisplayPort 2",
        0x11 => "HDMI",
        0x12 => "HDMI 2",
        0x19 => "USB-C",
        0x1B => "USB-C",
        _ => $"Entrada 0x{code:X2}"
    };

    public Task<MonitorState> GetStateAsync()
    {
        return Task.Run(GetStateSync);
    }

    private static MonitorState GetStateSync()
    {
        var fallback = new MonitorState("Monitor Principal", 50, 0, 100, 0x0F, "DisplayPort", new List<MonitorInputOption>
        {
            new(0x0F, "DisplayPort"),
            new(0x11, "HDMI"),
            new(0x1B, "USB-C")
        });

        try
        {
            IntPtr hMon = MonitorFromPoint(new POINT { X = 0, Y = 0 }, MONITOR_DEFAULTTOPRIMARY);
            if (hMon == IntPtr.Zero)
                return fallback;

            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out uint count) || count == 0)
                return fallback;

            var pms = new PHYSICAL_MONITOR[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMon, count, pms))
                return fallback;

            try
            {
                var pm = pms[0];
                int minB = 0, curB = 50, maxB = 100;
                if (GetMonitorBrightness(pm.hPhysicalMonitor, out uint mn, out uint cur, out uint mx) && mx > mn)
                {
                    minB = (int)mn;
                    curB = (int)cur;
                    maxB = (int)mx;
                }

                byte currentInput = 0x0F;
                if (GetVCPFeatureAndVCPFeatureReply(pm.hPhysicalMonitor, VCP_INPUT_SOURCE, out _, out uint vcpCur, out _))
                {
                    currentInput = (byte)(vcpCur & 0xFF);
                }

                var inputs = ParseInputCapabilities(pm.hPhysicalMonitor);
                if (inputs.Count == 0)
                {
                    inputs = new List<MonitorInputOption>
                    {
                        new(0x0F, "DisplayPort"),
                        new(0x11, "HDMI"),
                        new(0x1B, "USB-C")
                    };
                }

                return new MonitorState(
                    string.IsNullOrWhiteSpace(pm.szPhysicalMonitorDescription) ? "Monitor" : pm.szPhysicalMonitorDescription,
                    curB,
                    minB,
                    maxB,
                    currentInput,
                    MapInputName(currentInput),
                    inputs);
            }
            finally
            {
                DestroyPhysicalMonitors(count, pms);
            }
        }
        catch
        {
            return fallback;
        }
    }

    private static List<MonitorInputOption> ParseInputCapabilities(IntPtr hPhysicalMonitor)
    {
        var list = new List<MonitorInputOption>();
        try
        {
            if (!GetCapabilitiesStringLength(hPhysicalMonitor, out uint len) || len == 0 || len > 4096)
                return list;

            var buf = new byte[len];
            if (!CapabilitiesRequestAndCapabilitiesReply(hPhysicalMonitor, buf, len))
                return list;

            string caps = Encoding.ASCII.GetString(buf).TrimEnd('\0');
            var m = Regex.Match(caps, @"\b60\(([^)]+)\)");
            if (m.Success)
            {
                var tokens = m.Groups[1].Value.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var tok in tokens)
                {
                    if (byte.TryParse(tok, System.Globalization.NumberStyles.HexNumber, null, out byte code))
                    {
                        if (list.All(x => x.Code != code))
                            list.Add(new MonitorInputOption(code, MapInputName(code)));
                    }
                }
            }
        }
        catch
        {
        }
        return list;
    }

    public void QueueBrightness(int brightness)
    {
        int clamped = Math.Clamp(brightness, 0, 100);
        lock (_lock)
        {
            _pendingBrightness = clamped;
            if (_workerRunning)
                return;
            _workerRunning = true;
        }

        Task.Run(async () =>
        {
            while (true)
            {
                int next;
                lock (_lock)
                {
                    if (_pendingBrightness < 0)
                    {
                        _workerRunning = false;
                        return;
                    }
                    next = _pendingBrightness;
                    _pendingBrightness = -1;
                }

                var elapsed = (DateTime.UtcNow - _lastSendUtc).TotalMilliseconds;
                if (elapsed < 35)
                {
                    await Task.Delay((int)(35 - elapsed));
                    lock (_lock)
                    {
                        if (_pendingBrightness >= 0)
                        {
                            next = _pendingBrightness;
                            _pendingBrightness = -1;
                        }
                    }
                }

                ApplyBrightnessSync(next);
                _lastSendUtc = DateTime.UtcNow;
            }
        });
    }

    private static void ApplyBrightnessSync(int brightness)
    {
        try
        {
            IntPtr hMon = MonitorFromPoint(new POINT { X = 0, Y = 0 }, MONITOR_DEFAULTTOPRIMARY);
            if (hMon == IntPtr.Zero) return;
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out uint count) || count == 0) return;

            var pms = new PHYSICAL_MONITOR[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMon, count, pms)) return;
            try
            {
                foreach (var pm in pms)
                {
                    SetMonitorBrightness(pm.hPhysicalMonitor, (uint)brightness);
                }
            }
            finally
            {
                DestroyPhysicalMonitors(count, pms);
            }
        }
        catch
        {
        }
    }

    public Task<bool> SetInputSourceAsync(byte inputCode)
    {
        return Task.Run(() =>
        {
            try
            {
                IntPtr hMon = MonitorFromPoint(new POINT { X = 0, Y = 0 }, MONITOR_DEFAULTTOPRIMARY);
                if (hMon == IntPtr.Zero) return false;
                if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out uint count) || count == 0) return false;

                var pms = new PHYSICAL_MONITOR[count];
                if (!GetPhysicalMonitorsFromHMONITOR(hMon, count, pms)) return false;
                try
                {
                    return SetVCPFeature(pms[0].hPhysicalMonitor, VCP_INPUT_SOURCE, inputCode);
                }
                finally
                {
                    DestroyPhysicalMonitors(count, pms);
                }
            }
            catch
            {
                return false;
            }
        });
    }
}
