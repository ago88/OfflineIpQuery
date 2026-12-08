using System.Runtime.InteropServices;
using System.Text;

namespace OfflineIpQuery;

/// <summary>
/// 在线与离线系统的注册表 / 网卡 IPv4 / 系统信息查询服务。
/// </summary>
internal static unsafe class RegistryQueryService
{
    private const string OfflineSystemMount = "__OIP_SYSTEM";
    private const string OfflineSoftwareMount = "__OIP_SOFTWARE";
    private const string NetworkGuid = "{4d36e972-e325-11ce-bfc1-08002be10318}";

    public static (List<AdapterRecord> Adapters, List<SystemSummaryInfo> Systems, string DiagnosticNote) QueryAll()
    {
        var adapters = new List<AdapterRecord>();
        var systems = new List<SystemSummaryInfo>();
        var notes = new List<string>();

        // 1. 查询当前（在线/PE）系统
        try
        {
            systems.Add(ReadSystemInfo(
                location: "【当前系统】",
                systemRoot: "SYSTEM\\CurrentControlSet",
                softwareCurrentVersion: "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion",
                softwareLogonUi: "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Authentication\\LogonUI"));

            adapters.AddRange(QueryOnlineAdapters());
        }
        catch (Exception ex)
        {
            notes.Add($"查询当前系统异常: {ex.Message}");
        }

        // 2. 遍历盘符查询离线系统
        PrivilegeHelper.EnableRegistryHivePrivileges();

        string? sysDriveEnv = Environment.GetEnvironmentVariable("SystemDrive");
        char currentSysDrive = !string.IsNullOrEmpty(sysDriveEnv) ? char.ToUpperInvariant(sysDriveEnv[0]) : '\0';

        for (char drive = 'C'; drive <= 'Z'; drive++)
        {
            if (drive == currentSysDrive)
            {
                continue;
            }

            string sysHive = $"{drive}:\\Windows\\System32\\Config\\SYSTEM";
            string swHive = $"{drive}:\\Windows\\System32\\Config\\SOFTWARE";
            if (!File.Exists(sysHive) || !File.Exists(swHive))
            {
                continue;
            }

            // 清理可能残留的挂载点
            Win32.RegUnLoadKeyW(Win32.HKEY_LOCAL_MACHINE, OfflineSystemMount);
            Win32.RegUnLoadKeyW(Win32.HKEY_LOCAL_MACHINE, OfflineSoftwareMount);

            int sysLoad = Win32.RegLoadKeyW(Win32.HKEY_LOCAL_MACHINE, OfflineSystemMount, sysHive);
            int swLoad = Win32.RegLoadKeyW(Win32.HKEY_LOCAL_MACHINE, OfflineSoftwareMount, swHive);

            try
            {
                if (sysLoad != Win32.ERROR_SUCCESS || swLoad != Win32.ERROR_SUCCESS)
                {
                    notes.Add($"挂载 {drive}: 盘离线注册表失败 (SYSTEM={sysLoad}, SOFTWARE={swLoad})");
                    continue;
                }

                uint defaultSet = RegReadDword(Win32.HKEY_LOCAL_MACHINE, $"{OfflineSystemMount}\\Select", "Default") ?? 1;
                string controlSet = $"ControlSet{defaultSet:D3}";
                string location = $"【离线系统 {drive}:】";

                systems.Add(ReadSystemInfo(
                    location: location,
                    systemRoot: $"{OfflineSystemMount}\\{controlSet}",
                    softwareCurrentVersion: $"{OfflineSoftwareMount}\\Microsoft\\Windows NT\\CurrentVersion",
                    softwareLogonUi: $"{OfflineSoftwareMount}\\Microsoft\\Windows\\CurrentVersion\\Authentication\\LogonUI"));

                var offlineAdapters = ReadRegistryAdapters(
                    location: location,
                    isOnline: false,
                    offlineDrive: drive,
                    systemControlSetPath: $"{OfflineSystemMount}\\{controlSet}",
                    networkCardsPath: $"{OfflineSoftwareMount}\\Microsoft\\Windows NT\\CurrentVersion\\NetworkCards");

                adapters.AddRange(offlineAdapters);
            }
            catch (Exception ex)
            {
                notes.Add($"读取 {drive}: 盘离线系统失败: {ex.Message}");
            }
            finally
            {
                if (sysLoad == Win32.ERROR_SUCCESS)
                {
                    Win32.RegUnLoadKeyW(Win32.HKEY_LOCAL_MACHINE, OfflineSystemMount);
                }
                if (swLoad == Win32.ERROR_SUCCESS)
                {
                    Win32.RegUnLoadKeyW(Win32.HKEY_LOCAL_MACHINE, OfflineSoftwareMount);
                }
            }
        }

        // 重新编号
        for (int i = 0; i < adapters.Count; i++)
        {
            adapters[i].Index = i + 1;
        }

        return (adapters, systems, string.Join(Environment.NewLine, notes));
    }

    private static List<AdapterRecord> QueryOnlineAdapters()
    {
        var liveMap = ReadLiveAdaptersFromIpHlpApi();
        var regAdapters = ReadRegistryAdapters(
            location: "【当前系统】",
            isOnline: true,
            offlineDrive: null,
            systemControlSetPath: "SYSTEM\\CurrentControlSet",
            networkCardsPath: "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\NetworkCards");

        var seenGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rec in regAdapters)
        {
            if (!string.IsNullOrEmpty(rec.ServiceGuid))
            {
                seenGuids.Add(rec.ServiceGuid);
            }

            if (liveMap.TryGetValue(rec.ServiceGuid, out var live))
            {
                if (string.IsNullOrWhiteSpace(rec.MacAddress))
                {
                    rec.MacAddress = live.MacAddress;
                }

                // 将实际运行时状态与注册表对比融合
                bool hasLiveIp = live.IpList.Count > 0 && live.IpList[0] != "0.0.0.0";
                if (hasLiveIp)
                {
                    string liveIpStr = string.Join(", ", live.IpList);
                    string liveMaskStr = string.Join(", ", live.MaskList);
                    string liveGwStr = string.Join(", ", live.GatewayList);
                    string liveDns1 = live.DnsList.Count > 0 ? live.DnsList[0] : "";
                    string liveDns2 = live.DnsList.Count > 1 ? live.DnsList[1] : "";

                    rec.Mode = live.DhcpEnabled ? "自动" : "手动";
                    rec.IsDhcp = live.DhcpEnabled;

                    rec.IpAddress = (!string.IsNullOrEmpty(rec.IpAddress) && !string.Equals(rec.IpAddress, liveIpStr, StringComparison.OrdinalIgnoreCase))
                        ? $"{liveIpStr} [实际] / {rec.IpAddress} [注册表]"
                        : liveIpStr;
                    rec.SubnetMask = string.IsNullOrEmpty(liveMaskStr) ? rec.SubnetMask : liveMaskStr;
                    rec.DefaultGateway = string.IsNullOrEmpty(liveGwStr) ? rec.DefaultGateway : liveGwStr;

                    if (!string.IsNullOrEmpty(liveDns1))
                    {
                        rec.PrimaryDns = liveDns1;
                        rec.RawPrimaryDns = liveDns1;
                    }
                    if (!string.IsNullOrEmpty(liveDns2))
                    {
                        rec.SecondaryDns = liveDns2;
                        rec.RawSecondaryDns = liveDns2;
                    }

                    rec.RawIpList = live.IpList;
                    rec.RawMaskList = live.MaskList;
                    rec.RawGatewayList = live.GatewayList;
                }
            }
        }

        // 补充仅出现在实时 API（如虚拟网卡/USB网卡）但不在 NetworkCards 中的记录
        foreach (var kv in liveMap)
        {
            if (seenGuids.Contains(kv.Key))
            {
                continue;
            }

            var live = kv.Value;
            if (live.IpList.Count == 0 || live.IpList[0] == "0.0.0.0")
            {
                continue;
            }

            string connName = RegReadString(
                Win32.HKEY_LOCAL_MACHINE,
                $"SYSTEM\\CurrentControlSet\\Control\\Network\\{NetworkGuid}\\{live.AdapterGuid}\\Connection",
                "Name") ?? live.AdapterGuid;

            regAdapters.Add(new AdapterRecord
            {
                Location = "【当前系统】",
                IsOnline = true,
                ServiceGuid = live.AdapterGuid,
                ConnectionName = connName,
                AdapterName = live.Description,
                Mode = live.DhcpEnabled ? "自动" : "手动",
                IsDhcp = live.DhcpEnabled,
                IpAddress = string.Join(", ", live.IpList),
                SubnetMask = string.Join(", ", live.MaskList),
                DefaultGateway = string.Join(", ", live.GatewayList),
                PrimaryDns = live.DnsList.Count > 0 ? live.DnsList[0] : "",
                SecondaryDns = live.DnsList.Count > 1 ? live.DnsList[1] : "",
                MacAddress = live.MacAddress,
                RawIpList = live.IpList,
                RawMaskList = live.MaskList,
                RawGatewayList = live.GatewayList,
                RawPrimaryDns = live.DnsList.Count > 0 ? live.DnsList[0] : "",
                RawSecondaryDns = live.DnsList.Count > 1 ? live.DnsList[1] : ""
            });
        }

        return regAdapters;
    }

    private static List<AdapterRecord> ReadRegistryAdapters(
        string location,
        bool isOnline,
        char? offlineDrive,
        string systemControlSetPath,
        string networkCardsPath)
    {
        var result = new List<AdapterRecord>();
        var macOverrides = ReadClassMacAddresses($"{systemControlSetPath}\\Control\\Class\\{NetworkGuid}");

        foreach (string cardSubKey in RegEnumSubKeys(Win32.HKEY_LOCAL_MACHINE, networkCardsPath))
        {
            string cardPath = $"{networkCardsPath}\\{cardSubKey}";
            string? guid = RegReadString(Win32.HKEY_LOCAL_MACHINE, cardPath, "ServiceName");
            if (string.IsNullOrWhiteSpace(guid))
            {
                continue;
            }

            string desc = RegReadString(Win32.HKEY_LOCAL_MACHINE, cardPath, "Description") ?? "";
            string connPath = $"{systemControlSetPath}\\Control\\Network\\{NetworkGuid}\\{guid}\\Connection";
            string connName = RegReadString(Win32.HKEY_LOCAL_MACHINE, connPath, "Name") ?? "";

            string ifacePath = $"{systemControlSetPath}\\Services\\Tcpip\\Parameters\\Interfaces\\{guid}";
            bool enableDhcp = (RegReadDword(Win32.HKEY_LOCAL_MACHINE, ifacePath, "EnableDHCP") ?? 1) != 0;

            List<string> ips;
            List<string> masks;
            List<string> gateways;
            List<string> dnsList;

            if (enableDhcp)
            {
                ips = SplitValues(RegReadString(Win32.HKEY_LOCAL_MACHINE, ifacePath, "DhcpIPAddress"));
                masks = SplitValues(RegReadString(Win32.HKEY_LOCAL_MACHINE, ifacePath, "DhcpSubnetMask"));
                gateways = ReadStringOrMulti(ifacePath, "DhcpDefaultGateway");
                dnsList = SplitValues(RegReadString(Win32.HKEY_LOCAL_MACHINE, ifacePath, "DhcpNameServer"));

                // 若用户配置了静态 DNS（在 DHCP 获取 IP 场景很常见）
                var manualDns = SplitValues(RegReadString(Win32.HKEY_LOCAL_MACHINE, ifacePath, "NameServer"));
                if (manualDns.Count > 0)
                {
                    dnsList = manualDns;
                }
            }
            else
            {
                ips = ReadStringOrMulti(ifacePath, "IPAddress");
                masks = ReadStringOrMulti(ifacePath, "SubnetMask");
                gateways = ReadStringOrMulti(ifacePath, "DefaultGateway");
                dnsList = SplitValues(RegReadString(Win32.HKEY_LOCAL_MACHINE, ifacePath, "NameServer"));
            }

            macOverrides.TryGetValue(guid, out string? mac);

            result.Add(new AdapterRecord
            {
                Location = location,
                IsOnline = isOnline,
                OfflineDrive = offlineDrive,
                ServiceGuid = guid,
                ConnectionName = string.IsNullOrEmpty(connName) ? guid : connName,
                AdapterName = desc,
                Mode = enableDhcp ? "自动" : "手动",
                IsDhcp = enableDhcp,
                IpAddress = string.Join(", ", ips),
                SubnetMask = string.Join(", ", masks),
                DefaultGateway = string.Join(", ", gateways),
                PrimaryDns = dnsList.Count > 0 ? dnsList[0] : "",
                SecondaryDns = dnsList.Count > 1 ? dnsList[1] : "",
                MacAddress = mac ?? "",
                RawIpList = ips,
                RawMaskList = masks,
                RawGatewayList = gateways,
                RawPrimaryDns = dnsList.Count > 0 ? dnsList[0] : "",
                RawSecondaryDns = dnsList.Count > 1 ? dnsList[1] : ""
            });
        }

        return result;
    }

    private static Dictionary<string, string> ReadClassMacAddresses(string classPath)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string sub in RegEnumSubKeys(Win32.HKEY_LOCAL_MACHINE, classPath))
        {
            string p = $"{classPath}\\{sub}";
            string? netCfgId = RegReadString(Win32.HKEY_LOCAL_MACHINE, p, "NetCfgInstanceId");
            string? netAddr = RegReadString(Win32.HKEY_LOCAL_MACHINE, p, "NetworkAddress");
            if (!string.IsNullOrWhiteSpace(netCfgId) && !string.IsNullOrWhiteSpace(netAddr))
            {
                map[netCfgId] = FormatMacString(netAddr);
            }
        }
        return map;
    }

    private static SystemSummaryInfo ReadSystemInfo(
        string location,
        string systemRoot,
        string softwareCurrentVersion,
        string softwareLogonUi)
    {
        string tcpipParams = $"{systemRoot}\\Services\\Tcpip\\Parameters";
        string hostName = RegReadString(Win32.HKEY_LOCAL_MACHINE, tcpipParams, "HostName")
                          ?? RegReadString(Win32.HKEY_LOCAL_MACHINE, $"{systemRoot}\\Control\\ComputerName\\ComputerName", "ComputerName")
                          ?? "";
        string domain = RegReadString(Win32.HKEY_LOCAL_MACHINE, tcpipParams, "Domain") ?? "";
        string productName = RegReadString(Win32.HKEY_LOCAL_MACHINE, softwareCurrentVersion, "ProductName") ?? "";
        string displayVersion = RegReadString(Win32.HKEY_LOCAL_MACHINE, softwareCurrentVersion, "DisplayVersion") ?? "";
        string buildNumber = RegReadString(Win32.HKEY_LOCAL_MACHINE, softwareCurrentVersion, "CurrentBuildNumber") ?? "";
        uint? installUnix = RegReadDword(Win32.HKEY_LOCAL_MACHINE, softwareCurrentVersion, "InstallDate");
        string lastUser = RegReadString(Win32.HKEY_LOCAL_MACHINE, softwareLogonUi, "LastLoggedOnUser") ?? "";

        string installDate = "";
        if (installUnix is > 0)
        {
            var dt = DateTimeOffset.FromUnixTimeSeconds(installUnix.Value).ToLocalTime();
            installDate = dt.ToString("yyyy-MM-dd HH:mm:ss");
        }

        return new SystemSummaryInfo
        {
            Location = location,
            HostName = hostName,
            Domain = domain,
            ProductName = productName,
            DisplayVersion = displayVersion,
            BuildNumber = buildNumber,
            InstallDate = installDate,
            LastLoggedOnUser = lastUser
        };
    }

    // ── 实时网卡信息（IPHLPAPI.DLL） ──

    private sealed class LiveAdapterInfo
    {
        public string AdapterGuid = "";
        public string Description = "";
        public string MacAddress = "";
        public bool DhcpEnabled;
        public List<string> IpList = [];
        public List<string> MaskList = [];
        public List<string> GatewayList = [];
        public List<string> DnsList = [];
    }

    private static Dictionary<string, LiveAdapterInfo> ReadLiveAdaptersFromIpHlpApi()
    {
        var dict = new Dictionary<string, LiveAdapterInfo>(StringComparer.OrdinalIgnoreCase);

        uint bufLen = 0;
        uint ret = Win32.GetAdaptersInfo(null, &bufLen);
        if (ret != Win32.ERROR_BUFFER_OVERFLOW || bufLen == 0)
        {
            return dict;
        }

        byte[] buffer = new byte[bufLen];
        fixed (byte* pBuf = buffer)
        {
            ret = Win32.GetAdaptersInfo(pBuf, &bufLen);
            if (ret != Win32.ERROR_SUCCESS)
            {
                return dict;
            }

            var current = (Win32.IP_ADAPTER_INFO*)pBuf;
            while (current != null)
            {
                string guid = ReadFixedAscii(current->AdapterName, 260);
                string desc = ReadFixedAscii(current->Description, 132);
                string mac = FormatMacBytes(current->Address, current->AddressLength);

                var info = new LiveAdapterInfo
                {
                    AdapterGuid = guid,
                    Description = desc,
                    MacAddress = mac,
                    DhcpEnabled = current->DhcpEnabled != 0
                };

                ReadAddrStringList(&current->IpAddressList, info.IpList, info.MaskList);
                ReadAddrStringList(&current->GatewayList, info.GatewayList, null);
                ReadPerAdapterDns(current->Index, info.DnsList);

                if (!string.IsNullOrEmpty(guid))
                {
                    dict[guid] = info;
                }

                current = current->Next;
            }
        }

        return dict;
    }

    private static void ReadPerAdapterDns(uint ifIndex, List<string> dnsList)
    {
        uint len = 0;
        if (Win32.GetPerAdapterInfo(ifIndex, null, &len) != Win32.ERROR_BUFFER_OVERFLOW || len == 0)
        {
            return;
        }

        byte[] buf = new byte[len];
        fixed (byte* pBuf = buf)
        {
            if (Win32.GetPerAdapterInfo(ifIndex, pBuf, &len) == Win32.ERROR_SUCCESS)
            {
                var per = (Win32.IP_PER_ADAPTER_INFO*)pBuf;
                ReadAddrStringList(&per->DnsServerList, dnsList, null);
            }
        }
    }

    private static void ReadAddrStringList(Win32.IP_ADDR_STRING* head, List<string> ips, List<string>? masks)
    {
        var node = head;
        while (node != null)
        {
            string ip = ReadFixedAscii(node->IpAddress, 16);
            string mask = ReadFixedAscii(node->IpMask, 16);
            if (!string.IsNullOrWhiteSpace(ip) && ip != "0.0.0.0")
            {
                ips.Add(ip);
                if (masks != null)
                {
                    masks.Add(mask);
                }
            }
            node = node->Next;
        }
    }

    private static string ReadFixedAscii(byte* ptr, int maxLen)
    {
        int len = 0;
        while (len < maxLen && ptr[len] != 0)
        {
            len++;
        }
        return len == 0 ? "" : Encoding.UTF8.GetString(ptr, len);
    }

    private static string FormatMacBytes(byte* addr, uint len)
    {
        if (len == 0 || len > 8)
        {
            return "";
        }
        var parts = new string[len];
        for (int i = 0; i < len; i++)
        {
            parts[i] = $"{addr[i]:X2}";
        }
        return string.Join("-", parts);
    }

    private static string FormatMacString(string raw)
    {
        string clean = raw.Replace("-", "").Replace(":", "").Trim();
        if (clean.Length != 12)
        {
            return raw;
        }
        return string.Join("-", Enumerable.Range(0, 6).Select(i => clean.Substring(i * 2, 2).ToUpperInvariant()));
    }

    // ── 注册表原生读取辅助 ──

    private static List<string> ReadStringOrMulti(string subKey, string valueName)
    {
        var multi = RegReadMultiString(Win32.HKEY_LOCAL_MACHINE, subKey, valueName);
        if (multi.Count > 0)
        {
            return multi;
        }
        return SplitValues(RegReadString(Win32.HKEY_LOCAL_MACHINE, subKey, valueName));
    }

    private static List<string> SplitValues(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        return raw.Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => s != "0.0.0.0")
            .ToList();
    }

    private static List<string> RegEnumSubKeys(nint root, string subKey)
    {
        var list = new List<string>();
        nint hKey = 0;
        if (Win32.RegOpenKeyExW(root, subKey, 0, Win32.KEY_READ, &hKey) != Win32.ERROR_SUCCESS)
        {
            return list;
        }

        try
        {
            char* nameBuf = stackalloc char[256];
            uint index = 0;
            while (true)
            {
                uint nameLen = 256;
                int rc = Win32.RegEnumKeyExW(hKey, index, nameBuf, &nameLen, 0, 0, 0, 0);
                if (rc == Win32.ERROR_NO_MORE_ITEMS)
                {
                    break;
                }
                if (rc == Win32.ERROR_SUCCESS && nameLen > 0)
                {
                    list.Add(new string(nameBuf, 0, (int)nameLen));
                }
                index++;
            }
        }
        finally
        {
            Win32.RegCloseKey(hKey);
        }

        return list;
    }

    private static string? RegReadString(nint root, string subKey, string valueName)
    {
        nint hKey = 0;
        if (Win32.RegOpenKeyExW(root, subKey, 0, Win32.KEY_READ, &hKey) != Win32.ERROR_SUCCESS)
        {
            return null;
        }

        try
        {
            uint type = 0;
            uint size = 0;
            if (Win32.RegQueryValueExW(hKey, valueName, 0, &type, null, &size) != Win32.ERROR_SUCCESS || size == 0)
            {
                return null;
            }
            if (type != Win32.REG_SZ && type != Win32.REG_EXPAND_SZ)
            {
                return null;
            }

            byte[] buf = new byte[size];
            fixed (byte* pBuf = buf)
            {
                if (Win32.RegQueryValueExW(hKey, valueName, 0, &type, pBuf, &size) != Win32.ERROR_SUCCESS)
                {
                    return null;
                }
                string s = Encoding.Unicode.GetString(pBuf, (int)size);
                return s.TrimEnd('\0');
            }
        }
        finally
        {
            Win32.RegCloseKey(hKey);
        }
    }

    private static List<string> RegReadMultiString(nint root, string subKey, string valueName)
    {
        var list = new List<string>();
        nint hKey = 0;
        if (Win32.RegOpenKeyExW(root, subKey, 0, Win32.KEY_READ, &hKey) != Win32.ERROR_SUCCESS)
        {
            return list;
        }

        try
        {
            uint type = 0;
            uint size = 0;
            if (Win32.RegQueryValueExW(hKey, valueName, 0, &type, null, &size) != Win32.ERROR_SUCCESS || size == 0)
            {
                return list;
            }
            if (type != Win32.REG_MULTI_SZ)
            {
                return list;
            }

            byte[] buf = new byte[size];
            fixed (byte* pBuf = buf)
            {
                if (Win32.RegQueryValueExW(hKey, valueName, 0, &type, pBuf, &size) != Win32.ERROR_SUCCESS)
                {
                    return list;
                }
                string raw = Encoding.Unicode.GetString(pBuf, (int)size);
                foreach (string item in raw.Split('\0', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (!string.IsNullOrWhiteSpace(item) && item != "0.0.0.0")
                    {
                        list.Add(item);
                    }
                }
            }
        }
        finally
        {
            Win32.RegCloseKey(hKey);
        }

        return list;
    }

    private static uint? RegReadDword(nint root, string subKey, string valueName)
    {
        nint hKey = 0;
        if (Win32.RegOpenKeyExW(root, subKey, 0, Win32.KEY_READ, &hKey) != Win32.ERROR_SUCCESS)
        {
            return null;
        }

        try
        {
            uint type = 0;
            uint val = 0;
            uint size = sizeof(uint);
            if (Win32.RegQueryValueExW(hKey, valueName, 0, &type, (byte*)&val, &size) == Win32.ERROR_SUCCESS &&
                type == Win32.REG_DWORD)
            {
                return val;
            }
            return null;
        }
        finally
        {
            Win32.RegCloseKey(hKey);
        }
    }
}
