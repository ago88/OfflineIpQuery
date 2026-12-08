# 离在线系统IP地址查询器 (C++ Win32 版)

使用原生 **C++20 + Win32 API (`SysListView32` / `IPHLPAPI` / `RegLoadKeyW`)** 编写的离线/在线系统 IPv4 地址查询与恢复工具，采用 MSVC `/MT` 静态链接运行时，无任何外部 DLL 依赖，可在 **32 位 / 64 位 Windows 及各类精简 WinPE（含 WinPE 3.0~11）** 下直接运行。

## 功能特性

- **当前系统网卡 IP 查询**：融合 `GetAdaptersInfo` / `GetPerAdapterInfo` 实时状态与注册表对比显示。
- **离线系统网卡 IP 查询**：扫描 `C–Z` 盘中的离线系统注册表配置单元（`SYSTEM` / `SOFTWARE`），通过 `RegLoadKeyW` 临时挂载读取后自动卸载（兼容 32 位进程读取 64 位注册表视图）。
- **系统信息查看**：主机名、域名、系统版本、Build 号、安装时间与最后登录用户。
- **WiFi 密码查询**：调用 `netsh wlan show profiles` 与 `key=clear`（32 位进程自动路由 `Sysnative\netsh.exe`）。
- **恢复 IP**：将离线网卡 IP/掩码/网关/DNS 或 DHCP 配置应用到当前系统对应网卡。
- **一键复制**：支持选中或双击列表行复制完整配置到剪贴板。

## GitHub Actions 自动编译

推送到 GitHub 后，根目录的 [build.yml](../.github/workflows/build.yml) 会在 `windows-latest` 上自动编译以下两个架构的静态链接单文件 `.exe` 并输出为 Build Artifacts：
- `OfflineIPQuery-x86.exe`（32 位，兼容 32 位 PE 与带 WOW64 的 64 位 PE）
- `OfflineIPQuery-x64.exe`（64 位，兼容纯 64 位 PE）

本地如已安装 CMake 与 MSVC（Visual Studio Build Tools），也可直接执行：

```powershell
cmake -S . -B build -A Win32
cmake --build build --config Release
```
