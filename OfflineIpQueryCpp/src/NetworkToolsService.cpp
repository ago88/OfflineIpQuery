#include "NetworkToolsService.hpp"

#include <windows.h>

#include <algorithm>
#include <cwctype>
#include <set>
#include <sstream>
#include <string>
#include <vector>

namespace
{
    std::wstring Trim(const std::wstring& s)
    {
        size_t start = 0;
        while (start < s.size() && iswspace(s[start])) ++start;
        size_t end = s.size();
        while (end > start && iswspace(s[end - 1])) --end;
        return s.substr(start, end - start);
    }

    std::vector<std::wstring> SplitLines(const std::wstring& text)
    {
        std::vector<std::wstring> lines;
        std::wstring cur;
        for (wchar_t ch : text)
        {
            if (ch == L'\r' || ch == L'\n')
            {
                if (!cur.empty())
                {
                    lines.push_back(std::move(cur));
                    cur.clear();
                }
            }
            else
            {
                cur.push_back(ch);
            }
        }
        if (!cur.empty())
        {
            lines.push_back(std::move(cur));
        }
        return lines;
    }

    bool ContainsCaseInsensitive(const std::wstring& haystack, const std::wstring& needle)
    {
        if (needle.empty()) return true;
        auto it = std::search(
            haystack.begin(), haystack.end(),
            needle.begin(), needle.end(),
            [](wchar_t a, wchar_t b) { return towlower(a) == towlower(b); });
        return it != haystack.end();
    }

    std::wstring DecodeOemBytes(const std::string& bytes)
    {
        if (bytes.empty()) return {};
        const UINT cp = GetOEMCP();
        int chars = MultiByteToWideChar(cp, 0, bytes.data(), static_cast<int>(bytes.size()), nullptr, 0);
        if (chars <= 0)
        {
            chars = MultiByteToWideChar(CP_UTF8, 0, bytes.data(), static_cast<int>(bytes.size()), nullptr, 0);
            if (chars <= 0) return {};
            std::wstring out(static_cast<size_t>(chars), L'\0');
            MultiByteToWideChar(CP_UTF8, 0, bytes.data(), static_cast<int>(bytes.size()), out.data(), chars);
            return out;
        }
        std::wstring out(static_cast<size_t>(chars), L'\0');
        MultiByteToWideChar(cp, 0, bytes.data(), static_cast<int>(bytes.size()), out.data(), chars);
        return out;
    }

    std::wstring ResolveNetshPath()
    {
        BOOL isWow64 = FALSE;
        if (IsWow64Process(GetCurrentProcess(), &isWow64) && isWow64)
        {
            wchar_t winDir[MAX_PATH]{};
            if (GetWindowsDirectoryW(winDir, MAX_PATH) > 0)
            {
                std::wstring sysnative = std::wstring(winDir) + L"\\Sysnative\\netsh.exe";
                const DWORD attr = GetFileAttributesW(sysnative.c_str());
                if (attr != INVALID_FILE_ATTRIBUTES)
                {
                    return sysnative;
                }
            }
        }

        wchar_t sysDir[MAX_PATH]{};
        if (GetSystemDirectoryW(sysDir, MAX_PATH) > 0)
        {
            return std::wstring(sysDir) + L"\\netsh.exe";
        }
        return L"netsh.exe";
    }

    struct NetshResult
    {
        int exitCode = -1;
        std::wstring output;
    };

    NetshResult RunNetsh(const std::wstring& arguments)
    {
        SECURITY_ATTRIBUTES sa{};
        sa.nLength = sizeof(sa);
        sa.bInheritHandle = TRUE;

        HANDLE hRead = nullptr;
        HANDLE hWrite = nullptr;
        if (!CreatePipe(&hRead, &hWrite, &sa, 0))
        {
            return {-1, L"CreatePipe 失败"};
        }

        SetHandleInformation(hRead, HANDLE_FLAG_INHERIT, 0);

        STARTUPINFOW si{};
        si.cb = sizeof(si);
        si.dwFlags = STARTF_USESTDHANDLES | STARTF_USESHOWWINDOW;
        si.wShowWindow = SW_HIDE;
        si.hStdOutput = hWrite;
        si.hStdError = hWrite;

        PROCESS_INFORMATION pi{};
        const std::wstring exePath = ResolveNetshPath();
        std::wstring cmdLine = L"\"" + exePath + L"\" " + arguments;

        const BOOL ok = CreateProcessW(
            nullptr,
            cmdLine.data(),
            nullptr,
            nullptr,
            TRUE,
            CREATE_NO_WINDOW,
            nullptr,
            nullptr,
            &si,
            &pi);

        CloseHandle(hWrite);

        if (!ok)
        {
            CloseHandle(hRead);
            return {-1, L"启动 netsh.exe 失败"};
        }

        std::string rawOut;
        char buf[4096];
        DWORD bytesRead = 0;
        while (ReadFile(hRead, buf, sizeof(buf), &bytesRead, nullptr) && bytesRead > 0)
        {
            rawOut.append(buf, bytesRead);
        }
        CloseHandle(hRead);

        WaitForSingleObject(pi.hProcess, 10000);
        DWORD exitCode = 1;
        GetExitCodeProcess(pi.hProcess, &exitCode);

        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);

        return {static_cast<int>(exitCode), DecodeOemBytes(rawOut)};
    }
}

namespace NetworkToolsService
{
    std::wstring QueryWifiPasswords()
    {
        const auto res = RunNetsh(L"wlan show profiles");
        if (res.exitCode != 0 || Trim(res.output).empty())
        {
            return L"无法获取WiFi信息（当前系统或PE可能未开启WLAN服务）。";
        }

        std::vector<std::wstring> profiles;
        std::set<std::wstring> seen;

        for (const auto& line : SplitLines(res.output))
        {
            const size_t colon = line.find(L':');
            if (colon == std::wstring::npos || colon == 0)
            {
                continue;
            }
            const std::wstring left = line.substr(0, colon);
            if (left.find(L"配置文件") != std::wstring::npos ||
                ContainsCaseInsensitive(left, L"Profile"))
            {
                std::wstring ssid = Trim(line.substr(colon + 1));
                if (!ssid.empty() && seen.insert(ssid).second)
                {
                    profiles.push_back(std::move(ssid));
                }
            }
        }

        if (profiles.empty())
        {
            return L"未找到WiFi配置文件。";
        }

        std::wstringstream sb;
        for (size_t i = 0; i < profiles.size(); ++i)
        {
            const auto& ssid = profiles[i];
            const auto detail = RunNetsh(L"wlan show profile name=\"" + ssid + L"\" key=clear");
            std::wstring password = L"(无密码)";

            for (const auto& line : SplitLines(detail.output))
            {
                const size_t colon = line.find(L':');
                if (colon == std::wstring::npos || colon == 0) continue;
                const std::wstring key = line.substr(0, colon);
                if (key.find(L"关键内容") != std::wstring::npos ||
                    ContainsCaseInsensitive(key, L"Key Content"))
                {
                    std::wstring val = Trim(line.substr(colon + 1));
                    if (!val.empty())
                    {
                        password = std::move(val);
                    }
                    break;
                }
            }

            if (i > 0) sb << L"\r\n";
            sb << L"WiFi: " << ssid << L"    密码: " << password;
        }
        return sb.str();
    }

    std::wstring RestoreOfflineIpToOnline(const std::vector<AdapterRecord>& allAdapters)
    {
        std::vector<const AdapterRecord*> onlineList;
        std::vector<const AdapterRecord*> offlineList;
        for (const auto& rec : allAdapters)
        {
            if (rec.isOnline) onlineList.push_back(&rec);
            else offlineList.push_back(&rec);
        }

        if (offlineList.empty() || onlineList.empty())
        {
            return L"无可恢复的网卡（未检测到同时存在的在线网卡与离线网卡记录）。";
        }

        std::wstringstream sb;
        int restoredCount = 0;

        for (const AdapterRecord* off : offlineList)
        {
            if (Trim(off->connectionName).empty())
            {
                continue;
            }

            const AdapterRecord* target = nullptr;
            for (const AdapterRecord* on : onlineList)
            {
                if (_wcsicmp(on->connectionName.c_str(), off->connectionName.c_str()) == 0)
                {
                    target = on;
                    break;
                }
            }
            if (!target && !off->adapterName.empty())
            {
                for (const AdapterRecord* on : onlineList)
                {
                    if (_wcsicmp(on->adapterName.c_str(), off->adapterName.c_str()) == 0)
                    {
                        target = on;
                        break;
                    }
                }
            }
            if (!target)
            {
                continue;
            }

            const std::wstring& ifaceName = target->connectionName;
            sb << L"[" << ifaceName << L"] <- 来自 " << off->location << L"\r\n";

            if (off->isDhcp || off->rawIpList.empty())
            {
                const auto res = RunNetsh(L"interface ipv4 set address name=\"" + ifaceName + L"\" source=dhcp");
                RunNetsh(L"interface ipv4 set dns name=\"" + ifaceName + L"\" source=dhcp");
                if (res.exitCode == 0)
                {
                    sb << L"  DHCP -> OK\r\n";
                    ++restoredCount;
                }
                else
                {
                    sb << L"  DHCP -> 失败 (" << res.exitCode << L"): " << Trim(res.output) << L"\r\n";
                }
                continue;
            }

            const std::wstring& ip1 = off->rawIpList[0];
            const std::wstring mask1 = (!off->rawMaskList.empty() && !Trim(off->rawMaskList[0]).empty())
                                         ? off->rawMaskList[0]
                                         : L"255.255.255.0";
            const std::wstring gw1 = !off->rawGatewayList.empty() ? off->rawGatewayList[0] : L"";

            std::wstring addrCmd = L"interface ipv4 set address name=\"" + ifaceName + L"\" static " + ip1 + L" " + mask1;
            if (!gw1.empty())
            {
                addrCmd += L" " + gw1 + L" 1";
            }

            const auto resIp = RunNetsh(addrCmd);
            if (resIp.exitCode == 0)
            {
                sb << L"  IP1: " << ip1 << L" / " << mask1;
                if (!gw1.empty()) sb << L" / 网关 " << gw1;
                sb << L" -> OK\r\n";
                ++restoredCount;
            }
            else
            {
                sb << L"  IP1: " << ip1 << L" -> 失败 (" << resIp.exitCode << L"): " << Trim(resIp.output) << L"\r\n";
            }

            for (size_t i = 1; i < off->rawIpList.size(); ++i)
            {
                const std::wstring& extraIp = off->rawIpList[i];
                const std::wstring extraMask = (i < off->rawMaskList.size() && !off->rawMaskList[i].empty())
                                                   ? off->rawMaskList[i]
                                                   : mask1;
                const auto resAdd = RunNetsh(L"interface ipv4 add address name=\"" + ifaceName + L"\" " + extraIp + L" " + extraMask);
                if (resAdd.exitCode == 0)
                {
                    sb << L"  IP" << (i + 1) << L": " << extraIp << L" / " << extraMask << L" -> OK\r\n";
                }
                else
                {
                    sb << L"  IP" << (i + 1) << L": " << extraIp << L" -> " << Trim(resAdd.output) << L"\r\n";
                }
            }

            if (!Trim(off->rawPrimaryDns).empty())
            {
                const auto resDns1 = RunNetsh(L"interface ipv4 set dns name=\"" + ifaceName + L"\" static " + off->rawPrimaryDns + L" primary");
                sb << L"  DNS1: " << off->rawPrimaryDns << (resDns1.exitCode == 0 ? L" -> OK\r\n" : L" -> " + Trim(resDns1.output) + L"\r\n");
            }
            if (!Trim(off->rawSecondaryDns).empty())
            {
                const auto resDns2 = RunNetsh(L"interface ipv4 add dns name=\"" + ifaceName + L"\" " + off->rawSecondaryDns + L" index=2");
                sb << L"  DNS2: " << off->rawSecondaryDns << (resDns2.exitCode == 0 ? L" -> OK\r\n" : L" -> " + Trim(resDns2.output) + L"\r\n");
            }
        }

        const std::wstring log = Trim(sb.str());
        if (restoredCount == 0 && log.empty())
        {
            return L"未找到与离线网卡名称或连接名匹配的当前系统网卡。";
        }
        return log;
    }

    std::wstring FormatSystemsSummary(const std::vector<SystemSummaryInfo>& systems)
    {
        if (systems.empty())
        {
            return L"未查询到系统信息。";
        }

        std::wstringstream sb;
        for (size_t i = 0; i < systems.size(); ++i)
        {
            const auto& sys = systems[i];
            if (i > 0) sb << L"\r\n\r\n";
            sb << sys.location << L"\r\n";
            sb << L"  主机名: " << sys.hostName << L"\r\n";
            if (!sys.domain.empty())
                sb << L"  域名: " << sys.domain << L"\r\n";
            sb << L"  系统版本: " << Trim(sys.productName + L" " + sys.displayVersion) << L" (Build " << sys.buildNumber << L")\r\n";
            if (!sys.installDate.empty())
                sb << L"  安装时间: " << sys.installDate << L"\r\n";
            if (!sys.lastLoggedOnUser.empty())
                sb << L"  最后登录: " << sys.lastLoggedOnUser;
        }
        return Trim(sb.str());
    }
}
