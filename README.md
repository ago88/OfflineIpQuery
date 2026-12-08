# 离在线系统IP地址查询器 (OfflineIpQuery)

基于 **.NET 10 Native AOT** 与纯原生 **Win32 API (`SysListView32` / `LibraryImport`)** 实现的离在线系统 IPv4 地址查询与恢复工具，编译为单文件原生 x64 可执行程序，可在现代 64 位 WinPE（Win10 / Win11 内核）上零运行时依赖直接运行。

## 主要功能

- **当前系统网卡 IP 查询**：结合 `IPHLPAPI.DLL`（`GetAdaptersInfo` / `GetPerAdapterInfo`）实时状态与注册表对比显示。
- **离线系统网卡 IP 查询**：自动扫描 `C–Z` 盘中的离线系统注册表配置单元（`Windows\System32\Config\SYSTEM` 与 `SOFTWARE`），通过 `RegLoadKeyW` 临时挂载读取后自动卸载。
- **系统信息查看**：读取当前及离线系统的主机名、域名、系统版本、Build 号、安装时间及最后登录用户。
- **WiFi 密码查询**：调用 `netsh wlan show profiles` 与 `key=clear` 解析已保存的 WiFi 密码。
- **离线 IP 恢复**：支持将离线系统中记录的静态 IP / 掩码 / 网关 / DNS 或 DHCP 配置一键应用到当前系统对应网卡。
- **便捷复制**：支持选中或双击列表行复制完整配置到剪贴板。

## 编译与发布

环境要求：`.NET 10 SDK` + `Visual Studio 2022 Build Tools (MSVC C++ x64)`。

```powershell
dotnet publish -c Release -r win-x64 -p:DebugType=none
```

发布产物位于 `bin\Release\net10.0-windows\win-x64\publish\OfflineIPQuery.exe`（仅需拷贝该单个 `.exe` 文件即可在目标 Windows / WinPE 运行）。
