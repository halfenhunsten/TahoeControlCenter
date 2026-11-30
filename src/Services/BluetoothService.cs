using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;

namespace TahoeControlCenter.Services;

public sealed record BluetoothDeviceItem(
    string Name,
    string Id,
    ulong Address,
    bool IsConnected,
    bool IsClassic,
    bool IsAudio,
    bool CanToggleConnection,
    int? BatteryPercent);

public sealed class BluetoothService
{
    private const uint IOCTL_BTH_DISCONNECT_DEVICE = 0x0041000C;
    private const uint BLUETOOTH_SERVICE_DISABLE = 0x00;
    private const uint BLUETOOTH_SERVICE_ENABLE = 0x01;

    private static readonly Guid AudioSinkServiceUuid = new("0000110B-0000-1000-8000-00805F9B34FB");
    private static readonly Guid HandsFreeServiceUuid = new("0000111E-0000-1000-8000-00805F9B34FB");

    [StructLayout(LayoutKind.Sequential)]
    private struct BLUETOOTH_FIND_RADIO_PARAMS
    {
        public uint dwSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BLUETOOTH_DEVICE_SEARCH_PARAMS
    {
        public uint dwSize;
        [MarshalAs(UnmanagedType.Bool)] public bool fReturnAuthenticated;
        [MarshalAs(UnmanagedType.Bool)] public bool fReturnRemembered;
        [MarshalAs(UnmanagedType.Bool)] public bool fReturnUnknown;
        [MarshalAs(UnmanagedType.Bool)] public bool fReturnConnected;
        [MarshalAs(UnmanagedType.Bool)] public bool fIssueInquiry;
        public byte cTimeoutMultiplier;
        public IntPtr hRadio;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEMTIME
    {
        public ushort wYear, wMonth, wDayOfWeek, wDay, wHour, wMinute, wSecond, wMilliseconds;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct BLUETOOTH_DEVICE_INFO
    {
        public uint dwSize;
        public ulong Address;
        public uint ulClassofDevice;
        [MarshalAs(UnmanagedType.Bool)] public bool fConnected;
        [MarshalAs(UnmanagedType.Bool)] public bool fRemembered;
        [MarshalAs(UnmanagedType.Bool)] public bool fAuthenticated;
        public SYSTEMTIME stLastSeen;
        public SYSTEMTIME stLastUsed;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)]
        public string szName;
    }

    [DllImport("BluetoothApis.dll", SetLastError = true)]
    private static extern IntPtr BluetoothFindFirstRadio(ref BLUETOOTH_FIND_RADIO_PARAMS pbtfrp, out IntPtr phRadio);

    [DllImport("BluetoothApis.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BluetoothFindRadioClose(IntPtr hFind);

    [DllImport("BluetoothApis.dll", SetLastError = true)]
    private static extern IntPtr BluetoothFindFirstDevice(ref BLUETOOTH_DEVICE_SEARCH_PARAMS pbtsp, ref BLUETOOTH_DEVICE_INFO pbtdi);

    [DllImport("BluetoothApis.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BluetoothFindNextDevice(IntPtr hFind, ref BLUETOOTH_DEVICE_INFO pbtdi);

    [DllImport("BluetoothApis.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BluetoothFindDeviceClose(IntPtr hFind);

    [DllImport("BluetoothApis.dll", SetLastError = true)]
    private static extern uint BluetoothSetServiceState(
        IntPtr hRadio,
        ref BLUETOOTH_DEVICE_INFO pbtdi,
        ref Guid pGuidService,
        uint dwServiceFlags);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        IntPtr hDevice,
        uint dwIoControlCode,
        ref ulong lpInBuffer,
        uint nInBufferSize,
        IntPtr lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    public async Task<bool> IsRadioEnabledAsync()
    {
        try
        {
            var radios = await Radio.GetRadiosAsync();
            var bt = radios.FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);
            return bt != null && bt.State == RadioState.On;
        }
        catch
        {
            return GetClassicDevicesSync().Count > 0;
        }
    }

    public async Task<bool> SetRadioEnabledAsync(bool enable)
    {
        try
        {
            var radios = await Radio.GetRadiosAsync();
            var bt = radios.FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);
            if (bt == null)
                return false;

            var access = await Radio.RequestAccessAsync();
            if (access != RadioAccessStatus.Allowed)
                return false;

            var result = await bt.SetStateAsync(enable ? RadioState.On : RadioState.Off);
            return result == RadioAccessStatus.Allowed;
        }
        catch
        {
            return false;
        }
    }

    public async Task<List<BluetoothDeviceItem>> GetPairedDevicesAsync()
    {
        var map = new Dictionary<ulong, BluetoothDeviceItem>();

        var classicList = await Task.Run(GetClassicDevicesSync);
        foreach (var item in classicList)
        {
            map[item.Address] = item;
        }

        try
        {
            string[] props =
            {
                "System.Devices.Aep.IsConnected",
                "System.Devices.Aep.DeviceAddress",
                "System.Devices.BatteryLifePercent"
            };

            // Classic paired via WinRT
            var classicWinRt = await DeviceInformation.FindAllAsync(
                BluetoothDevice.GetDeviceSelectorFromPairingState(true), props);
            MergeWinRtDevices(map, classicWinRt, isClassic: true);

            // BLE paired via WinRT
            var bleWinRt = await DeviceInformation.FindAllAsync(
                BluetoothLEDevice.GetDeviceSelectorFromPairingState(true), props);
            MergeWinRtDevices(map, bleWinRt, isClassic: false);
        }
        catch
        {
        }

        return map.Values
            .OrderByDescending(d => d.IsConnected)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static void MergeWinRtDevices(
        Dictionary<ulong, BluetoothDeviceItem> map,
        DeviceInformationCollection devices,
        bool isClassic)
    {
        foreach (var dev in devices)
        {
            if (string.IsNullOrWhiteSpace(dev.Name))
                continue;

            ulong addr = ParseMacFromIdOrProps(dev);
            if (addr == 0)
                continue;

            bool isConn = dev.Properties.TryGetValue("System.Devices.Aep.IsConnected", out var connObj) &&
                          connObj is bool b && b;

            int? battery = null;
            if (dev.Properties.TryGetValue("System.Devices.BatteryLifePercent", out var batObj) && batObj != null)
            {
                try { battery = Convert.ToInt32(batObj); } catch { }
            }

            if (map.TryGetValue(addr, out var existing))
            {
                map[addr] = existing with
                {
                    IsConnected = existing.IsConnected || isConn,
                    BatteryPercent = battery ?? existing.BatteryPercent,
                    Id = string.IsNullOrEmpty(existing.Id) ? dev.Id : existing.Id
                };
            }
            else
            {
                bool canToggle = isClassic;
                map[addr] = new BluetoothDeviceItem(
                    dev.Name,
                    dev.Id,
                    addr,
                    isConn,
                    IsClassic: isClassic,
                    IsAudio: false,
                    CanToggleConnection: canToggle,
                    BatteryPercent: battery);
            }
        }
    }

    private static ulong ParseMacFromIdOrProps(DeviceInformation dev)
    {
        if (dev.Properties.TryGetValue("System.Devices.Aep.DeviceAddress", out var addrObj) &&
            addrObj is string s && !string.IsNullOrWhiteSpace(s))
        {
            var hex = s.Replace(":", "").Replace("-", "").Trim();
            if (ulong.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out ulong parsed))
                return parsed;
        }

        var matches = Regex.Matches(dev.Id, @"([0-9a-fA-F]{2}(?:[:\-]?[0-9a-fA-F]{2}){5})");
        if (matches.Count > 0)
        {
            var hex = matches[^1].Groups[1].Value.Replace(":", "").Replace("-", "");
            if (ulong.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out ulong parsed))
                return parsed;
        }

        return 0;
    }

    private static List<BluetoothDeviceItem> GetClassicDevicesSync()
    {
        var list = new List<BluetoothDeviceItem>();
        var rp = new BLUETOOTH_FIND_RADIO_PARAMS { dwSize = (uint)Marshal.SizeOf<BLUETOOTH_FIND_RADIO_PARAMS>() };
        IntPtr hFindRadio = BluetoothFindFirstRadio(ref rp, out IntPtr hRadio);
        if (hFindRadio == IntPtr.Zero || hRadio == IntPtr.Zero)
            return list;

        try
        {
            var sp = new BLUETOOTH_DEVICE_SEARCH_PARAMS
            {
                dwSize = (uint)Marshal.SizeOf<BLUETOOTH_DEVICE_SEARCH_PARAMS>(),
                fReturnAuthenticated = true,
                fReturnRemembered = true,
                fReturnConnected = true,
                fReturnUnknown = false,
                fIssueInquiry = false,
                cTimeoutMultiplier = 0,
                hRadio = hRadio
            };

            var di = new BLUETOOTH_DEVICE_INFO
            {
                dwSize = (uint)Marshal.SizeOf<BLUETOOTH_DEVICE_INFO>(),
                szName = string.Empty
            };

            IntPtr hFindDev = BluetoothFindFirstDevice(ref sp, ref di);
            if (hFindDev != IntPtr.Zero)
            {
                try
                {
                    do
                    {
                        if (!string.IsNullOrWhiteSpace(di.szName))
                        {
                            // Major Device Class 4 = Audio/Video
                            uint majorClass = (di.ulClassofDevice >> 8) & 0x1F;
                            bool isAudio = majorClass == 4;
                            list.Add(new BluetoothDeviceItem(
                                di.szName,
                                string.Empty,
                                di.Address,
                                di.fConnected,
                                IsClassic: true,
                                IsAudio: isAudio,
                                CanToggleConnection: di.fConnected || isAudio,
                                BatteryPercent: null));
                        }
                    } while (BluetoothFindNextDevice(hFindDev, ref di));
                }
                finally
                {
                    BluetoothFindDeviceClose(hFindDev);
                }
            }
        }
        finally
        {
            CloseHandle(hRadio);
            BluetoothFindRadioClose(hFindRadio);
        }

        return list;
    }

    public Task<bool> DisconnectDeviceAsync(BluetoothDeviceItem device)
    {
        return Task.Run(() =>
        {
            if (device.Address == 0 || !device.IsClassic)
                return false;

            var rp = new BLUETOOTH_FIND_RADIO_PARAMS { dwSize = (uint)Marshal.SizeOf<BLUETOOTH_FIND_RADIO_PARAMS>() };
            IntPtr hFindRadio = BluetoothFindFirstRadio(ref rp, out IntPtr hRadio);
            if (hFindRadio == IntPtr.Zero || hRadio == IntPtr.Zero)
                return false;

            bool anySuccess = false;
            try
            {
                if (device.IsAudio)
                {
                    var di = new BLUETOOTH_DEVICE_INFO
                    {
                        dwSize = (uint)Marshal.SizeOf<BLUETOOTH_DEVICE_INFO>(),
                        Address = device.Address,
                        szName = device.Name
                    };
                    var a2dp = AudioSinkServiceUuid;
                    var hfp = HandsFreeServiceUuid;
                    if (BluetoothSetServiceState(hRadio, ref di, ref a2dp, BLUETOOTH_SERVICE_DISABLE) == 0)
                        anySuccess = true;
                    if (BluetoothSetServiceState(hRadio, ref di, ref hfp, BLUETOOTH_SERVICE_DISABLE) == 0)
                        anySuccess = true;
                }

                ulong addr = device.Address;
                if (DeviceIoControl(hRadio, IOCTL_BTH_DISCONNECT_DEVICE, ref addr, 8, IntPtr.Zero, 0, out _, IntPtr.Zero))
                    anySuccess = true;
            }
            finally
            {
                CloseHandle(hRadio);
                BluetoothFindRadioClose(hFindRadio);
            }

            return anySuccess;
        });
    }

    public Task<bool> ConnectDeviceAsync(BluetoothDeviceItem device)
    {
        return Task.Run(() =>
        {
            if (device.Address == 0 || !device.IsClassic || !device.IsAudio)
                return false;

            var rp = new BLUETOOTH_FIND_RADIO_PARAMS { dwSize = (uint)Marshal.SizeOf<BLUETOOTH_FIND_RADIO_PARAMS>() };
            IntPtr hFindRadio = BluetoothFindFirstRadio(ref rp, out IntPtr hRadio);
            if (hFindRadio == IntPtr.Zero || hRadio == IntPtr.Zero)
                return false;

            try
            {
                var di = new BLUETOOTH_DEVICE_INFO
                {
                    dwSize = (uint)Marshal.SizeOf<BLUETOOTH_DEVICE_INFO>(),
                    Address = device.Address,
                    szName = device.Name
                };
                var a2dp = AudioSinkServiceUuid;
                var hfp = HandsFreeServiceUuid;
                uint r1 = BluetoothSetServiceState(hRadio, ref di, ref a2dp, BLUETOOTH_SERVICE_ENABLE);
                uint r2 = BluetoothSetServiceState(hRadio, ref di, ref hfp, BLUETOOTH_SERVICE_ENABLE);
                return r1 == 0 || r2 == 0;
            }
            finally
            {
                CloseHandle(hRadio);
                BluetoothFindRadioClose(hFindRadio);
            }
        });
    }
}
