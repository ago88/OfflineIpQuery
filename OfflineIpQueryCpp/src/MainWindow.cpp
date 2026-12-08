#include "MainWindow.hpp"
#include "Models.hpp"
#include "NetworkToolsService.hpp"
#include "RegistryQueryService.hpp"

#include <commctrl.h>

#include <algorithm>
#include <cmath>
#include <cstring>
#include <mutex>
#include <sstream>
#include <string>
#include <thread>
#include <vector>

namespace
{
    constexpr int kIdListView = 1001;
    constexpr int kIdBtnRefresh = 1002;
    constexpr int kIdBtnSysInfo = 1003;
    constexpr int kIdBtnWifi = 1004;
    constexpr int kIdBtnRestore = 1005;
    constexpr int kIdBtnCopy = 1006;
    constexpr int kIdBtnCollapse = 1007;
    constexpr int kIdDetailEdit = 1008;

    constexpr UINT kWmQueryDone = WM_APP + 1;
    constexpr UINT kWmTaskTextDone = WM_APP + 2;

    HWND g_hwnd = nullptr;
    HWND g_hListView = nullptr;
    HWND g_hBtnRefresh = nullptr;
    HWND g_hBtnSysInfo = nullptr;
    HWND g_hBtnWifi = nullptr;
    HWND g_hBtnRestore = nullptr;
    HWND g_hBtnCopy = nullptr;
    HWND g_hBtnCollapse = nullptr;
    HWND g_hDetailEdit = nullptr;
    HFONT g_hFont = nullptr;
    UINT g_dpi = 96;

    bool g_detailVisible = false;
    std::wstring g_statusText = L"正在初始化查询...";

    std::mutex g_sync;
    std::vector<AdapterRecord> g_adapters;
    std::vector<SystemSummaryInfo> g_systems;
    std::wstring g_pendingDiagNote;
    std::wstring g_pendingDetailText;
    std::wstring g_pendingStatusText;
    bool g_pendingRefreshAfterTask = false;

    struct ColumnDef
    {
        const wchar_t* title;
        int width;
    };

    constexpr ColumnDef kColumns[] = {
        {L"序号", 46},
        {L"位置", 118},
        {L"连接名称", 115},
        {L"网卡名称", 215},
        {L"模式", 55},
        {L"IP地址", 145},
        {L"子网掩码", 112},
        {L"默认网关", 112},
        {L"首选DNS服务器", 115},
        {L"备用DNS服务器", 115},
        {L"物理地址", 130},
    };

    int Scale(int px)
    {
        return static_cast<int>(std::lround(px * (static_cast<double>(g_dpi) / 96.0)));
    }

    UINT QueryWindowDpi(HWND hwnd)
    {
        using GetDpiForWindowFn = UINT(WINAPI*)(HWND);
        if (HMODULE hUser32 = GetModuleHandleW(L"user32.dll"))
        {
            if (auto fn = reinterpret_cast<GetDpiForWindowFn>(GetProcAddress(hUser32, "GetDpiForWindow")))
            {
                const UINT dpi = fn(hwnd);
                if (dpi > 0) return dpi;
            }
        }
        HDC hdc = GetDC(hwnd);
        int dpi = hdc ? GetDeviceCaps(hdc, LOGPIXELSX) : 96;
        if (hdc) ReleaseDC(hwnd, hdc);
        return dpi > 0 ? static_cast<UINT>(dpi) : 96;
    }

    void ApplyFont(HWND hCtrl)
    {
        if (hCtrl && g_hFont)
        {
            SendMessageW(hCtrl, WM_SETFONT, reinterpret_cast<WPARAM>(g_hFont), TRUE);
        }
    }

    HWND CreateButton(HWND parent, HINSTANCE hInst, const wchar_t* text, int id)
    {
        return CreateWindowExW(
            0,
            L"BUTTON",
            text,
            WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_PUSHBUTTON,
            0, 0, 0, 0,
            parent,
            reinterpret_cast<HMENU>(static_cast<INT_PTR>(id)),
            hInst,
            nullptr);
    }

    void UpdateStatus(const std::wstring& text)
    {
        g_statusText = text;
        InvalidateRect(g_hwnd, nullptr, TRUE);
    }

    void SetBusyState(bool busy, const std::wstring& status)
    {
        const BOOL enable = busy ? FALSE : TRUE;
        EnableWindow(g_hBtnRefresh, enable);
        EnableWindow(g_hBtnSysInfo, enable);
        EnableWindow(g_hBtnWifi, enable);
        EnableWindow(g_hBtnRestore, enable);
        UpdateStatus(status);
    }

    void LayoutControls(HWND hwnd)
    {
        RECT rc{};
        GetClientRect(hwnd, &rc);
        const int w = rc.right - rc.left;
        const int h = rc.bottom - rc.top;

        const int pad = Scale(10);
        const int btnH = Scale(30);
        const int btnW = Scale(90);
        const int btnGap = Scale(8);
        const int statusH = Scale(24);
        const int detailH = g_detailVisible ? std::max(Scale(140), h / 3) : 0;

        const int topBarY = pad;
        int x = pad;
        HWND buttons[] = {g_hBtnRefresh, g_hBtnSysInfo, g_hBtnWifi, g_hBtnRestore, g_hBtnCopy};
        for (HWND btn : buttons)
        {
            MoveWindow(btn, x, topBarY, btnW, btnH, TRUE);
            x += btnW + btnGap;
        }

        if (g_detailVisible)
        {
            MoveWindow(g_hBtnCollapse, w - pad - btnW, topBarY, btnW, btnH, TRUE);
        }

        const int listY = topBarY + btnH + pad;
        const int bottomReserve = pad + statusH + (g_detailVisible ? detailH + pad : 0);
        const int listH = std::max(Scale(120), h - listY - bottomReserve);

        MoveWindow(g_hListView, pad, listY, std::max(100, w - pad * 2), listH, TRUE);

        if (g_detailVisible)
        {
            const int editY = listY + listH + pad;
            MoveWindow(g_hDetailEdit, pad, editY, std::max(100, w - pad * 2), detailH, TRUE);
        }

        InvalidateRect(hwnd, nullptr, TRUE);
    }

    void ShowDetailPanel(const std::wstring& text)
    {
        g_detailVisible = true;
        ShowWindow(g_hDetailEdit, SW_SHOW);
        ShowWindow(g_hBtnCollapse, SW_SHOW);
        SetWindowTextW(g_hDetailEdit, text.c_str());
        LayoutControls(g_hwnd);
    }

    void HideDetailPanel()
    {
        g_detailVisible = false;
        ShowWindow(g_hDetailEdit, SW_HIDE);
        ShowWindow(g_hBtnCollapse, SW_HIDE);
        LayoutControls(g_hwnd);
    }

    void InitColumns()
    {
        for (int i = 0; i < static_cast<int>(std::size(kColumns)); ++i)
        {
            std::wstring title = kColumns[i].title;
            LVCOLUMNW col{};
            col.mask = LVCF_FMT | LVCF_WIDTH | LVCF_TEXT | LVCF_SUBITEM;
            col.fmt = LVCFMT_LEFT;
            col.cx = Scale(kColumns[i].width);
            col.pszText = title.data();
            col.iSubItem = i;
            SendMessageW(g_hListView, LVM_INSERTCOLUMNW, static_cast<WPARAM>(i), reinterpret_cast<LPARAM>(&col));
        }
    }

    void SetSubItem(int row, int subItem, const std::wstring& text)
    {
        std::wstring copy = text;
        LVITEMW item{};
        item.mask = LVIF_TEXT;
        item.iItem = row;
        item.iSubItem = subItem;
        item.pszText = copy.data();
        SendMessageW(g_hListView, LVM_SETITEMW, 0, reinterpret_cast<LPARAM>(&item));
    }

    void PopulateListView(const std::vector<AdapterRecord>& records)
    {
        SendMessageW(g_hListView, LVM_DELETEALLITEMS, 0, 0);

        for (int row = 0; row < static_cast<int>(records.size()); ++row)
        {
            const auto& r = records[static_cast<size_t>(row)];
            std::wstring idxStr = std::to_wstring(r.index);

            LVITEMW item{};
            item.mask = LVIF_TEXT;
            item.iItem = row;
            item.iSubItem = 0;
            item.pszText = idxStr.data();
            SendMessageW(g_hListView, LVM_INSERTITEMW, 0, reinterpret_cast<LPARAM>(&item));

            SetSubItem(row, 1, r.location);
            SetSubItem(row, 2, r.connectionName);
            SetSubItem(row, 3, r.adapterName);
            SetSubItem(row, 4, r.mode);
            SetSubItem(row, 5, r.ipAddress);
            SetSubItem(row, 6, r.subnetMask);
            SetSubItem(row, 7, r.defaultGateway);
            SetSubItem(row, 8, r.primaryDns);
            SetSubItem(row, 9, r.secondaryDns);
            SetSubItem(row, 10, r.macAddress);
        }
    }

    void SetClipboardText(const std::wstring& text)
    {
        if (!OpenClipboard(g_hwnd))
        {
            return;
        }
        EmptyClipboard();
        const size_t bytes = (text.size() + 1) * sizeof(wchar_t);
        HGLOBAL hMem = GlobalAlloc(GMEM_MOVEABLE, bytes);
        if (hMem)
        {
            if (void* pMem = GlobalLock(hMem))
            {
                std::memcpy(pMem, text.c_str(), bytes);
                GlobalUnlock(hMem);
                SetClipboardData(CF_UNICODETEXT, hMem);
            }
            else
            {
                GlobalFree(hMem);
            }
        }
        CloseClipboard();
    }

    void CopySelectedRow()
    {
        const int sel = static_cast<int>(SendMessageW(g_hListView, LVM_GETNEXTITEM, static_cast<WPARAM>(-1), LVNI_SELECTED));
        AdapterRecord rec;
        {
            std::lock_guard lock(g_sync);
            if (sel < 0 || sel >= static_cast<int>(g_adapters.size()))
            {
                MessageBoxW(g_hwnd, L"请先在列表中选择一条网卡记录（也可直接双击行复制）。", L"提示", MB_OK | MB_ICONINFORMATION);
                return;
            }
            rec = g_adapters[static_cast<size_t>(sel)];
        }

        std::wstringstream sb;
        sb << L"位置: " << rec.location << L"\r\n"
           << L"连接名称: " << rec.connectionName << L"\r\n"
           << L"网卡名称: " << rec.adapterName << L"\r\n"
           << L"模式: " << rec.mode << L"\r\n"
           << L"IP地址: " << rec.ipAddress << L"\r\n"
           << L"子网掩码: " << rec.subnetMask << L"\r\n"
           << L"默认网关: " << rec.defaultGateway << L"\r\n"
           << L"首选DNS: " << rec.primaryDns << L"\r\n"
           << L"备用DNS: " << rec.secondaryDns << L"\r\n"
           << L"物理地址: " << rec.macAddress;

        const std::wstring text = sb.str();
        SetClipboardText(text);
        ShowDetailPanel(text);
        UpdateStatus(L"已复制第 " + std::to_wstring(rec.index) + L" 条记录到剪贴板：" + rec.connectionName);
    }

    void StartRefreshQueryAsync()
    {
        SetBusyState(true, L"正在查询在线与离线系统网卡配置...");
        HWND target = g_hwnd;
        std::thread([target]() {
            auto res = RegistryQueryService::QueryAll();
            {
                std::lock_guard lock(g_sync);
                g_adapters = std::move(res.adapters);
                g_systems = std::move(res.systems);
                g_pendingDiagNote = std::move(res.diagnosticNote);
            }
            if (IsWindow(target))
            {
                PostMessageW(target, kWmQueryDone, 0, 0);
            }
        }).detach();
    }

    void OnQueryDone()
    {
        std::vector<AdapterRecord> snapshot;
        std::wstring diag;
        {
            std::lock_guard lock(g_sync);
            snapshot = g_adapters;
            diag = g_pendingDiagNote;
        }

        PopulateListView(snapshot);
        SetBusyState(false, L"[共" + std::to_wstring(snapshot.size()) + L"条网卡记录]    支持PE系统的当前和离线系统IP地址找回工具 (C++ Win32)");

        if (!diag.empty())
        {
            ShowDetailPanel(L"[诊断信息]\r\n" + diag);
        }
    }

    void StartWifiQueryAsync()
    {
        SetBusyState(true, L"正在查询本机保存的 WiFi 密码...");
        HWND target = g_hwnd;
        std::thread([target]() {
            std::wstring result = NetworkToolsService::QueryWifiPasswords();
            {
                std::lock_guard lock(g_sync);
                g_pendingDetailText = std::move(result);
                g_pendingStatusText = L"[共" + std::to_wstring(g_adapters.size()) + L"条网卡记录]    WiFi 查询完成";
                g_pendingRefreshAfterTask = false;
            }
            if (IsWindow(target))
            {
                PostMessageW(target, kWmTaskTextDone, 0, 0);
            }
        }).detach();
    }

    void ConfirmAndRestoreIp()
    {
        const int ret = MessageBoxW(
            g_hwnd,
            L"将把查询到的离线 IP 配置应用到当前系统。\r\n确认继续？",
            L"恢复IP确认",
            MB_YESNO | MB_ICONQUESTION);

        if (ret != IDYES)
        {
            return;
        }

        std::vector<AdapterRecord> snapshot;
        {
            std::lock_guard lock(g_sync);
            snapshot = g_adapters;
        }

        SetBusyState(true, L"正在恢复IP配置...");
        HWND target = g_hwnd;
        std::thread([target, snapshot = std::move(snapshot)]() {
            std::wstring log = NetworkToolsService::RestoreOfflineIpToOnline(snapshot);
            {
                std::lock_guard lock(g_sync);
                g_pendingDetailText = std::move(log);
                g_pendingStatusText = L"恢复IP配置操作已完成，正在刷新列表...";
                g_pendingRefreshAfterTask = true;
            }
            if (IsWindow(target))
            {
                PostMessageW(target, kWmTaskTextDone, 0, 0);
            }
        }).detach();
    }

    void OnTaskTextDone()
    {
        std::wstring text;
        std::wstring status;
        bool shouldRefresh = false;
        {
            std::lock_guard lock(g_sync);
            text = g_pendingDetailText;
            status = g_pendingStatusText;
            shouldRefresh = g_pendingRefreshAfterTask;
        }

        SetBusyState(false, status);
        ShowDetailPanel(text);

        if (shouldRefresh)
        {
            StartRefreshQueryAsync();
        }
    }

    void OnCreate(HWND hwnd)
    {
        g_hwnd = hwnd;
        g_dpi = QueryWindowDpi(hwnd);

        SetWindowPos(hwnd, nullptr, 0, 0, Scale(1220), Scale(580), SWP_NOZORDER | SWP_NOMOVE);

        g_hFont = CreateFontW(
            -Scale(14), 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE,
            DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH | FF_DONTCARE,
            L"Microsoft YaHei");

        HINSTANCE hInst = GetModuleHandleW(nullptr);

        g_hListView = CreateWindowExW(
            WS_EX_CLIENTEDGE,
            WC_LISTVIEWW,
            L"",
            WS_CHILD | WS_VISIBLE | WS_TABSTOP | LVS_REPORT | LVS_SINGLESEL | LVS_SHOWSELALWAYS,
            0, 0, 0, 0,
            hwnd,
            reinterpret_cast<HMENU>(static_cast<INT_PTR>(kIdListView)),
            hInst,
            nullptr);

        SendMessageW(
            g_hListView,
            LVM_SETEXTENDEDLISTVIEWSTYLE,
            0,
            LVS_EX_FULLROWSELECT | LVS_EX_GRIDLINES | LVS_EX_DOUBLEBUFFER);

        g_hBtnRefresh = CreateButton(hwnd, hInst, L"刷新查询", kIdBtnRefresh);
        g_hBtnSysInfo = CreateButton(hwnd, hInst, L"系统信息", kIdBtnSysInfo);
        g_hBtnWifi = CreateButton(hwnd, hInst, L"WiFi密码", kIdBtnWifi);
        g_hBtnRestore = CreateButton(hwnd, hInst, L"恢复IP", kIdBtnRestore);
        g_hBtnCopy = CreateButton(hwnd, hInst, L"复制选中", kIdBtnCopy);
        g_hBtnCollapse = CreateButton(hwnd, hInst, L"收起", kIdBtnCollapse);

        g_hDetailEdit = CreateWindowExW(
            WS_EX_CLIENTEDGE,
            L"EDIT",
            L"",
            WS_CHILD | WS_VSCROLL | ES_MULTILINE | ES_READONLY | ES_AUTOVSCROLL,
            0, 0, 0, 0,
            hwnd,
            reinterpret_cast<HMENU>(static_cast<INT_PTR>(kIdDetailEdit)),
            hInst,
            nullptr);

        ApplyFont(g_hListView);
        ApplyFont(g_hBtnRefresh);
        ApplyFont(g_hBtnSysInfo);
        ApplyFont(g_hBtnWifi);
        ApplyFont(g_hBtnRestore);
        ApplyFont(g_hBtnCopy);
        ApplyFont(g_hBtnCollapse);
        ApplyFont(g_hDetailEdit);

        InitColumns();
        ShowWindow(g_hBtnCollapse, SW_HIDE);
        ShowWindow(g_hDetailEdit, SW_HIDE);

        StartRefreshQueryAsync();
    }

    void OnPaint(HWND hwnd)
    {
        PAINTSTRUCT ps{};
        HDC hdc = BeginPaint(hwnd, &ps);

        RECT rc{};
        GetClientRect(hwnd, &rc);
        const int pad = Scale(10);
        const int statusH = Scale(24);

        RECT textRc{
            pad,
            rc.bottom - statusH - Scale(4),
            rc.right - pad,
            rc.bottom - Scale(4),
        };

        HGDIOBJ oldFont = g_hFont ? SelectObject(hdc, g_hFont) : nullptr;
        SetBkMode(hdc, TRANSPARENT);
        SetTextColor(hdc, GetSysColor(COLOR_WINDOWTEXT));
        DrawTextW(hdc, g_statusText.c_str(), static_cast<int>(g_statusText.size()), &textRc,
                  DT_LEFT | DT_VCENTER | DT_SINGLELINE | DT_END_ELLIPSIS);
        if (oldFont) SelectObject(hdc, oldFont);

        EndPaint(hwnd, &ps);
    }

    void OnCommand(int id, int notifyCode)
    {
        if (notifyCode != BN_CLICKED) return;

        switch (id)
        {
            case kIdBtnRefresh:
                StartRefreshQueryAsync();
                break;
            case kIdBtnSysInfo:
            {
                std::vector<SystemSummaryInfo> sysCopy;
                {
                    std::lock_guard lock(g_sync);
                    sysCopy = g_systems;
                }
                ShowDetailPanel(NetworkToolsService::FormatSystemsSummary(sysCopy));
                break;
            }
            case kIdBtnWifi:
                StartWifiQueryAsync();
                break;
            case kIdBtnRestore:
                ConfirmAndRestoreIp();
                break;
            case kIdBtnCopy:
                CopySelectedRow();
                break;
            case kIdBtnCollapse:
                HideDetailPanel();
                break;
            default:
                break;
        }
    }

    LRESULT CALLBACK WndProc(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam)
    {
        switch (msg)
        {
            case WM_CREATE:
                OnCreate(hwnd);
                return 0;

            case WM_SIZE:
                LayoutControls(hwnd);
                return 0;

            case WM_GETMINMAXINFO:
            {
                auto* mmi = reinterpret_cast<MINMAXINFO*>(lParam);
                mmi->ptMinTrackSize.x = Scale(780);
                mmi->ptMinTrackSize.y = Scale(420);
                return 0;
            }

            case WM_COMMAND:
                OnCommand(LOWORD(wParam), HIWORD(wParam));
                return 0;

            case WM_NOTIFY:
            {
                const auto* nm = reinterpret_cast<const NMHDR*>(lParam);
                if (nm && nm->hwndFrom == g_hListView && nm->code == NM_DBLCLK)
                {
                    CopySelectedRow();
                }
                return 0;
            }

            case WM_PAINT:
                OnPaint(hwnd);
                return 0;

            case kWmQueryDone:
                OnQueryDone();
                return 0;

            case kWmTaskTextDone:
                OnTaskTextDone();
                return 0;

            case WM_DESTROY:
                if (g_hFont)
                {
                    DeleteObject(g_hFont);
                    g_hFont = nullptr;
                }
                PostQuitMessage(0);
                return 0;

            default:
                return DefWindowProcW(hwnd, msg, wParam, lParam);
        }
    }
}

namespace MainWindow
{
    int Run(HINSTANCE hInstance, int nCmdShow)
    {
        INITCOMMONCONTROLSEX icce{};
        icce.dwSize = sizeof(icce);
        icce.dwICC = ICC_LISTVIEW_CLASSES;
        InitCommonControlsEx(&icce);

        constexpr const wchar_t* kClassName = L"OfflineIPQueryCppWnd";

        WNDCLASSEXW wc{};
        wc.cbSize = sizeof(wc);
        wc.lpfnWndProc = WndProc;
        wc.hInstance = hInstance;
        wc.hIcon = LoadIconW(nullptr, IDI_APPLICATION);
        wc.hCursor = LoadCursorW(nullptr, IDC_ARROW);
        wc.hbrBackground = GetSysColorBrush(COLOR_BTNFACE);
        wc.lpszClassName = kClassName;
        wc.hIconSm = LoadIconW(nullptr, IDI_APPLICATION);

        if (!RegisterClassExW(&wc))
        {
            return 1;
        }

        g_hwnd = CreateWindowExW(
            0,
            kClassName,
            L"离在线系统IP地址查询器 V1.0 (C++ Win32)",
            WS_OVERLAPPEDWINDOW,
            CW_USEDEFAULT, CW_USEDEFAULT, 1220, 580,
            nullptr, nullptr, hInstance, nullptr);

        if (!g_hwnd)
        {
            return 1;
        }

        ShowWindow(g_hwnd, nCmdShow);
        UpdateWindow(g_hwnd);

        MSG msg{};
        while (GetMessageW(&msg, nullptr, 0, 0) > 0)
        {
            TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }

        return static_cast<int>(msg.wParam);
    }
}
