namespace OfflineIpQuery;

/// <summary>
/// 表示查询到的单个网络适配器 IPv4 配置记录（在线或离线系统）。
/// </summary>
internal sealed class AdapterRecord
{
    public int Index { get; set; }
    public string Location { get; set; } = "";
    public string ConnectionName { get; set; } = "";
    public string AdapterName { get; set; } = "";
    public string Mode { get; set; } = "";
    public string IpAddress { get; set; } = "";
    public string SubnetMask { get; set; } = "";
    public string DefaultGateway { get; set; } = "";
    public string PrimaryDns { get; set; } = "";
    public string SecondaryDns { get; set; } = "";
    public string MacAddress { get; set; } = "";
    public string ServiceGuid { get; set; } = "";
    public bool IsOnline { get; set; }
    public char? OfflineDrive { get; set; }
    public bool IsDhcp { get; set; }

    /// <summary>
    /// 原始纯 IP/掩码/网关/DNS（不含“[实际]/[注册表]”注解，便于恢复 IP）。
    /// </summary>
    public List<string> RawIpList { get; set; } = [];
    public List<string> RawMaskList { get; set; } = [];
    public List<string> RawGatewayList { get; set; } = [];
    public string RawPrimaryDns { get; set; } = "";
    public string RawSecondaryDns { get; set; } = "";
}

/// <summary>
/// 表示在线或离线系统的基础信息。
/// </summary>
internal sealed class SystemSummaryInfo
{
    public string Location { get; set; } = "";
    public string HostName { get; set; } = "";
    public string Domain { get; set; } = "";
    public string ProductName { get; set; } = "";
    public string DisplayVersion { get; set; } = "";
    public string BuildNumber { get; set; } = "";
    public string InstallDate { get; set; } = "";
    public string LastLoggedOnUser { get; set; } = "";
}

/// <summary>
/// 表示查询到的 WiFi 配置及密码。
/// </summary>
internal sealed class WifiProfileInfo
{
    public string Ssid { get; set; } = "";
    public string Password { get; set; } = "";
}
