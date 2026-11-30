using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace TahoeControlCenter.Services;

public sealed record AudioEndpointInfo(
    string Id,
    string Name,
    bool IsDefault,
    bool IsOutput);

public sealed class AudioService
{
    private const uint DEVICE_STATE_ACTIVE = 0x00000001;
    private const uint CLSCTX_ALL = 0x17;
    private const uint STGM_READ = 0;

    private enum EDataFlow
    {
        eRender = 0,
        eCapture = 1,
        eAll = 2
    }

    private enum ERole
    {
        eConsole = 0,
        eMultimedia = 1,
        eCommunications = 2
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid fmtid;
        public uint pid;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct PropVariant
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr pointerValue;
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant pvar);

    private static readonly PropertyKey PKEY_Device_FriendlyName = new()
    {
        fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
        pid = 14
    };

    private static readonly Guid CLSID_MMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid CLSID_PolicyConfigClient = new("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9");
    private static readonly Guid IID_IAudioEndpointVolume = new("5CDF2C82-841E-4546-9722-0CF74078229A");

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, uint dwStateMask, out IMMDeviceCollection ppDevices);
        [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppEndpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr pClient);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr pClient);
    }

    [ComImport]
    [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint pcDevices);
        [PreserveSig] int Item(uint nDevice, out IMMDevice ppDevice);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        [PreserveSig] int OpenPropertyStore(uint stgmAccess, out IPropertyStore ppProperties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
        [PreserveSig] int GetState(out uint pdwState);
    }

    [ComImport]
    [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint cProps);
        [PreserveSig] int GetAt(uint iProp, out PropertyKey pkey);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant pv);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant propvar);
        [PreserveSig] int Commit();
    }

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr pNotify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr pNotify);
        [PreserveSig] int GetChannelCount(out uint pnChannelCount);
        [PreserveSig] int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
        [PreserveSig] int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
        [PreserveSig] int GetMasterVolumeLevel(out float pfLevelDB);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float pfLevel);
        [PreserveSig] int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
        [PreserveSig] int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }

    [ComImport]
    [Guid("F8679F50-850A-41CF-9C72-430F290290C8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr ppFormat);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bDefault, IntPtr ppFormat);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pEndpointFormat, IntPtr MixFormat);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pmftPeriod);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pMode);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr mode);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bFxStore, IntPtr key, IntPtr pv);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bFxStore, IntPtr key, IntPtr pv);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, ERole role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, int bVisible);
    }

    private static IMMDeviceEnumerator? CreateEnumerator()
    {
        var t = Type.GetTypeFromCLSID(CLSID_MMDeviceEnumerator);
        if (t == null) return null;
        return Activator.CreateInstance(t) as IMMDeviceEnumerator;
    }

    public (int VolumePercent, bool IsMuted, string DefaultOutputName) GetMasterVolumeState()
    {
        try
        {
            var enumerator = CreateEnumerator();
            if (enumerator == null) return (50, false, "Som");

            try
            {
                if (enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out var dev) != 0 || dev == null)
                    return (50, false, "Sem dispositivo");

                try
                {
                    string name = ReadFriendlyName(dev) ?? "Alto-falantes";
                    var iid = IID_IAudioEndpointVolume;
                    if (dev.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out var obj) == 0 && obj is IAudioEndpointVolume vol)
                    {
                        try
                        {
                            vol.GetMasterVolumeLevelScalar(out float scalar);
                            vol.GetMute(out bool muted);
                            return ((int)Math.Round(Math.Clamp(scalar, 0f, 1f) * 100f), muted, name);
                        }
                        finally
                        {
                            Marshal.FinalReleaseComObject(vol);
                        }
                    }
                    return (50, false, name);
                }
                finally
                {
                    Marshal.FinalReleaseComObject(dev);
                }
            }
            finally
            {
                Marshal.FinalReleaseComObject(enumerator);
            }
        }
        catch
        {
            return (50, false, "Som");
        }
    }

    public void SetMasterVolume(int percent)
    {
        try
        {
            var enumerator = CreateEnumerator();
            if (enumerator == null) return;
            try
            {
                if (enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out var dev) != 0 || dev == null)
                    return;
                try
                {
                    var iid = IID_IAudioEndpointVolume;
                    if (dev.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out var obj) == 0 && obj is IAudioEndpointVolume vol)
                    {
                        try
                        {
                            Guid ctx = Guid.Empty;
                            float scalar = Math.Clamp(percent, 0, 100) / 100f;
                            vol.SetMasterVolumeLevelScalar(scalar, ref ctx);
                            if (percent > 0)
                            {
                                vol.GetMute(out bool muted);
                                if (muted)
                                    vol.SetMute(false, ref ctx);
                            }
                        }
                        finally
                        {
                            Marshal.FinalReleaseComObject(vol);
                        }
                    }
                }
                finally
                {
                    Marshal.FinalReleaseComObject(dev);
                }
            }
            finally
            {
                Marshal.FinalReleaseComObject(enumerator);
            }
        }
        catch
        {
        }
    }

    public bool ToggleMute()
    {
        try
        {
            var enumerator = CreateEnumerator();
            if (enumerator == null) return false;
            try
            {
                if (enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out var dev) != 0 || dev == null)
                    return false;
                try
                {
                    var iid = IID_IAudioEndpointVolume;
                    if (dev.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out var obj) == 0 && obj is IAudioEndpointVolume vol)
                    {
                        try
                        {
                            vol.GetMute(out bool muted);
                            Guid ctx = Guid.Empty;
                            vol.SetMute(!muted, ref ctx);
                            return !muted;
                        }
                        finally
                        {
                            Marshal.FinalReleaseComObject(vol);
                        }
                    }
                }
                finally
                {
                    Marshal.FinalReleaseComObject(dev);
                }
            }
            finally
            {
                Marshal.FinalReleaseComObject(enumerator);
            }
        }
        catch
        {
        }
        return false;
    }

    public List<AudioEndpointInfo> GetActiveOutputDevices() => GetActiveEndpoints(EDataFlow.eRender);
    public List<AudioEndpointInfo> GetActiveInputDevices() => GetActiveEndpoints(EDataFlow.eCapture);

    private static List<AudioEndpointInfo> GetActiveEndpoints(EDataFlow flow)
    {
        var result = new List<AudioEndpointInfo>();
        try
        {
            var enumerator = CreateEnumerator();
            if (enumerator == null) return result;
            try
            {
                string? defaultId = null;
                if (enumerator.GetDefaultAudioEndpoint(flow, ERole.eMultimedia, out var defDev) == 0 && defDev != null)
                {
                    try { defDev.GetId(out defaultId); }
                    finally { Marshal.FinalReleaseComObject(defDev); }
                }

                // DEVICE_STATE_ACTIVE strictly filters out disabled, unplugged, and not-present endpoints
                if (enumerator.EnumAudioEndpoints(flow, DEVICE_STATE_ACTIVE, out var col) != 0 || col == null)
                    return result;

                try
                {
                    col.GetCount(out uint count);
                    for (uint i = 0; i < count; i++)
                    {
                        if (col.Item(i, out var dev) != 0 || dev == null)
                            continue;
                        try
                        {
                            dev.GetId(out string id);
                            string name = ReadFriendlyName(dev) ?? "Dispositivo";
                            bool isDef = !string.IsNullOrEmpty(defaultId) &&
                                         string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase);
                            result.Add(new AudioEndpointInfo(id, name, isDef, flow == EDataFlow.eRender));
                        }
                        finally
                        {
                            Marshal.FinalReleaseComObject(dev);
                        }
                    }
                }
                finally
                {
                    Marshal.FinalReleaseComObject(col);
                }
            }
            finally
            {
                Marshal.FinalReleaseComObject(enumerator);
            }
        }
        catch
        {
        }

        return result
            .OrderByDescending(d => d.IsDefault)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public bool SetDefaultEndpoint(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
            return false;

        try
        {
            var t = Type.GetTypeFromCLSID(CLSID_PolicyConfigClient);
            if (t == null) return false;
            var obj = Activator.CreateInstance(t);
            if (obj is not IPolicyConfig policy)
                return false;

            try
            {
                int hr1 = policy.SetDefaultEndpoint(deviceId, ERole.eConsole);
                int hr2 = policy.SetDefaultEndpoint(deviceId, ERole.eMultimedia);
                int hr3 = policy.SetDefaultEndpoint(deviceId, ERole.eCommunications);
                return hr1 == 0 || hr2 == 0 || hr3 == 0;
            }
            finally
            {
                Marshal.FinalReleaseComObject(policy);
            }
        }
        catch
        {
            return false;
        }
    }

    private static string? ReadFriendlyName(IMMDevice dev)
    {
        if (dev.OpenPropertyStore(STGM_READ, out var store) != 0 || store == null)
            return null;
        try
        {
            var key = PKEY_Device_FriendlyName;
            if (store.GetValue(ref key, out var pv) == 0)
            {
                try
                {
                    // VT_LPWSTR = 31
                    if (pv.vt == 31 && pv.pointerValue != IntPtr.Zero)
                        return Marshal.PtrToStringUni(pv.pointerValue);
                }
                finally
                {
                    PropVariantClear(ref pv);
                }
            }
        }
        finally
        {
            Marshal.FinalReleaseComObject(store);
        }
        return null;
    }
}
