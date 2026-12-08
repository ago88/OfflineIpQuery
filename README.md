# 离在线系统IP地址查询器 (OfflineIpQuery)

支持 WinPE 及当前 Windows 系统的离线/在线网卡 IPv4 地址、网关、DNS、系统信息、WiFi 密码查询与离线 IP 一键恢复工具。

## 目录结构

- [OfflineIpQueryCsharp](OfflineIpQueryCsharp/)：基于 **.NET 10 Native AOT** + 原生 Win32 API (`LibraryImport` / `SysListView32`) 实现，单文件体积约 1.6 MB，无需安装 .NET 运行时。
- [OfflineIpQueryCpp](OfflineIpQueryCpp/)：基于 **C++20 + 原生 Win32 API** 实现，采用 MSVC `/MT` 静态链接运行时，无任何外部 DLL 依赖，支持 `x86`（约 272 KB）与 `x64`（约 352 KB），兼容老版本 WinPE。

## GitHub Actions 自动编译

仓库根目录配置了 [.github/workflows/build.yml](.github/workflows/build.yml)，推送代码或手动触发工作流后将在 `windows-latest` 上自动构建并输出以下产物（Artifacts）：
- `OfflineIPQuery-Cpp-x86.exe`
- `OfflineIPQuery-Cpp-x64.exe`
- `OfflineIPQuery-Csharp-x64.exe`
