using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windows.Devices.WiFi;
using Windows.Networking.Connectivity;
using Windows.Security.Credentials;

namespace TahoeControlCenter.Services;

public sealed record NetworkAdapterInfo(
    string Name,
    string Description,
    bool IsAdminEnabled,
    bool IsConnected,
    bool IsWifi = false,
    string? ConnectedSsid = null);

public sealed record NetworkAdapterDetails(
    string Name,
    string Description,
    bool IsAdminEnabled,
    bool IsConnected,
    string LinkSpeedDisplay,
    string NetworkCategoryDisplay,
    string IPv4,
    string IPv6,
    bool IsWifi = false,
    string? ConnectedSsid = null);

public sealed record WifiNetworkItem(
    string Ssid,
    int SignalPercent,
    bool IsSecured,
    bool IsConnected,
    bool HasSavedProfile);

public sealed record WifiScanResult(
    List<WifiNetworkItem> Networks,
    bool LocationPermissionRequired,
    string? ErrorMessage);

public sealed class NetworkService
{
    private readonly LayoutService _layout;

    public NetworkService(LayoutService layout)
    {
        _layout = layout;
    }

    public static bool IsAdministrator()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public async Task<List<NetworkAdapterInfo>> GetAdaptersAsync()
    {
        return await Task.Run(() => GetAdaptersInternal());
    }

    public async Task<NetworkAdapterInfo?> GetPrimaryAdapterAsync()
    {
        var list = await GetAdaptersAsync();
        if (list.Count == 0)
            return null;

        var preferred = _layout.Config.PreferredNetworkAdapter;
        var match = list.FirstOrDefault(a => string.Equals(a.Name, preferred, StringComparison.OrdinalIgnoreCase));
        if (match != null)
            return match;

        var active = list.FirstOrDefault(a => a.IsAdminEnabled && a.IsConnected &&
            !a.Description.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase) &&
            !a.Description.Contains("VPN", StringComparison.OrdinalIgnoreCase) &&
            !a.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase));
        if (active != null)
            return active;

        var nonVirtual = list.FirstOrDefault(a => a.IsAdminEnabled &&
            !a.Description.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase) &&
            !a.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase));
        return nonVirtual ?? list[0];
    }

    private static List<NetworkAdapterInfo> GetAdaptersInternal()
    {
        var descriptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var wifiMap = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                    continue;
                descriptions[ni.Name] = ni.Description;
                wifiMap[ni.Name] = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
            }
        }
        catch
        {
        }

        var connectedSsids = GetConnectedWifiSsidsByInterface();

        var result = new List<NetworkAdapterInfo>();
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var oemEnc = Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            var psi = new ProcessStartInfo("netsh", "interface show interface")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = oemEnc
            };
            using var proc = Process.Start(psi);
            if (proc != null)
            {
                string output = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit(3000);

                var lines = output.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                bool pastSeparator = false;
                foreach (var raw in lines)
                {
                    var line = raw.Trim();
                    if (line.StartsWith("---"))
                    {
                        pastSeparator = true;
                        continue;
                    }
                    if (!pastSeparator)
                        continue;

                    var cols = Regex.Split(line, @"\s{2,}");
                    if (cols.Length < 4)
                        continue;

                    string admin = cols[0].Trim();
                    string conn = cols[1].Trim();
                    string name = string.Join("  ", cols.Skip(3)).Trim();
                    if (string.IsNullOrWhiteSpace(name))
                        continue;

                    bool isEnabled = admin.StartsWith("Hab", StringComparison.OrdinalIgnoreCase) ||
                                     admin.StartsWith("Enab", StringComparison.OrdinalIgnoreCase);
                    bool isConn = conn.StartsWith("Conec", StringComparison.OrdinalIgnoreCase) ||
                                  conn.StartsWith("Conne", StringComparison.OrdinalIgnoreCase);

                    descriptions.TryGetValue(name, out var desc);
                    bool isWifi = wifiMap.TryGetValue(name, out bool w)
                        ? w
                        : (name.Contains("Wi-Fi", StringComparison.OrdinalIgnoreCase) ||
                           name.Contains("WLAN", StringComparison.OrdinalIgnoreCase) ||
                           (desc?.Contains("Wireless", StringComparison.OrdinalIgnoreCase) ?? false) ||
                           (desc?.Contains("Wi-Fi", StringComparison.OrdinalIgnoreCase) ?? false));

                    connectedSsids.TryGetValue(name, out var ssid);
                    if (!isWifi && !string.IsNullOrWhiteSpace(ssid))
                        isWifi = true;

                    result.Add(new NetworkAdapterInfo(name, desc ?? string.Empty, isEnabled, isConn, isWifi, ssid));
                }
            }
        }
        catch
        {
        }

        if (result.Count == 0)
        {
            foreach (var kv in descriptions)
            {
                bool isWifi = wifiMap.TryGetValue(kv.Key, out bool w) && w;
                connectedSsids.TryGetValue(kv.Key, out var ssid);
                result.Add(new NetworkAdapterInfo(kv.Key, kv.Value, true, true, isWifi, ssid));
            }
        }

        return result;
    }

    private static Dictionary<string, string> GetConnectedWifiSsidsByInterface()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var oemEnc = Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            var psi = new ProcessStartInfo("netsh", "wlan show interfaces")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = oemEnc
            };
            using var proc = Process.Start(psi);
            if (proc == null) return map;
            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(2500);

            string? curIfName = null;
            foreach (var raw in output.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
            {
                int colon = raw.IndexOf(':');
                if (colon <= 0) continue;
                string key = raw[..colon].Trim();
                string val = raw[(colon + 1)..].Trim();

                if (key.Equals("Nome", StringComparison.OrdinalIgnoreCase) ||
                    key.Equals("Name", StringComparison.OrdinalIgnoreCase))
                {
                    curIfName = val;
                }
                else if (key.Equals("SSID", StringComparison.OrdinalIgnoreCase) &&
                         !string.IsNullOrEmpty(curIfName) &&
                         !string.IsNullOrWhiteSpace(val))
                {
                    map[curIfName] = val;
                }
            }
        }
        catch
        {
        }
        return map;
    }

    public async Task<(bool Success, NetworkAdapterInfo? Updated, string? Error)> ToggleAdapterAsync(string adapterName)
    {
        var adapters = await GetAdaptersAsync();
        var target = adapters.FirstOrDefault(a => string.Equals(a.Name, adapterName, StringComparison.OrdinalIgnoreCase));
        bool currentlyEnabled = target?.IsAdminEnabled ?? true;
        string nextState = currentlyEnabled ? "disabled" : "enabled";

        bool ok = await RunNetshSetStateAsync(adapterName, nextState);
        await Task.Delay(450);
        var updatedList = await GetAdaptersAsync();
        var updated = updatedList.FirstOrDefault(a => string.Equals(a.Name, adapterName, StringComparison.OrdinalIgnoreCase));
        return (ok, updated, ok ? null : Loc.T("Permissão negada ou falha no netsh", "Permission denied or netsh failed"));
    }

    public async Task<NetworkAdapterDetails> GetAdapterDetailsAsync(string adapterName)
    {
        var adapters = await GetAdaptersAsync();
        var info = adapters.FirstOrDefault(a => string.Equals(a.Name, adapterName, StringComparison.OrdinalIgnoreCase))
                   ?? adapters.FirstOrDefault(a => a.IsConnected)
                   ?? adapters.FirstOrDefault();

        string resolvedName = info?.Name ?? adapterName;
        string desc = info?.Description ?? string.Empty;
        bool isEnabled = info?.IsAdminEnabled ?? false;
        bool isConnected = info?.IsConnected ?? false;
        bool isWifi = info?.IsWifi ?? false;
        string? connectedSsid = info?.ConnectedSsid;

        return await Task.Run(() =>
        {
            var nic = NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(n => string.Equals(n.Name, resolvedName, StringComparison.OrdinalIgnoreCase));

            if (nic?.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                isWifi = true;

            string unavail = Loc.T("Indisponível", "Unavailable");
            string disc = Loc.T("Desconectado", "Disconnected");
            string disabled = Loc.T("Desativado", "Disabled");

            string speedDisplay;
            string ipv4 = unavail;
            string ipv6 = unavail;

            if (nic != null)
            {
                if (nic.OperationalStatus == OperationalStatus.Up && nic.Speed > 0)
                {
                    long mbps = nic.Speed / 1_000_000;
                    speedDisplay = mbps > 0 ? $"{mbps}/{mbps} Mbps" : $"{nic.Speed} bps";
                }
                else
                {
                    speedDisplay = isEnabled ? disc : disabled;
                }

                try
                {
                    var unicasts = nic.GetIPProperties().UnicastAddresses;
                    var v4 = unicasts.FirstOrDefault(u =>
                        u.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !u.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal));
                    if (v4 != null)
                        ipv4 = v4.Address.ToString();

                    var v6List = unicasts
                        .Where(u => u.Address.AddressFamily == AddressFamily.InterNetworkV6)
                        .Select(u => u.Address)
                        .ToList();

                    var v6 = v6List.FirstOrDefault(a => !a.IsIPv6LinkLocal) ?? v6List.FirstOrDefault();
                    if (v6 != null)
                        ipv6 = v6.ToString().Split('%')[0];
                }
                catch
                {
                }
            }
            else
            {
                speedDisplay = isEnabled ? disc : disabled;
            }

            string category = GetNetworkCategoryDisplay(nic?.Id);
            return new NetworkAdapterDetails(
                resolvedName,
                desc,
                isEnabled,
                isConnected,
                speedDisplay,
                category,
                ipv4,
                ipv6,
                isWifi,
                connectedSsid);
        });
    }

    public async Task<WifiScanResult> ScanWifiNetworksAsync(string? adapterName = null)
    {
        try
        {
            var access = await WiFiAdapter.RequestAccessAsync();
            if (access != WiFiAccessStatus.Allowed)
                return new WifiScanResult(new(), LocationPermissionRequired: true, null);

            var wifiAdapters = await WiFiAdapter.FindAllAdaptersAsync();
            if (wifiAdapters == null || wifiAdapters.Count == 0)
                return new WifiScanResult(new(), false, Loc.T("Nenhum adaptador Wi-Fi encontrado.", "No Wi-Fi adapter found."));

            var adapter = wifiAdapters[0];
            if (!string.IsNullOrWhiteSpace(adapterName))
            {
                var nic = NetworkInterface.GetAllNetworkInterfaces()
                    .FirstOrDefault(n => string.Equals(n.Name, adapterName, StringComparison.OrdinalIgnoreCase));
                if (nic != null && Guid.TryParse(nic.Id, out Guid targetGuid))
                {
                    var matched = wifiAdapters.FirstOrDefault(w => w.NetworkAdapter.NetworkAdapterId == targetGuid);
                    if (matched != null)
                        adapter = matched;
                }
            }

            await adapter.ScanAsync();

            var savedProfiles = await Task.Run(GetSavedWifiProfiles);
            var connectedMap = await Task.Run(GetConnectedWifiSsidsByInterface);
            var activeSsids = new HashSet<string>(connectedMap.Values, StringComparer.Ordinal);

            var bestBySsid = new Dictionary<string, WifiNetworkItem>(StringComparer.Ordinal);
            foreach (var net in adapter.NetworkReport.AvailableNetworks)
            {
                string ssid = net.Ssid?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(ssid))
                    continue;

                int sig = Math.Clamp(net.SignalBars * 20, 10, 100);
                bool secured = net.SecuritySettings.NetworkAuthenticationType != NetworkAuthenticationType.Open80211;
                bool isConn = activeSsids.Contains(ssid);
                bool isSaved = savedProfiles.Contains(ssid) || isConn;

                if (!bestBySsid.TryGetValue(ssid, out var existing) || sig > existing.SignalPercent || isConn)
                    bestBySsid[ssid] = new WifiNetworkItem(ssid, sig, secured, isConn, isSaved);
            }

            var ordered = bestBySsid.Values
                .OrderByDescending(n => n.IsConnected)
                .ThenByDescending(n => n.HasSavedProfile)
                .ThenByDescending(n => n.SignalPercent)
                .ThenBy(n => n.Ssid, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new WifiScanResult(ordered, false, null);
        }
        catch (Exception ex)
        {
            return new WifiScanResult(new(), false, ex.Message);
        }
    }

    public async Task<(bool Success, string Message)> ConnectWifiAsync(string ssid, string? password)
    {
        try
        {
            var access = await WiFiAdapter.RequestAccessAsync();
            if (access != WiFiAccessStatus.Allowed)
                return (false, Loc.T("Permissão de localização necessária para Wi-Fi.", "Location permission required for Wi-Fi."));

            var wifiAdapters = await WiFiAdapter.FindAllAdaptersAsync();
            if (wifiAdapters == null || wifiAdapters.Count == 0)
                return (false, Loc.T("Adaptador Wi-Fi indisponível.", "Wi-Fi adapter unavailable."));

            foreach (var adapter in wifiAdapters)
            {
                var target = adapter.NetworkReport.AvailableNetworks
                    .FirstOrDefault(n => string.Equals(n.Ssid?.Trim(), ssid, StringComparison.Ordinal));
                if (target == null)
                    continue;

                WiFiConnectionResult res;
                if (!string.IsNullOrEmpty(password))
                {
                    var cred = new PasswordCredential { Password = password };
                    res = await adapter.ConnectAsync(target, WiFiReconnectionKind.Automatic, cred);
                }
                else
                {
                    res = await adapter.ConnectAsync(target, WiFiReconnectionKind.Automatic);
                }

                if (res.ConnectionStatus == WiFiConnectionStatus.Success)
                    return (true, Loc.T("Conectado", "Connected"));

                string err = res.ConnectionStatus switch
                {
                    WiFiConnectionStatus.InvalidCredential => Loc.T("Senha incorreta", "Incorrect password"),
                    WiFiConnectionStatus.Timeout => Loc.T("Tempo esgotado ao conectar", "Connection timed out"),
                    WiFiConnectionStatus.NetworkNotAvailable => Loc.T("Rede indisponível", "Network unavailable"),
                    _ => res.ConnectionStatus.ToString()
                };
                return (false, err);
            }

            return (false, Loc.T("Rede não encontrada na varredura.", "Network not found in scan."));
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static HashSet<string> GetSavedWifiProfiles()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var oemEnc = Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            var psi = new ProcessStartInfo("netsh", "wlan show profiles")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = oemEnc
            };
            using var proc = Process.Start(psi);
            if (proc == null) return set;
            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(2500);

            foreach (var line in output.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = line.IndexOf(':');
                if (colon <= 0) continue;
                string left = line[..colon].Trim();
                if (!left.Contains("Perfil", StringComparison.OrdinalIgnoreCase) &&
                    !left.Contains("Profile", StringComparison.OrdinalIgnoreCase))
                    continue;
                string profile = line[(colon + 1)..].Trim();
                if (!string.IsNullOrWhiteSpace(profile))
                    set.Add(profile);
            }
        }
        catch
        {
        }
        return set;
    }

    private static string GetNetworkCategoryDisplay(string? adapterIdStr)
    {
        string unknown = Loc.T("Não identificada", "Unidentified");
        if (string.IsNullOrWhiteSpace(adapterIdStr) || !Guid.TryParse(adapterIdStr, out Guid targetAdapterId))
            return unknown;

        try
        {
            var clsid = new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B");
            var nlmType = Type.GetTypeFromCLSID(clsid);
            if (nlmType == null)
                return unknown;

            var nlmObj = Activator.CreateInstance(nlmType);
            if (nlmObj is not INetworkListManager nlm)
                return unknown;

            try
            {
                nlm.GetNetworkConnections(out var enumConns);
                try
                {
                    while (enumConns.Next(1, out var conn, out uint fetched) == 0 && fetched == 1)
                    {
                        try
                        {
                            conn.GetAdapterId(out Guid connAdapterId);
                            if (connAdapterId == targetAdapterId)
                            {
                                conn.GetNetwork(out var net);
                                try
                                {
                                    net.GetCategory(out int cat);
                                    return cat switch
                                    {
                                        0 => Loc.T("Rede Pública", "Public Network"),
                                        1 => Loc.T("Rede Privada", "Private Network"),
                                        2 => Loc.T("Rede de Domínio", "Domain Network"),
                                        _ => unknown
                                    };
                                }
                                finally
                                {
                                    try { System.Runtime.InteropServices.Marshal.ReleaseComObject(net); } catch { }
                                }
                            }
                        }
                        finally
                        {
                            try { System.Runtime.InteropServices.Marshal.ReleaseComObject(conn); } catch { }
                        }
                    }
                }
                finally
                {
                    try { System.Runtime.InteropServices.Marshal.ReleaseComObject(enumConns); } catch { }
                }
            }
            finally
            {
                try { System.Runtime.InteropServices.Marshal.ReleaseComObject(nlmObj); } catch { }
            }
        }
        catch
        {
        }

        return unknown;
    }

    [System.Runtime.InteropServices.ComImport]
    [System.Runtime.InteropServices.Guid("DCB00000-570F-4A9B-8D69-199FDBA5723B")]
    [System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsDual)]
    private interface INetworkListManager
    {
        void GetNetworks(uint flags, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Interface)] out object ppEnumNetwork);
        void GetNetwork(Guid gdNetworkId, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Interface)] out object ppNetwork);
        void GetNetworkConnections([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Interface)] out IEnumNetworkConnections ppEnum);
    }

    [System.Runtime.InteropServices.ComImport]
    [System.Runtime.InteropServices.Guid("DCB00006-570F-4A9B-8D69-199FDBA5723B")]
    [System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsDual)]
    private interface IEnumNetworkConnections
    {
        [System.Runtime.InteropServices.DispId(-4)]
        void _NewEnum([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.IUnknown)] out object pVal);

        [System.Runtime.InteropServices.PreserveSig]
        int Next(uint celt, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Interface)] out INetworkConnection rgelt, out uint pceltFetched);
    }

    [System.Runtime.InteropServices.ComImport]
    [System.Runtime.InteropServices.Guid("DCB00005-570F-4A9B-8D69-199FDBA5723B")]
    [System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsDual)]
    private interface INetworkConnection
    {
        void GetNetwork([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Interface)] out INetwork ppNetwork);
        void IsConnectedToInternet(out bool pbIsConnected);
        void IsConnected(out bool pbIsConnected);
        void GetConnectivity(out uint pConnectivity);
        void GetConnectionId(out Guid pgdConnectionId);
        void GetAdapterId(out Guid pgdAdapterId);
    }

    [System.Runtime.InteropServices.ComImport]
    [System.Runtime.InteropServices.Guid("DCB00002-570F-4A9B-8D69-199FDBA5723B")]
    [System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsDual)]
    private interface INetwork
    {
        void GetName([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.BStr)] out string pszNetworkName);
        void SetName([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.BStr)] string szNetworkNewName);
        void GetDescription([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.BStr)] out string pszDescription);
        void SetDescription([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.BStr)] string szDescription);
        void GetNetworkId(out Guid pgdGuidNetworkId);
        void GetDomainType(out uint pNetworkType);
        void GetNetworkConnections([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Interface)] out IEnumNetworkConnections ppEnumNetworkConnection);
        void GetTimeCreatedAndConnected(out uint pdwLowDateTimeCreated, out uint pdwHighDateTimeCreated, out uint pdwLowDateTimeConnected, out uint pdwHighDateTimeConnected);
        void IsConnectedToInternet(out bool pbIsConnected);
        void IsConnected(out bool pbIsConnected);
        void GetConnectivity(out uint pConnectivity);
        void GetCategory(out int pCategory);
    }

    private static async Task<bool> RunNetshSetStateAsync(string adapterName, string state)
    {
        return await Task.Run(() =>
        {
            string args = $"interface set interface name=\"{adapterName}\" admin={state}";
            try
            {
                if (IsAdministrator())
                {
                    var psi = new ProcessStartInfo("netsh", args)
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };
                    using var p = Process.Start(psi);
                    p?.WaitForExit(6000);
                    return p?.ExitCode == 0;
                }
                else
                {
                    var psi = new ProcessStartInfo("netsh", args)
                    {
                        CreateNoWindow = true,
                        UseShellExecute = true,
                        Verb = "runas",
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                    using var p = Process.Start(psi);
                    p?.WaitForExit(10000);
                    return p?.ExitCode == 0;
                }
            }
            catch
            {
                return false;
            }
        });
    }
}
