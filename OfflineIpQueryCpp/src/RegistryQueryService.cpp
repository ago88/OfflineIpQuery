#include "RegistryQueryService.hpp"
#include "PrivilegeHelper.hpp"

#include <winsock2.h>
#include <windows.h>
#include <iphlpapi.h>

#include <algorithm>
#include <ctime>
#include <cwctype>
#include <map>
#include <optional>
#include <set>
#include <sstream>
#include <vector>

namespace
{
    constexpr const wchar_t* kOfflineSystemMount = L"__OIP_SYSTEM";
    constexpr const wchar_t* kOfflineSoftwareMount = L"__OIP_SOFTWARE";
    constexpr const wchar_t* kNetworkGuid = L"{4d36e972-e325-11ce-bfc1-08002be10318}";
    constexpr REGSAM kRegRead64 = KEY_READ | KEY_WOW64_64KEY;

    struct CaseInsensitiveLess
    {
        bool operator()(const std::wstring& a, const std::wstring& b) const
        {
            return _wcsicmp(a.c_str(), b.c_str()) < 0;
        }
    };

    std::wstring Utf8ToWide(const char* str)
    {
        if (!str || *str == '\0')
        {
            return {};
        }
        const int len = MultiByteToWideChar(CP_UTF8, 0, str, -1, nullptr, 0);
        if (len <= 1)
        {
            return {};
        }
        std::wstring result(static_cast<size_t>(len - 1), L'\0');
        MultiByteToWideChar(CP_UTF8, 0, str, -1, result.data(), len);
        return result;
    }

    std::wstring Trim(const std::wstring& s)
    {
        size_t start = 0;
        while (start < s.size() && iswspace(s[start])) ++start;
        size_t end = s.size();
        while (end > start && iswspace(s[end - 1])) --end;
        return s.substr(start, end - start);
    }

    std::wstring Join(const std::vector<std::wstring>& items, const std::wstring& sep)
    {
        std::wstring out;
        for (size_t i = 0; i < items.size(); ++i)
        {
            if (i > 0) out += sep;
            out += items[i];
        }
        return out;
    }

    std::vector<std::wstring> SplitValues(const std::wstring& raw)
    {
        std::vector<std::wstring> result;
        std::wstring cur;
        for (wchar_t ch : raw)
        {
            if (ch == L' ' || ch == L',' || ch == L';' || ch == L'\t' || ch == L'\r' || ch == L'\n')
            {
                std::wstring t = Trim(cur);
                if (!t.empty() && t != L"0.0.0.0")
                {
                    result.push_back(std::move(t));
                }
                cur.clear();
            }
            else
            {
                cur.push_back(ch);
            }
        }
        std::wstring t = Trim(cur);
        if (!t.empty() && t != L"0.0.0.0")
        {
            result.push_back(std::move(t));
        }
        return result;
    }

    bool FileExists(const std::wstring& path)
    {
        const DWORD attr = GetFileAttributesW(path.c_str());
        return attr != INVALID_FILE_ATTRIBUTES && (attr & FILE_ATTRIBUTE_DIRECTORY) == 0;
    }

    std::vector<std::wstring> RegEnumSubKeys(HKEY root, const std::wstring& subKey)
    {
        std::vector<std::wstring> result;
        HKEY hKey = nullptr;
        if (RegOpenKeyExW(root, subKey.c_str(), 0, kRegRead64, &hKey) != ERROR_SUCCESS)
        {
            return result;
        }

        wchar_t nameBuf[256]{};
        for (DWORD idx = 0;; ++idx)
        {
            DWORD nameLen = 256;
            const LSTATUS rc = RegEnumKeyExW(hKey, idx, nameBuf, &nameLen, nullptr, nullptr, nullptr, nullptr);
            if (rc == ERROR_NO_MORE_ITEMS)
            {
                break;
            }
            if (rc == ERROR_SUCCESS && nameLen > 0)
            {
                result.emplace_back(nameBuf, nameLen);
            }
        }
        RegCloseKey(hKey);
        return result;
    }

    std::optional<std::wstring> RegReadString(HKEY root, const std::wstring& subKey, const std::wstring& valueName)
    {
        HKEY hKey = nullptr;
        if (RegOpenKeyExW(root, subKey.c_str(), 0, kRegRead64, &hKey) != ERROR_SUCCESS)
        {
            return std::nullopt;
        }

        DWORD type = 0;
        DWORD size = 0;
        LSTATUS rc = RegQueryValueExW(hKey, valueName.c_str(), nullptr, &type, nullptr, &size);
        if (rc != ERROR_SUCCESS || size == 0 || (type != REG_SZ && type != REG_EXPAND_SZ))
        {
            RegCloseKey(hKey);
            return std::nullopt;
        }

        std::vector<wchar_t> buf(size / sizeof(wchar_t) + 1, L'\0');
        rc = RegQueryValueExW(hKey, valueName.c_str(), nullptr, &type, reinterpret_cast<BYTE*>(buf.data()), &size);
        RegCloseKey(hKey);
        if (rc != ERROR_SUCCESS)
        {
            return std::nullopt;
        }

        return std::wstring(buf.data());
    }

    std::vector<std::wstring> RegReadMultiString(HKEY root, const std::wstring& subKey, const std::wstring& valueName)
    {
        std::vector<std::wstring> result;
        HKEY hKey = nullptr;
        if (RegOpenKeyExW(root, subKey.c_str(), 0, kRegRead64, &hKey) != ERROR_SUCCESS)
        {
            return result;
        }

        DWORD type = 0;
        DWORD size = 0;
        LSTATUS rc = RegQueryValueExW(hKey, valueName.c_str(), nullptr, &type, nullptr, &size);
        if (rc != ERROR_SUCCESS || size == 0 || type != REG_MULTI_SZ)
        {
            RegCloseKey(hKey);
            return result;
        }

        std::vector<wchar_t> buf(size / sizeof(wchar_t) + 2, L'\0');
        rc = RegQueryValueExW(hKey, valueName.c_str(), nullptr, &type, reinterpret_cast<BYTE*>(buf.data()), &size);
        RegCloseKey(hKey);
        if (rc != ERROR_SUCCESS)
        {
            return result;
        }

        const wchar_t* p = buf.data();
        while (*p != L'\0')
        {
            std::wstring item = Trim(p);
            if (!item.empty() && item != L"0.0.0.0")
            {
                result.push_back(std::move(item));
            }
            p += wcslen(p) + 1;
        }
        return result;
    }

    std::optional<DWORD> RegReadDword(HKEY root, const std::wstring& subKey, const std::wstring& valueName)
    {
        HKEY hKey = nullptr;
        if (RegOpenKeyExW(root, subKey.c_str(), 0, kRegRead64, &hKey) != ERROR_SUCCESS)
        {
            return std::nullopt;
        }

        DWORD type = 0;
        DWORD val = 0;
        DWORD size = sizeof(DWORD);
        const LSTATUS rc = RegQueryValueExW(hKey, valueName.c_str(), nullptr, &type, reinterpret_cast<BYTE*>(&val), &size);
        RegCloseKey(hKey);
        if (rc == ERROR_SUCCESS && type == REG_DWORD)
        {
            return val;
        }
        return std::nullopt;
    }

    std::vector<std::wstring> ReadStringOrMulti(const std::wstring& subKey, const std::wstring& valueName)
    {
        auto multi = RegReadMultiString(HKEY_LOCAL_MACHINE, subKey, valueName);
        if (!multi.empty())
        {
            return multi;
        }
        if (auto single = RegReadString(HKEY_LOCAL_MACHINE, subKey, valueName))
        {
            return SplitValues(*single);
        }
        return {};
    }

    std::wstring FormatMacBytes(const BYTE* addr, UINT len)
    {
        if (!addr || len == 0 || len > 8)
        {
            return {};
        }
        std::wstring out;
        wchar_t hex[4]{};
        for (UINT i = 0; i < len; ++i)
        {
            if (i > 0) out += L'-';
            swprintf_s(hex, L"%02X", addr[i]);
            out += hex;
        }
        return out;
    }

    std::wstring FormatMacString(const std::wstring& raw)
    {
        std::wstring clean;
        for (wchar_t ch : raw)
        {
            if (iswxdigit(ch))
            {
                clean.push_back(static_cast<wchar_t>(towupper(ch)));
            }
        }
        if (clean.size() != 12)
        {
            return raw;
        }
        std::wstring out;
        for (size_t i = 0; i < 6; ++i)
        {
            if (i > 0) out += L'-';
            out += clean.substr(i * 2, 2);
        }
        return out;
    }

    std::map<std::wstring, std::wstring, CaseInsensitiveLess> ReadClassMacAddresses(const std::wstring& classPath)
    {
        std::map<std::wstring, std::wstring, CaseInsensitiveLess> map;
        for (const auto& sub : RegEnumSubKeys(HKEY_LOCAL_MACHINE, classPath))
        {
            const std::wstring p = classPath + L"\\" + sub;
            auto cfgId = RegReadString(HKEY_LOCAL_MACHINE, p, L"NetCfgInstanceId");
            auto netAddr = RegReadString(HKEY_LOCAL_MACHINE, p, L"NetworkAddress");
            if (cfgId && !cfgId->empty() && netAddr && !netAddr->empty())
            {
                map[*cfgId] = FormatMacString(*netAddr);
            }
        }
        return map;
    }

    struct LiveAdapterInfo
    {
        std::wstring adapterGuid;
        std::wstring description;
        std::wstring macAddress;
        bool dhcpEnabled = false;
        std::vector<std::wstring> ipList;
        std::vector<std::wstring> maskList;
        std::vector<std::wstring> gatewayList;
        std::vector<std::wstring> dnsList;
    };

    void ReadAddrStringList(const IP_ADDR_STRING* head, std::vector<std::wstring>& ips, std::vector<std::wstring>* masks)
    {
        const IP_ADDR_STRING* node = head;
        while (node != nullptr)
        {
            std::wstring ip = Trim(Utf8ToWide(node->IpAddress.String));
            std::wstring mask = Trim(Utf8ToWide(node->IpMask.String));
            if (!ip.empty() && ip != L"0.0.0.0")
            {
                ips.push_back(std::move(ip));
                if (masks)
                {
                    masks->push_back(std::move(mask));
                }
            }
            node = node->Next;
        }
    }

    void ReadPerAdapterDns(ULONG ifIndex, std::vector<std::wstring>& dnsList)
    {
        ULONG len = 0;
        if (GetPerAdapterInfo(ifIndex, nullptr, &len) != ERROR_BUFFER_OVERFLOW || len == 0)
        {
            return;
        }

        std::vector<BYTE> buf(len);
        if (GetPerAdapterInfo(ifIndex, reinterpret_cast<PIP_PER_ADAPTER_INFO>(buf.data()), &len) == ERROR_SUCCESS)
        {
            const auto* per = reinterpret_cast<const IP_PER_ADAPTER_INFO*>(buf.data());
            ReadAddrStringList(&per->DnsServerList, dnsList, nullptr);
        }
    }

    std::map<std::wstring, LiveAdapterInfo, CaseInsensitiveLess> ReadLiveAdaptersFromIpHlpApi()
    {
        std::map<std::wstring, LiveAdapterInfo, CaseInsensitiveLess> map;
        ULONG bufLen = 0;
        DWORD ret = GetAdaptersInfo(nullptr, &bufLen);
        if (ret != ERROR_BUFFER_OVERFLOW || bufLen == 0)
        {
            return map;
        }

        std::vector<BYTE> buf(bufLen);
        ret = GetAdaptersInfo(reinterpret_cast<PIP_ADAPTER_INFO>(buf.data()), &bufLen);
        if (ret != ERROR_SUCCESS)
        {
            return map;
        }

        const IP_ADAPTER_INFO* cur = reinterpret_cast<const IP_ADAPTER_INFO*>(buf.data());
        while (cur != nullptr)
        {
            LiveAdapterInfo info;
            info.adapterGuid = Trim(Utf8ToWide(cur->AdapterName));
            info.description = Trim(Utf8ToWide(cur->Description));
            info.macAddress = FormatMacBytes(cur->Address, cur->AddressLength);
            info.dhcpEnabled = cur->DhcpEnabled != 0;

            ReadAddrStringList(&cur->IpAddressList, info.ipList, &info.maskList);
            ReadAddrStringList(&cur->GatewayList, info.gatewayList, nullptr);
            ReadPerAdapterDns(cur->Index, info.dnsList);

            if (!info.adapterGuid.empty())
            {
                map[info.adapterGuid] = std::move(info);
            }
            cur = cur->Next;
        }

        return map;
    }

    std::vector<AdapterRecord> ReadRegistryAdapters(
        const std::wstring& location,
        bool isOnline,
        wchar_t offlineDrive,
        const std::wstring& systemControlSetPath,
        const std::wstring& networkCardsPath)
    {
        std::vector<AdapterRecord> result;
        const auto macOverrides = ReadClassMacAddresses(systemControlSetPath + L"\\Control\\Class\\" + kNetworkGuid);

        for (const auto& cardSub : RegEnumSubKeys(HKEY_LOCAL_MACHINE, networkCardsPath))
        {
            const std::wstring cardPath = networkCardsPath + L"\\" + cardSub;
            auto guid = RegReadString(HKEY_LOCAL_MACHINE, cardPath, L"ServiceName");
            if (!guid || Trim(*guid).empty())
            {
                continue;
            }

            std::wstring desc = RegReadString(HKEY_LOCAL_MACHINE, cardPath, L"Description").value_or(L"");
            const std::wstring connPath = systemControlSetPath + L"\\Control\\Network\\" + kNetworkGuid + L"\\" + *guid + L"\\Connection";
            std::wstring connName = RegReadString(HKEY_LOCAL_MACHINE, connPath, L"Name").value_or(L"");

            const std::wstring ifacePath = systemControlSetPath + L"\\Services\\Tcpip\\Parameters\\Interfaces\\" + *guid;
            const bool enableDhcp = RegReadDword(HKEY_LOCAL_MACHINE, ifacePath, L"EnableDHCP").value_or(1) != 0;

            std::vector<std::wstring> ips;
            std::vector<std::wstring> masks;
            std::vector<std::wstring> gateways;
            std::vector<std::wstring> dnsList;

            if (enableDhcp)
            {
                ips = SplitValues(RegReadString(HKEY_LOCAL_MACHINE, ifacePath, L"DhcpIPAddress").value_or(L""));
                masks = SplitValues(RegReadString(HKEY_LOCAL_MACHINE, ifacePath, L"DhcpSubnetMask").value_or(L""));
                gateways = ReadStringOrMulti(ifacePath, L"DhcpDefaultGateway");
                dnsList = SplitValues(RegReadString(HKEY_LOCAL_MACHINE, ifacePath, L"DhcpNameServer").value_or(L""));

                auto manualDns = SplitValues(RegReadString(HKEY_LOCAL_MACHINE, ifacePath, L"NameServer").value_or(L""));
                if (!manualDns.empty())
                {
                    dnsList = std::move(manualDns);
                }
            }
            else
            {
                ips = ReadStringOrMulti(ifacePath, L"IPAddress");
                masks = ReadStringOrMulti(ifacePath, L"SubnetMask");
                gateways = ReadStringOrMulti(ifacePath, L"DefaultGateway");
                dnsList = SplitValues(RegReadString(HKEY_LOCAL_MACHINE, ifacePath, L"NameServer").value_or(L""));
            }

            AdapterRecord rec;
            rec.location = location;
            rec.isOnline = isOnline;
            rec.offlineDrive = offlineDrive;
            rec.serviceGuid = *guid;
            rec.connectionName = connName.empty() ? *guid : connName;
            rec.adapterName = desc;
            rec.mode = enableDhcp ? L"自动" : L"手动";
            rec.isDhcp = enableDhcp;
            rec.ipAddress = Join(ips, L", ");
            rec.subnetMask = Join(masks, L", ");
            rec.defaultGateway = Join(gateways, L", ");
            rec.primaryDns = !dnsList.empty() ? dnsList[0] : L"";
            rec.secondaryDns = dnsList.size() > 1 ? dnsList[1] : L"";
            if (auto it = macOverrides.find(*guid); it != macOverrides.end())
            {
                rec.macAddress = it->second;
            }
            rec.rawIpList = std::move(ips);
            rec.rawMaskList = std::move(masks);
            rec.rawGatewayList = std::move(gateways);
            rec.rawPrimaryDns = rec.primaryDns;
            rec.rawSecondaryDns = rec.secondaryDns;
            result.push_back(std::move(rec));
        }

        return result;
    }

    std::vector<AdapterRecord> QueryOnlineAdapters()
    {
        auto liveMap = ReadLiveAdaptersFromIpHlpApi();
        auto regAdapters = ReadRegistryAdapters(
            L"【当前系统】",
            true,
            L'\0',
            L"SYSTEM\\CurrentControlSet",
            L"SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\NetworkCards");

        std::set<std::wstring, CaseInsensitiveLess> seenGuids;
        for (auto& rec : regAdapters)
        {
            if (!rec.serviceGuid.empty())
            {
                seenGuids.insert(rec.serviceGuid);
            }

            auto it = liveMap.find(rec.serviceGuid);
            if (it == liveMap.end())
            {
                continue;
            }

            const auto& live = it->second;
            if (rec.macAddress.empty())
            {
                rec.macAddress = live.macAddress;
            }

            if (!live.ipList.empty() && live.ipList[0] != L"0.0.0.0")
            {
                const std::wstring liveIpStr = Join(live.ipList, L", ");
                const std::wstring liveMaskStr = Join(live.maskList, L", ");
                const std::wstring liveGwStr = Join(live.gatewayList, L", ");
                const std::wstring liveDns1 = !live.dnsList.empty() ? live.dnsList[0] : L"";
                const std::wstring liveDns2 = live.dnsList.size() > 1 ? live.dnsList[1] : L"";

                rec.mode = live.dhcpEnabled ? L"自动" : L"手动";
                rec.isDhcp = live.dhcpEnabled;

                if (!rec.ipAddress.empty() && _wcsicmp(rec.ipAddress.c_str(), liveIpStr.c_str()) != 0)
                {
                    rec.ipAddress = liveIpStr + L" [实际] / " + rec.ipAddress + L" [注册表]";
                }
                else
                {
                    rec.ipAddress = liveIpStr;
                }

                if (!liveMaskStr.empty()) rec.subnetMask = liveMaskStr;
                if (!liveGwStr.empty()) rec.defaultGateway = liveGwStr;
                if (!liveDns1.empty())
                {
                    rec.primaryDns = liveDns1;
                    rec.rawPrimaryDns = liveDns1;
                }
                if (!liveDns2.empty())
                {
                    rec.secondaryDns = liveDns2;
                    rec.rawSecondaryDns = liveDns2;
                }

                rec.rawIpList = live.ipList;
                rec.rawMaskList = live.maskList;
                rec.rawGatewayList = live.gatewayList;
            }
        }

        for (const auto& [guid, live] : liveMap)
        {
            if (seenGuids.contains(guid) || live.ipList.empty() || live.ipList[0] == L"0.0.0.0")
            {
                continue;
            }

            const std::wstring connPath = std::wstring(L"SYSTEM\\CurrentControlSet\\Control\\Network\\") + kNetworkGuid + L"\\" + guid + L"\\Connection";
            std::wstring connName = RegReadString(HKEY_LOCAL_MACHINE, connPath, L"Name").value_or(guid);

            AdapterRecord rec;
            rec.location = L"【当前系统】";
            rec.isOnline = true;
            rec.serviceGuid = guid;
            rec.connectionName = connName;
            rec.adapterName = live.description;
            rec.mode = live.dhcpEnabled ? L"自动" : L"手动";
            rec.isDhcp = live.dhcpEnabled;
            rec.ipAddress = Join(live.ipList, L", ");
            rec.subnetMask = Join(live.maskList, L", ");
            rec.defaultGateway = Join(live.gatewayList, L", ");
            rec.primaryDns = !live.dnsList.empty() ? live.dnsList[0] : L"";
            rec.secondaryDns = live.dnsList.size() > 1 ? live.dnsList[1] : L"";
            rec.macAddress = live.macAddress;
            rec.rawIpList = live.ipList;
            rec.rawMaskList = live.maskList;
            rec.rawGatewayList = live.gatewayList;
            rec.rawPrimaryDns = rec.primaryDns;
            rec.rawSecondaryDns = rec.secondaryDns;
            regAdapters.push_back(std::move(rec));
        }

        return regAdapters;
    }

    std::wstring FormatUnixTimestamp(DWORD unixSec)
    {
        if (unixSec == 0)
        {
            return {};
        }
        const __time64_t t = static_cast<__time64_t>(unixSec);
        tm localTm{};
        if (_localtime64_s(&localTm, &t) != 0)
        {
            return {};
        }
        wchar_t buf[32]{};
        wcsftime(buf, 32, L"%Y-%m-%d %H:%M:%S", &localTm);
        return buf;
    }

    SystemSummaryInfo ReadSystemInfo(
        const std::wstring& location,
        const std::wstring& systemRoot,
        const std::wstring& softwareCurrentVersion,
        const std::wstring& softwareLogonUi)
    {
        const std::wstring tcpipParams = systemRoot + L"\\Services\\Tcpip\\Parameters";
        SystemSummaryInfo info;
        info.location = location;
        info.hostName = RegReadString(HKEY_LOCAL_MACHINE, tcpipParams, L"HostName")
                            .value_or(RegReadString(HKEY_LOCAL_MACHINE, systemRoot + L"\\Control\\ComputerName\\ComputerName", L"ComputerName").value_or(L""));
        info.domain = RegReadString(HKEY_LOCAL_MACHINE, tcpipParams, L"Domain").value_or(L"");
        info.productName = RegReadString(HKEY_LOCAL_MACHINE, softwareCurrentVersion, L"ProductName").value_or(L"");
        info.displayVersion = RegReadString(HKEY_LOCAL_MACHINE, softwareCurrentVersion, L"DisplayVersion").value_or(L"");
        info.buildNumber = RegReadString(HKEY_LOCAL_MACHINE, softwareCurrentVersion, L"CurrentBuildNumber").value_or(L"");
        if (auto installUnix = RegReadDword(HKEY_LOCAL_MACHINE, softwareCurrentVersion, L"InstallDate"))
        {
            info.installDate = FormatUnixTimestamp(*installUnix);
        }
        info.lastLoggedOnUser = RegReadString(HKEY_LOCAL_MACHINE, softwareLogonUi, L"LastLoggedOnUser").value_or(L"");
        return info;
    }
}

namespace RegistryQueryService
{
    QueryAllResult QueryAll()
    {
        QueryAllResult result;
        std::vector<std::wstring> notes;

        result.systems.push_back(ReadSystemInfo(
            L"【当前系统】",
            L"SYSTEM\\CurrentControlSet",
            L"SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion",
            L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Authentication\\LogonUI"));

        auto online = QueryOnlineAdapters();
        result.adapters.insert(result.adapters.end(),
            std::make_move_iterator(online.begin()),
            std::make_move_iterator(online.end()));

        PrivilegeHelper::EnableRegistryHivePrivileges();

        wchar_t sysDriveBuf[16]{};
        wchar_t currentSysDrive = L'\0';
        if (GetEnvironmentVariableW(L"SystemDrive", sysDriveBuf, 16) > 0)
        {
            currentSysDrive = static_cast<wchar_t>(towupper(sysDriveBuf[0]));
        }

        for (wchar_t drive = L'C'; drive <= L'Z'; ++drive)
        {
            if (drive == currentSysDrive)
            {
                continue;
            }

            const std::wstring prefix = std::wstring(1, drive) + L":\\Windows\\System32\\Config\\";
            const std::wstring sysHive = prefix + L"SYSTEM";
            const std::wstring swHive = prefix + L"SOFTWARE";
            if (!FileExists(sysHive) || !FileExists(swHive))
            {
                continue;
            }

            RegUnLoadKeyW(HKEY_LOCAL_MACHINE, kOfflineSystemMount);
            RegUnLoadKeyW(HKEY_LOCAL_MACHINE, kOfflineSoftwareMount);

            const LSTATUS sysLoad = RegLoadKeyW(HKEY_LOCAL_MACHINE, kOfflineSystemMount, sysHive.c_str());
            const LSTATUS swLoad = RegLoadKeyW(HKEY_LOCAL_MACHINE, kOfflineSoftwareMount, swHive.c_str());

            if (sysLoad == ERROR_SUCCESS && swLoad == ERROR_SUCCESS)
            {
                const DWORD defaultSet = RegReadDword(HKEY_LOCAL_MACHINE, std::wstring(kOfflineSystemMount) + L"\\Select", L"Default").value_or(1);
                wchar_t csBuf[32]{};
                swprintf_s(csBuf, L"ControlSet%03u", defaultSet);

                const std::wstring location = L"【离线系统 " + std::wstring(1, drive) + L":】";
                const std::wstring sysRoot = std::wstring(kOfflineSystemMount) + L"\\" + csBuf;
                const std::wstring swCv = std::wstring(kOfflineSoftwareMount) + L"\\Microsoft\\Windows NT\\CurrentVersion";
                const std::wstring swLogon = std::wstring(kOfflineSoftwareMount) + L"\\Microsoft\\Windows\\CurrentVersion\\Authentication\\LogonUI";

                result.systems.push_back(ReadSystemInfo(location, sysRoot, swCv, swLogon));

                auto offline = ReadRegistryAdapters(
                    location,
                    false,
                    drive,
                    sysRoot,
                    swCv + L"\\NetworkCards");
                result.adapters.insert(result.adapters.end(),
                    std::make_move_iterator(offline.begin()),
                    std::make_move_iterator(offline.end()));
            }
            else
            {
                std::wstringstream ss;
                ss << L"挂载 " << drive << L": 盘离线注册表失败 (SYSTEM=" << sysLoad << L", SOFTWARE=" << swLoad << L")";
                notes.push_back(ss.str());
            }

            if (sysLoad == ERROR_SUCCESS) RegUnLoadKeyW(HKEY_LOCAL_MACHINE, kOfflineSystemMount);
            if (swLoad == ERROR_SUCCESS) RegUnLoadKeyW(HKEY_LOCAL_MACHINE, kOfflineSoftwareMount);
        }

        for (size_t i = 0; i < result.adapters.size(); ++i)
        {
            result.adapters[i].index = static_cast<int>(i + 1);
        }

        result.diagnosticNote = Join(notes, L"\r\n");
        return result;
    }
}
