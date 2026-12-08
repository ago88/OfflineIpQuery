using System.Runtime.InteropServices;
using System.Text;

namespace OfflineIpQuery;

/// <summary>
/// 纯原生 Win32 窗口实现：SysListView32 列表 + 功能按钮 + 可折叠详情文本框 + 状态栏。
/// </summary>
internal static unsafe class MainWindow
{
    private const int IdListView = 1001;
    private const int IdBtnRefresh = 1002;
    private const int IdBtnSysInfo = 1003;
    private const int IdBtnWifi = 1004;
    private const int IdBtnRestore = 1005;
    private const int IdBtnCopy = 1006;
    private const int IdBtnCollapse = 1007;
    private const int IdDetailEdit = 1008;

    private const uint WmQueryDone = Win32.WM_APP + 1;
    private const uint WmTaskTextDone = Win32.WM_APP + 2;

    private static nint _hwnd;
    private static nint _hListView;
    private static nint _hBtnRefresh;
    private static nint _hBtnSysInfo;
    private static nint _hBtnWifi;
    private static nint _hBtnRestore;
    private static nint _hBtnCopy;
    private static nint _hBtnCollapse;
    private static nint _hDetailEdit;
    private static nint _hFont;
    private static uint _dpi = 96;

    private static bool _detailVisible;
    private static string _statusText = "正在初始化查询...";
    private static readonly object _sync = new();

    private static List<AdapterRecord> _adapters = [];
    private static List<SystemSummaryInfo> _systems = [];
    private static string _pendingDiagNote = "";
    private static string _pendingDetailText = "";
    private static string _pendingStatusText = "";
    private static bool _pendingRefreshAfterTask;

    private static readonly (string Title, int Width)[] Columns =
    [
        ("序号", 46),
        ("位置", 118),
        ("连接名称", 115),
        ("网卡名称", 215),
        ("模式", 55),
        ("IP地址", 145),
        ("子网掩码", 112),
        ("默认网关", 112),
        ("首选DNS服务器", 115),
        ("备用DNS服务器", 115),
        ("物理地址", 130)
    ];

    public static int Run()
    {
        var icce = new Win32.INITCOMMONCONTROLSEX
        {
            dwSize = (uint)sizeof(Win32.INITCOMMONCONTROLSEX),
            dwICC = Win32.ICC_LISTVIEW_CLASSES
        };
        Win32.InitCommonControlsEx(&icce);

        nint hInstance = Win32.GetModuleHandleW(null);
        const string className = "OfflineIPQueryAotWnd";

        fixed (char* pClassName = className)
        {
            var wc = new Win32.WNDCLASSEXW
            {
                cbSize = (uint)sizeof(Win32.WNDCLASSEXW),
                style = 0,
                lpfnWndProc = &WndProc,
                cbClsExtra = 0,
                cbWndExtra = 0,
                hInstance = hInstance,
                hIcon = Win32.LoadIconW(0, Win32.IDI_APPLICATION),
                hCursor = Win32.LoadCursorW(0, Win32.IDC_ARROW),
                hbrBackground = Win32.GetSysColorBrush(Win32.COLOR_BTNFACE),
                lpszMenuName = null,
                lpszClassName = pClassName,
                hIconSm = Win32.LoadIconW(0, Win32.IDI_APPLICATION)
            };

            if (Win32.RegisterClassExW(&wc) == 0)
            {
                return 1;
            }
        }

        _hwnd = Win32.CreateWindowExW(
            0,
            className,
            "离在线系统IP地址查询器 V1.0 (Native AOT)",
            Win32.WS_OVERLAPPEDWINDOW,
            Win32.CW_USEDEFAULT, Win32.CW_USEDEFAULT, 1280, 620,
            0, 0, hInstance, 0);

        if (_hwnd == 0)
        {
            return 1;
        }

        Win32.ShowWindow(_hwnd, Win32.SW_SHOW);
        Win32.UpdateWindow(_hwnd);

        Win32.MSG msg;
        while (Win32.GetMessageW(&msg, 0, 0, 0) > 0)
        {
            Win32.TranslateMessage(&msg);
            Win32.DispatchMessageW(&msg);
        }

        return (int)msg.wParam;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static nint WndProc(nint hwnd, uint msg, nuint wParam, nint lParam)
    {
        switch (msg)
        {
            case Win32.WM_CREATE:
                OnCreate(hwnd);
                return 0;

            case Win32.WM_SIZE:
                LayoutControls(hwnd);
                return 0;

            case Win32.WM_GETMINMAXINFO:
                var mmi = (Win32.MINMAXINFO*)lParam;
                mmi->ptMinTrackSize.x = Scale(780);
                mmi->ptMinTrackSize.y = Scale(420);
                return 0;

            case Win32.WM_COMMAND:
                OnCommand(Win32.LOWORD((nint)wParam), Win32.HIWORD((nint)wParam));
                return 0;

            case Win32.WM_NOTIFY:
                OnNotify(lParam);
                return 0;

            case Win32.WM_PAINT:
                OnPaint(hwnd);
                return 0;

            case WmQueryDone:
                OnQueryDone();
                return 0;

            case WmTaskTextDone:
                OnTaskTextDone();
                return 0;

            case Win32.WM_DESTROY:
                if (_hFont != 0)
                {
                    Win32.DeleteObject(_hFont);
                    _hFont = 0;
                }
                Win32.PostQuitMessage(0);
                return 0;
        }

        return Win32.DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    private static void OnCreate(nint hwnd)
    {
        _hwnd = hwnd;
        _dpi = Win32.GetDpiForWindow(hwnd);
        if (_dpi == 0) _dpi = 96;

        // 按 DPI 缩放窗口初始大小
        Win32.SetWindowPos(hwnd, 0, 0, 0, Scale(1220), Scale(580), Win32.SWP_NOZORDER | 0x0002 /* SWP_NOMOVE */);

        _hFont = Win32.CreateFontW(
            -Scale(14), 0, 0, 0, Win32.FW_NORMAL, 0, 0, 0,
            Win32.DEFAULT_CHARSET, 0, 0, Win32.CLEARTYPE_QUALITY, 0,
            "Microsoft YaHei");

        nint hInst = Win32.GetModuleHandleW(null);

        _hListView = Win32.CreateWindowExW(
            Win32.WS_EX_CLIENTEDGE,
            "SysListView32",
            "",
            Win32.WS_CHILD | Win32.WS_VISIBLE | Win32.WS_TABSTOP |
            Win32.LVS_REPORT | Win32.LVS_SINGLESEL | Win32.LVS_SHOWSELALWAYS,
            0, 0, 0, 0, hwnd, IdListView, hInst, 0);

        Win32.SendMessageW(
            _hListView,
            Win32.LVM_SETEXTENDEDLISTVIEWSTYLE,
            0,
            (nint)(Win32.LVS_EX_FULLROWSELECT | Win32.LVS_EX_GRIDLINES | Win32.LVS_EX_DOUBLEBUFFER));

        _hBtnRefresh = CreateButton(hwnd, hInst, "刷新查询", IdBtnRefresh);
        _hBtnSysInfo = CreateButton(hwnd, hInst, "系统信息", IdBtnSysInfo);
        _hBtnWifi = CreateButton(hwnd, hInst, "WiFi密码", IdBtnWifi);
        _hBtnRestore = CreateButton(hwnd, hInst, "恢复IP", IdBtnRestore);
        _hBtnCopy = CreateButton(hwnd, hInst, "复制选中", IdBtnCopy);
        _hBtnCollapse = CreateButton(hwnd, hInst, "收起", IdBtnCollapse);

        _hDetailEdit = Win32.CreateWindowExW(
            Win32.WS_EX_CLIENTEDGE,
            "EDIT",
            "",
            Win32.WS_CHILD | Win32.WS_VSCROLL | Win32.ES_MULTILINE | Win32.ES_READONLY | Win32.ES_AUTOVSCROLL,
            0, 0, 0, 0, hwnd, IdDetailEdit, hInst, 0);

        ApplyFont(_hListView);
        ApplyFont(_hBtnRefresh);
        ApplyFont(_hBtnSysInfo);
        ApplyFont(_hBtnWifi);
        ApplyFont(_hBtnRestore);
        ApplyFont(_hBtnCopy);
        ApplyFont(_hBtnCollapse);
        ApplyFont(_hDetailEdit);

        InitColumns();
        Win32.ShowWindow(_hBtnCollapse, 0);
        Win32.ShowWindow(_hDetailEdit, 0);

        StartRefreshQueryAsync();
    }

    private static nint CreateButton(nint hwnd, nint hInst, string text, int id)
    {
        return Win32.CreateWindowExW(
            0,
            "BUTTON",
            text,
            Win32.WS_CHILD | Win32.WS_VISIBLE | Win32.WS_TABSTOP | Win32.BS_PUSHBUTTON,
            0, 0, 0, 0, hwnd, id, hInst, 0);
    }

    private static void ApplyFont(nint hCtrl)
    {
        if (hCtrl != 0 && _hFont != 0)
        {
            Win32.SendMessageW(hCtrl, Win32.WM_SETFONT, (nuint)_hFont, 1);
        }
    }

    private static void InitColumns()
    {
        for (int i = 0; i < Columns.Length; i++)
        {
            var (title, width) = Columns[i];
            fixed (char* pTitle = title)
            {
                var col = new Win32.LVCOLUMNW
                {
                    mask = Win32.LVCF_FMT | Win32.LVCF_WIDTH | Win32.LVCF_TEXT | Win32.LVCF_SUBITEM,
                    fmt = Win32.LVCFMT_LEFT,
                    cx = Scale(width),
                    pszText = pTitle,
                    iSubItem = i
                };
                Win32.SendMessageW(_hListView, Win32.LVM_INSERTCOLUMNW, (nuint)i, (nint)(&col));
            }
        }
    }

    private static void LayoutControls(nint hwnd)
    {
        Win32.RECT rc;
        Win32.GetClientRect(hwnd, &rc);
        int w = rc.Right - rc.Left;
        int h = rc.Bottom - rc.Top;

        int pad = Scale(10);
        int btnH = Scale(30);
        int btnW = Scale(90);
        int btnGap = Scale(8);
        int statusH = Scale(24);
        int detailH = _detailVisible ? Math.Max(Scale(140), h / 3) : 0;

        int topBarY = pad;
        int x = pad;
        nint[] buttons = [_hBtnRefresh, _hBtnSysInfo, _hBtnWifi, _hBtnRestore, _hBtnCopy];
        foreach (var btn in buttons)
        {
            Win32.MoveWindow(btn, x, topBarY, btnW, btnH, 1);
            x += btnW + btnGap;
        }

        if (_detailVisible)
        {
            Win32.MoveWindow(_hBtnCollapse, w - pad - btnW, topBarY, btnW, btnH, 1);
        }

        int listY = topBarY + btnH + pad;
        int bottomReserve = pad + statusH + (_detailVisible ? detailH + pad : 0);
        int listH = Math.Max(Scale(120), h - listY - bottomReserve);

        Win32.MoveWindow(_hListView, pad, listY, Math.Max(100, w - pad * 2), listH, 1);

        if (_detailVisible)
        {
            int editY = listY + listH + pad;
            Win32.MoveWindow(_hDetailEdit, pad, editY, Math.Max(100, w - pad * 2), detailH, 1);
        }

        Win32.InvalidateRect(hwnd, null, 1);
    }

    private static void OnPaint(nint hwnd)
    {
        Win32.PAINTSTRUCT ps;
        nint hdc = Win32.BeginPaint(hwnd, &ps);

        Win32.RECT rc;
        Win32.GetClientRect(hwnd, &rc);
        int pad = Scale(10);
        int statusH = Scale(24);

        var textRc = new Win32.RECT
        {
            Left = pad,
            Top = rc.Bottom - statusH - Scale(4),
            Right = rc.Right - pad,
            Bottom = rc.Bottom - Scale(4)
        };

        nint oldFont = _hFont != 0 ? Win32.SelectObject(hdc, _hFont) : 0;
        Win32.SetBkMode(hdc, (int)Win32.TRANSPARENT);
        Win32.SetTextColor(hdc, Win32.GetSysColor(Win32.COLOR_WINDOWTEXT));

        fixed (char* pText = _statusText)
        {
            Win32.DrawTextW(hdc, pText, _statusText.Length, &textRc, Win32.DT_LEFT | Win32.DT_VCENTER | Win32.DT_SINGLELINE | Win32.DT_END_ELLIPSIS);
        }

        if (oldFont != 0)
        {
            Win32.SelectObject(hdc, oldFont);
        }

        Win32.EndPaint(hwnd, &ps);
    }

    private static void OnCommand(int id, int notifyCode)
    {
        if (notifyCode != Win32.BN_CLICKED)
        {
            return;
        }

        switch (id)
        {
            case IdBtnRefresh:
                StartRefreshQueryAsync();
                break;

            case IdBtnSysInfo:
                ShowDetailPanel(NetworkToolsService.FormatSystemsSummary(_systems));
                break;

            case IdBtnWifi:
                StartWifiQueryAsync();
                break;

            case IdBtnRestore:
                ConfirmAndRestoreIp();
                break;

            case IdBtnCopy:
                CopySelectedRow();
                break;

            case IdBtnCollapse:
                HideDetailPanel();
                break;
        }
    }

    private static void OnNotify(nint lParam)
    {
        var nm = (Win32.NMHDR*)lParam;
        if (nm->hwndFrom == _hListView && nm->code == Win32.NM_DBLCLK)
        {
            CopySelectedRow();
        }
    }

    private static void StartRefreshQueryAsync()
    {
        SetBusyState(true, "正在查询在线与离线系统网卡配置...");
        ThreadPool.QueueUserWorkItem(_ =>
        {
            var (adapters, systems, diag) = RegistryQueryService.QueryAll();
            lock (_sync)
            {
                _adapters = adapters;
                _systems = systems;
                _pendingDiagNote = diag;
            }
            Win32.PostMessageW(_hwnd, WmQueryDone, 0, 0);
        });
    }

    private static void OnQueryDone()
    {
        List<AdapterRecord> snapshot;
        string diag;
        lock (_sync)
        {
            snapshot = [.. _adapters];
            diag = _pendingDiagNote;
        }

        PopulateListView(snapshot);
        SetBusyState(false, $"[共{snapshot.Count}条网卡记录]    支持PE系统的当前和离线系统IP地址找回工具 (Native AOT)");

        if (!string.IsNullOrWhiteSpace(diag))
        {
            ShowDetailPanel($"[诊断信息]\r\n{diag}");
        }
    }

    private static void StartWifiQueryAsync()
    {
        SetBusyState(true, "正在查询本机保存的 WiFi 密码...");
        ThreadPool.QueueUserWorkItem(_ =>
        {
            string result = NetworkToolsService.QueryWifiPasswords();
            lock (_sync)
            {
                _pendingDetailText = result.Replace("\r\n", "\n").Replace("\n", "\r\n");
                _pendingStatusText = $"[共{_adapters.Count}条网卡记录]    WiFi 查询完成";
                _pendingRefreshAfterTask = false;
            }
            Win32.PostMessageW(_hwnd, WmTaskTextDone, 0, 0);
        });
    }

    private static void ConfirmAndRestoreIp()
    {
        int ret = Win32.MessageBoxW(
            _hwnd,
            "将把查询到的离线 IP 配置应用到当前系统。\r\n确认继续？",
            "恢复IP确认",
            Win32.MB_YESNO | Win32.MB_ICONQUESTION);

        if (ret != Win32.IDYES)
        {
            return;
        }

        List<AdapterRecord> snapshot;
        lock (_sync)
        {
            snapshot = [.. _adapters];
        }

        SetBusyState(true, "正在恢复IP配置...");
        ThreadPool.QueueUserWorkItem(_ =>
        {
            string log = NetworkToolsService.RestoreOfflineIpToOnline(snapshot);
            lock (_sync)
            {
                _pendingDetailText = log.Replace("\r\n", "\n").Replace("\n", "\r\n");
                _pendingStatusText = "恢复IP配置操作已完成，正在刷新列表...";
                _pendingRefreshAfterTask = true;
            }
            Win32.PostMessageW(_hwnd, WmTaskTextDone, 0, 0);
        });
    }

    private static void OnTaskTextDone()
    {
        string text;
        string status;
        bool shouldRefresh;
        lock (_sync)
        {
            text = _pendingDetailText;
            status = _pendingStatusText;
            shouldRefresh = _pendingRefreshAfterTask;
        }

        SetBusyState(false, status);
        ShowDetailPanel(text);

        if (shouldRefresh)
        {
            StartRefreshQueryAsync();
        }
    }

    private static void PopulateListView(List<AdapterRecord> records)
    {
        Win32.SendMessageW(_hListView, Win32.LVM_DELETEALLITEMS, 0, 0);

        for (int row = 0; row < records.Count; row++)
        {
            var r = records[row];
            string idxStr = r.Index.ToString();
            fixed (char* pIdx = idxStr)
            {
                var item = new Win32.LVITEMW
                {
                    mask = Win32.LVIF_TEXT,
                    iItem = row,
                    iSubItem = 0,
                    pszText = pIdx
                };
                Win32.SendMessageW(_hListView, Win32.LVM_INSERTITEMW, 0, (nint)(&item));
            }

            SetSubItem(row, 1, r.Location);
            SetSubItem(row, 2, r.ConnectionName);
            SetSubItem(row, 3, r.AdapterName);
            SetSubItem(row, 4, r.Mode);
            SetSubItem(row, 5, r.IpAddress);
            SetSubItem(row, 6, r.SubnetMask);
            SetSubItem(row, 7, r.DefaultGateway);
            SetSubItem(row, 8, r.PrimaryDns);
            SetSubItem(row, 9, r.SecondaryDns);
            SetSubItem(row, 10, r.MacAddress);
        }
    }

    private static void SetSubItem(int row, int subItem, string text)
    {
        fixed (char* pText = text)
        {
            var item = new Win32.LVITEMW
            {
                mask = Win32.LVIF_TEXT,
                iItem = row,
                iSubItem = subItem,
                pszText = pText
            };
            Win32.SendMessageW(_hListView, Win32.LVM_SETITEMW, 0, (nint)(&item));
        }
    }

    private static void CopySelectedRow()
    {
        int sel = (int)Win32.SendMessageW(_hListView, Win32.LVM_GETNEXTITEM, unchecked((nuint)(-1)), (nint)Win32.LVNI_SELECTED);
        if (sel < 0 || sel >= _adapters.Count)
        {
            Win32.MessageBoxW(_hwnd, "请先在列表中选择一条网卡记录（也可直接双击行复制）。", "提示", Win32.MB_OK | Win32.MB_ICONINFORMATION);
            return;
        }

        var r = _adapters[sel];
        var sb = new StringBuilder();
        sb.AppendLine($"位置: {r.Location}");
        sb.AppendLine($"连接名称: {r.ConnectionName}");
        sb.AppendLine($"网卡名称: {r.AdapterName}");
        sb.AppendLine($"模式: {r.Mode}");
        sb.AppendLine($"IP地址: {r.IpAddress}");
        sb.AppendLine($"子网掩码: {r.SubnetMask}");
        sb.AppendLine($"默认网关: {r.DefaultGateway}");
        sb.AppendLine($"首选DNS: {r.PrimaryDns}");
        sb.AppendLine($"备用DNS: {r.SecondaryDns}");
        sb.Append($"物理地址: {r.MacAddress}");

        string text = sb.ToString();
        SetClipboardText(text);
        ShowDetailPanel(text);
        UpdateStatus($"已复制第 {r.Index} 条记录到剪贴板：{r.ConnectionName}");
    }

    private static void SetClipboardText(string text)
    {
        if (Win32.OpenClipboard(_hwnd) == 0)
        {
            return;
        }

        try
        {
            Win32.EmptyClipboard();
            int byteCount = (text.Length + 1) * 2;
            nint hMem = Win32.GlobalAlloc(Win32.GMEM_MOVEABLE, (nuint)byteCount);
            if (hMem == 0) return;

            nint pMem = Win32.GlobalLock(hMem);
            if (pMem != 0)
            {
                fixed (char* pSrc = text)
                {
                    Buffer.MemoryCopy(pSrc, (void*)pMem, byteCount, text.Length * 2);
                    ((char*)pMem)[text.Length] = '\0';
                }
                Win32.GlobalUnlock(hMem);
                Win32.SetClipboardData(Win32.CF_UNICODETEXT, hMem);
            }
        }
        finally
        {
            Win32.CloseClipboard();
        }
    }

    private static void ShowDetailPanel(string text)
    {
        _detailVisible = true;
        Win32.ShowWindow(_hDetailEdit, Win32.SW_SHOW);
        Win32.ShowWindow(_hBtnCollapse, Win32.SW_SHOW);
        Win32.SetWindowTextW(_hDetailEdit, text.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        LayoutControls(_hwnd);
    }

    private static void HideDetailPanel()
    {
        _detailVisible = false;
        Win32.ShowWindow(_hDetailEdit, 0);
        Win32.ShowWindow(_hBtnCollapse, 0);
        LayoutControls(_hwnd);
    }

    private static void SetBusyState(bool busy, string status)
    {
        int enable = busy ? 0 : 1;
        Win32.EnableWindow(_hBtnRefresh, enable);
        Win32.EnableWindow(_hBtnSysInfo, enable);
        Win32.EnableWindow(_hBtnWifi, enable);
        Win32.EnableWindow(_hBtnRestore, enable);
        UpdateStatus(status);
    }

    private static void UpdateStatus(string text)
    {
        _statusText = text;
        Win32.InvalidateRect(_hwnd, null, 1);
    }

    private static int Scale(int px) => (int)Math.Round(px * (_dpi / 96.0));
}
