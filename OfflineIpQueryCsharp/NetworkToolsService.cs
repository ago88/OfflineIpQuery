using System.Diagnostics;
using System.Text;

namespace OfflineIpQuery;

/// <summary>
/// 调用系统 netsh.exe 完成 WiFi 密码查询与离线 IP 配置恢复。
/// </summary>
internal static class NetworkToolsService
{
    public static string QueryWifiPasswords()
    {
        var (exitCode, output) = RunNetsh("wlan show profiles");
        if (exitCode != 0 || string.IsNullOrWhiteSpace(output))
        {
            return "无法获取WiFi信息（当前系统或PE可能未开启WLAN服务）。";
        }

        var profiles = new List<string>();
        foreach (string line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            int colonIdx = line.IndexOf(':');
            if (colonIdx <= 0)
            {
                continue;
            }

            string left = line[..colonIdx];
            if (left.Contains("配置文件", StringComparison.Ordinal) ||
                left.Contains("Profile", StringComparison.OrdinalIgnoreCase))
            {
                string ssid = line[(colonIdx + 1)..].Trim();
                if (!string.IsNullOrEmpty(ssid))
                {
                    profiles.Add(ssid);
                }
            }
        }

        if (profiles.Count == 0)
        {
            return "未找到WiFi配置文件。";
        }

        var sb = new StringBuilder();
        foreach (string ssid in profiles.Distinct(StringComparer.Ordinal))
        {
            var (_, detail) = RunNetsh($"wlan show profile name=\"{ssid}\" key=clear");
            string password = "(无密码)";
            foreach (string line in detail.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                int colonIdx = line.IndexOf(':');
                if (colonIdx <= 0)
                {
                    continue;
                }
                string key = line[..colonIdx];
                if (key.Contains("关键内容", StringComparison.Ordinal) ||
                    key.Contains("Key Content", StringComparison.OrdinalIgnoreCase))
                {
                    string val = line[(colonIdx + 1)..].Trim();
                    if (!string.IsNullOrEmpty(val))
                    {
                        password = val;
                    }
                    break;
                }
            }

            sb.AppendLine($"WiFi: {ssid}    密码: {password}");
        }

        return sb.ToString().TrimEnd();
    }

    public static string RestoreOfflineIpToOnline(IReadOnlyList<AdapterRecord> allAdapters)
    {
        var onlineList = allAdapters.Where(a => a.IsOnline).ToList();
        var offlineList = allAdapters.Where(a => !a.IsOnline).ToList();

        if (offlineList.Count == 0 || onlineList.Count == 0)
        {
            return "无可恢复的网卡（未检测到同时存在的在线网卡与离线网卡记录）。";
        }

        var sb = new StringBuilder();
        int restoredCount = 0;

        foreach (var off in offlineList)
        {
            if (string.IsNullOrWhiteSpace(off.ConnectionName))
            {
                continue;
            }

            // 优先按连接名称匹配，其次按网卡名称匹配
            var target = onlineList.FirstOrDefault(on =>
                             string.Equals(on.ConnectionName, off.ConnectionName, StringComparison.OrdinalIgnoreCase))
                         ?? onlineList.FirstOrDefault(on =>
                             !string.IsNullOrEmpty(off.AdapterName) &&
                             string.Equals(on.AdapterName, off.AdapterName, StringComparison.OrdinalIgnoreCase));

            if (target == null)
            {
                continue;
            }

            string ifaceName = target.ConnectionName;
            sb.AppendLine($"[{ifaceName}] <- 来自 {off.Location}");

            if (off.IsDhcp || off.RawIpList.Count == 0)
            {
                var (rc, outStr) = RunNetsh($"interface ipv4 set address name=\"{ifaceName}\" source=dhcp");
                RunNetsh($"interface ipv4 set dns name=\"{ifaceName}\" source=dhcp");
                sb.AppendLine(rc == 0 ? "  DHCP -> OK" : $"  DHCP -> 失败 ({rc}): {outStr.Trim()}");
                if (rc == 0) restoredCount++;
                continue;
            }

            // 静态 IP 恢复
            string ip1 = off.RawIpList[0];
            string mask1 = off.RawMaskList.Count > 0 && !string.IsNullOrWhiteSpace(off.RawMaskList[0])
                ? off.RawMaskList[0]
                : "255.255.255.0";
            string gw1 = off.RawGatewayList.Count > 0 ? off.RawGatewayList[0] : "";

            string addrCmd = string.IsNullOrEmpty(gw1)
                ? $"interface ipv4 set address name=\"{ifaceName}\" static {ip1} {mask1}"
                : $"interface ipv4 set address name=\"{ifaceName}\" static {ip1} {mask1} {gw1} 1";

            var (rcIp, outIp) = RunNetsh(addrCmd);
            sb.AppendLine(rcIp == 0
                ? $"  IP1: {ip1} / {mask1}{(string.IsNullOrEmpty(gw1) ? "" : $" / 网关 {gw1}")} -> OK"
                : $"  IP1: {ip1} -> 失败 ({rcIp}): {outIp.Trim()}");

            // 附加多 IP
            for (int i = 1; i < off.RawIpList.Count; i++)
            {
                string extraIp = off.RawIpList[i];
                string extraMask = i < off.RawMaskList.Count ? off.RawMaskList[i] : mask1;
                var (rcAdd, outAdd) = RunNetsh($"interface ipv4 add address name=\"{ifaceName}\" {extraIp} {extraMask}");
                sb.AppendLine(rcAdd == 0
                    ? $"  IP{i + 1}: {extraIp} / {extraMask} -> OK"
                    : $"  IP{i + 1}: {extraIp} -> {outAdd.Trim()}");
            }

            // DNS 恢复
            if (!string.IsNullOrWhiteSpace(off.RawPrimaryDns))
            {
                var (rcDns1, outDns1) = RunNetsh($"interface ipv4 set dns name=\"{ifaceName}\" static {off.RawPrimaryDns} primary");
                sb.AppendLine(rcDns1 == 0
                    ? $"  DNS1: {off.RawPrimaryDns} -> OK"
                    : $"  DNS1: {off.RawPrimaryDns} -> {outDns1.Trim()}");
            }
            if (!string.IsNullOrWhiteSpace(off.RawSecondaryDns))
            {
                var (rcDns2, outDns2) = RunNetsh($"interface ipv4 add dns name=\"{ifaceName}\" {off.RawSecondaryDns} index=2");
                sb.AppendLine(rcDns2 == 0
                    ? $"  DNS2: {off.RawSecondaryDns} -> OK"
                    : $"  DNS2: {off.RawSecondaryDns} -> {outDns2.Trim()}");
            }

            if (rcIp == 0)
            {
                restoredCount++;
            }
        }

        if (restoredCount == 0 && sb.Length == 0)
        {
            return "未找到与离线网卡名称或连接名匹配的当前系统网卡。";
        }

        return sb.ToString().TrimEnd();
    }

    public static string FormatSystemsSummary(IReadOnlyList<SystemSummaryInfo> systems)
    {
        if (systems.Count == 0)
        {
            return "未查询到系统信息。";
        }

        var sb = new StringBuilder();
        foreach (var sys in systems)
        {
            sb.AppendLine(sys.Location);
            sb.AppendLine($"  主机名: {sys.HostName}");
            if (!string.IsNullOrWhiteSpace(sys.Domain))
                sb.AppendLine($"  域名: {sys.Domain}");
            sb.AppendLine($"  系统版本: {sys.ProductName} {sys.DisplayVersion} (Build {sys.BuildNumber})".Trim());
            if (!string.IsNullOrWhiteSpace(sys.InstallDate))
                sb.AppendLine($"  安装时间: {sys.InstallDate}");
            if (!string.IsNullOrWhiteSpace(sys.LastLoggedOnUser))
                sb.AppendLine($"  最后登录: {sys.LastLoggedOnUser}");
            sb.AppendLine();
        }
        return sb.ToString().TrimEnd();
    }

    private static (int ExitCode, string Output) RunNetsh(string arguments)
    {
        try
        {
            string sysDir = Environment.SystemDirectory;
            string netshPath = Path.Combine(sysDir, "netsh.exe");
            if (!File.Exists(netshPath))
            {
                netshPath = "netsh.exe";
            }

            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = netshPath,
                    Arguments = arguments,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                }
            };

            proc.Start();
            byte[] stdoutBytes = ReadAllBytes(proc.StandardOutput.BaseStream);
            byte[] stderrBytes = ReadAllBytes(proc.StandardError.BaseStream);
            proc.WaitForExit(10000);

            string stdout = DecodeOemBytes(stdoutBytes);
            string stderr = DecodeOemBytes(stderrBytes);
            return (proc.ExitCode, string.IsNullOrWhiteSpace(stdout) ? stderr : stdout);
        }
        catch (Exception ex)
        {
            return (-1, ex.Message);
        }
    }

    private static byte[] ReadAllBytes(Stream stream)
    {
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    private static unsafe string DecodeOemBytes(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return "";
        }

        uint cp = Win32.GetOEMCP();
        fixed (byte* pBytes = bytes)
        {
            int charCount = Win32.MultiByteToWideChar(cp, 0, pBytes, bytes.Length, null, 0);
            if (charCount > 0)
            {
                char[] chars = new char[charCount];
                fixed (char* pChars = chars)
                {
                    Win32.MultiByteToWideChar(cp, 0, pBytes, bytes.Length, pChars, charCount);
                }
                return new string(chars);
            }
        }

        return Encoding.UTF8.GetString(bytes);
    }
}
