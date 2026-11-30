using System;
using System.Runtime.InteropServices;

namespace TahoeControlCenter.Services;

public sealed class FocusService
{
    private static readonly Guid CLSID_QuietHoursSettings = new("F53321FA-34F8-4B7F-B9A3-361877CB94CF");
    private static readonly Guid IID_IQuietHoursSettings = new("6BFF4732-81EC-4FFB-AE67-B6C1BC29631F");

    public const string ProfileUnrestricted = "Microsoft.QuietHoursProfile.Unrestricted";
    public const string ProfilePriorityOnly = "Microsoft.QuietHoursProfile.PriorityOnly";
    public const string ProfileAlarmsOnly = "Microsoft.QuietHoursProfile.AlarmsOnly";

    [ComImport]
    [Guid("6BFF4732-81EC-4FFB-AE67-B6C1BC29631F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IQuietHoursSettings
    {
        [PreserveSig]
        int GetUserSelectedProfile([MarshalAs(UnmanagedType.LPWStr)] out string profileId);

        [PreserveSig]
        int PutUserSelectedProfile([MarshalAs(UnmanagedType.LPWStr)] string profileId);
    }

    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(
        ref Guid rclsid,
        IntPtr pUnkOuter,
        uint dwClsContext,
        ref Guid riid,
        [MarshalAs(UnmanagedType.IUnknown)] out object? ppv);

    private const uint CLSCTX_LOCAL_SERVER = 4;

    private static IQuietHoursSettings? CreateSettings()
    {
        try
        {
            var clsid = CLSID_QuietHoursSettings;
            var iid = IID_IQuietHoursSettings;
            int hr = CoCreateInstance(ref clsid, IntPtr.Zero, CLSCTX_LOCAL_SERVER, ref iid, out var obj);
            if (hr == 0 && obj is IQuietHoursSettings settings)
                return settings;
        }
        catch
        {
        }
        return null;
    }

    public string GetCurrentProfile()
    {
        try
        {
            var settings = CreateSettings();
            if (settings == null)
                return ProfileUnrestricted;

            try
            {
                int hr = settings.GetUserSelectedProfile(out var profile);
                if (hr == 0 && !string.IsNullOrEmpty(profile))
                    return profile;
            }
            finally
            {
                Marshal.FinalReleaseComObject(settings);
            }
        }
        catch
        {
        }
        return ProfileUnrestricted;
    }

    public bool IsFocusActive()
    {
        var profile = GetCurrentProfile();
        return !string.Equals(profile, ProfileUnrestricted, StringComparison.OrdinalIgnoreCase);
    }

    public bool SetFocusActive(bool enable)
    {
        try
        {
            var settings = CreateSettings();
            if (settings == null)
                return false;

            try
            {
                int hr = settings.PutUserSelectedProfile(enable ? ProfilePriorityOnly : ProfileUnrestricted);
                return hr == 0;
            }
            finally
            {
                Marshal.FinalReleaseComObject(settings);
            }
        }
        catch
        {
            return false;
        }
    }

    public bool ToggleFocus()
    {
        bool next = !IsFocusActive();
        SetFocusActive(next);
        return IsFocusActive();
    }
}
