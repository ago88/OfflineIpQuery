using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace OfflineIpQuery;

/// <summary>
/// 原生 Win32 API P/Invoke 声明与结构体定义（全源生成，完全兼容 Native AOT）。
/// </summary>
internal static unsafe partial class Win32
{
    // ── 注册表预定义句柄 ──
    public static readonly nint HKEY_LOCAL_MACHINE = unchecked((nint)0x80000002);

    // ── 注册表访问权限 & 返回值 ──
    public const uint KEY_READ = 0x20019;
    public const int ERROR_SUCCESS = 0;
    public const int ERROR_NO_MORE_ITEMS = 259;
    public const int ERROR_BUFFER_OVERFLOW = 111;

    public const uint REG_SZ = 1;
    public const uint REG_EXPAND_SZ = 2;
    public const uint REG_DWORD = 4;
    public const uint REG_MULTI_SZ = 7;

    // ── 权限特权 ──
    public const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
    public const uint TOKEN_QUERY = 0x0008;
    public const uint SE_PRIVILEGE_ENABLED = 0x00000002;

    // ── 窗口样式 & 消息 ──
    public const uint WS_OVERLAPPED = 0x00000000;
    public const uint WS_CAPTION = 0x00C00000;
    public const uint WS_SYSMENU = 0x00080000;
    public const uint WS_THICKFRAME = 0x00040000;
    public const uint WS_MINIMIZEBOX = 0x00020000;
    public const uint WS_MAXIMIZEBOX = 0x00010000;
    public const uint WS_OVERLAPPEDWINDOW = WS_OVERLAPPED | WS_CAPTION | WS_SYSMENU | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX;

    public const uint WS_CHILD = 0x40000000;
    public const uint WS_VISIBLE = 0x10000000;
    public const uint WS_TABSTOP = 0x00010000;
    public const uint WS_BORDER = 0x00800000;
    public const uint WS_VSCROLL = 0x00200000;
    public const uint WS_HSCROLL = 0x00100000;
    public const uint WS_EX_CLIENTEDGE = 0x00000200;

    public const uint BS_PUSHBUTTON = 0x00000000;
    public const uint ES_MULTILINE = 0x0004;
    public const uint ES_READONLY = 0x0800;
    public const uint ES_AUTOVSCROLL = 0x0040;

    public const uint LVS_REPORT = 0x0001;
    public const uint LVS_SINGLESEL = 0x0004;
    public const uint LVS_SHOWSELALWAYS = 0x0008;

    public const uint LVS_EX_FULLROWSELECT = 0x00000020;
    public const uint LVS_EX_GRIDLINES = 0x00000001;
    public const uint LVS_EX_DOUBLEBUFFER = 0x00010000;

    public const uint LVM_FIRST = 0x1000;
    public const uint LVM_DELETEALLITEMS = LVM_FIRST + 9;
    public const uint LVM_GETNEXTITEM = LVM_FIRST + 12;
    public const uint LVM_SETEXTENDEDLISTVIEWSTYLE = LVM_FIRST + 54;
    public const uint LVM_INSERTITEMW = LVM_FIRST + 77;
    public const uint LVM_SETITEMW = LVM_FIRST + 76;
    public const uint LVM_INSERTCOLUMNW = LVM_FIRST + 97;
    public const uint LVM_SETCOLUMNWIDTH = LVM_FIRST + 30;
    public const uint LVNI_SELECTED = 0x0002;
    public const int LVSCW_AUTOSIZE_USEHEADER = -2;

    public const uint LVCF_FMT = 0x0001;
    public const uint LVCF_WIDTH = 0x0002;
    public const uint LVCF_TEXT = 0x0004;
    public const uint LVCF_SUBITEM = 0x0008;
    public const int LVCFMT_LEFT = 0x0000;

    public const uint LVIF_TEXT = 0x0001;

    public const uint WM_CREATE = 0x0001;
    public const uint WM_DESTROY = 0x0002;
    public const uint WM_SIZE = 0x0005;
    public const uint WM_SETFONT = 0x0030;
    public const uint WM_NOTIFY = 0x004E;
    public const uint WM_COMMAND = 0x0111;
    public const uint WM_GETMINMAXINFO = 0x0024;
    public const uint WM_PAINT = 0x000F;
    public const uint WM_CTLCOLORSTATIC = 0x0138;
    public const uint WM_APP = 0x8000;

    public const int NM_DBLCLK = -3;
    public const int BN_CLICKED = 0;

    public const int SW_SHOW = 5;
    public const int CW_USEDEFAULT = unchecked((int)0x80000000);
    public const uint SWP_NOZORDER = 0x0004;

    public const int COLOR_BTNFACE = 15;
    public const int COLOR_WINDOW = 5;
    public const int COLOR_WINDOWTEXT = 8;

    public const uint MB_OK = 0x00000000;
    public const uint MB_YESNO = 0x00000004;
    public const uint MB_ICONINFORMATION = 0x00000040;
    public const uint MB_ICONWARNING = 0x00000030;
    public const uint MB_ICONERROR = 0x00000010;
    public const uint MB_ICONQUESTION = 0x00000020;
    public const int IDYES = 6;

    public const uint CF_UNICODETEXT = 13;
    public const uint GMEM_MOVEABLE = 0x0002;

    public const uint ICC_LISTVIEW_CLASSES = 0x00000001;
    public const int LOGPIXELSX = 88;
    public const int LOGPIXELSY = 90;
    public const int FW_NORMAL = 400;
    public const int FW_BOLD = 700;
    public const uint DEFAULT_CHARSET = 1;
    public const uint CLEARTYPE_QUALITY = 5;
    public const uint TRANSPARENT = 1;

    public const uint DT_LEFT = 0x00000000;
    public const uint DT_VCENTER = 0x00000004;
    public const uint DT_SINGLELINE = 0x00000020;
    public const uint DT_END_ELLIPSIS = 0x00008000;

    public const uint IDC_ARROW = 32512;
    public const uint IDI_APPLICATION = 32512;

    // ── 结构体 ──

    [StructLayout(LayoutKind.Sequential)]
    public struct WNDCLASSEXW
    {
        public uint cbSize;
        public uint style;
        public delegate* unmanaged[Stdcall]<nint, uint, nuint, nint, nint> lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public nint hInstance;
        public nint hIcon;
        public nint hCursor;
        public nint hbrBackground;
        public char* lpszMenuName;
        public char* lpszClassName;
        public nint hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSG
    {
        public nint hwnd;
        public uint message;
        public nuint wParam;
        public nint lParam;
        public uint time;
        public POINT pt;
        public uint lPrivate;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int x;
        public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PAINTSTRUCT
    {
        public nint hdc;
        public int fErase;
        public RECT rcPaint;
        public int fRestore;
        public int fIncUpdate;
        public fixed byte rgbReserved[32];
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct INITCOMMONCONTROLSEX
    {
        public uint dwSize;
        public uint dwICC;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct LVCOLUMNW
    {
        public uint mask;
        public int fmt;
        public int cx;
        public char* pszText;
        public int cchTextMax;
        public int iSubItem;
        public int iImage;
        public int iOrder;
        public int cxMin;
        public int cxDefault;
        public int cxIdeal;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct LVITEMW
    {
        public uint mask;
        public int iItem;
        public int iSubItem;
        public uint state;
        public uint stateMask;
        public char* pszText;
        public int cchTextMax;
        public int iImage;
        public nint lParam;
        public int iIndent;
        public int iGroupId;
        public uint cColumns;
        public nint puColumns;
        public nint piColFmt;
        public int iGroup;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NMHDR
    {
        public nint hwndFrom;
        public nuint idFrom;
        public int code;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NMITEMACTIVATE
    {
        public NMHDR hdr;
        public int iItem;
        public int iSubItem;
        public uint uNewState;
        public uint uOldState;
        public uint uChanged;
        public POINT ptAction;
        public nint lParam;
        public uint uKeyFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct LUID
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct LUID_AND_ATTRIBUTES
    {
        public LUID Luid;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TOKEN_PRIVILEGES
    {
        public uint PrivilegeCount;
        public LUID_AND_ATTRIBUTES Privileges;
    }

    // ── IPHLPAPI 结构体（x64 对齐） ──

    [StructLayout(LayoutKind.Sequential)]
    public struct IP_ADDR_STRING
    {
        public IP_ADDR_STRING* Next;
        public fixed byte IpAddress[16];
        public fixed byte IpMask[16];
        public uint Context;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct IP_ADAPTER_INFO
    {
        public IP_ADAPTER_INFO* Next;
        public uint ComboIndex;
        public fixed byte AdapterName[260];
        public fixed byte Description[132];
        public uint AddressLength;
        public fixed byte Address[8];
        public uint Index;
        public uint Type;
        public uint DhcpEnabled;
        public IP_ADDR_STRING* CurrentIpAddress;
        public IP_ADDR_STRING IpAddressList;
        public IP_ADDR_STRING GatewayList;
        public IP_ADDR_STRING DhcpServer;
        public int HaveWins;
        public IP_ADDR_STRING PrimaryWinsServer;
        public IP_ADDR_STRING SecondaryWinsServer;
        public long LeaseObtained;
        public long LeaseExpires;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct IP_PER_ADAPTER_INFO
    {
        public uint AutoconfigEnabled;
        public uint AutoconfigActive;
        public IP_ADDR_STRING* CurrentDnsServer;
        public IP_ADDR_STRING DnsServerList;
    }

    // ── USER32 ──

    [LibraryImport("user32.dll", SetLastError = true)]
    public static partial ushort RegisterClassExW(WNDCLASSEXW* lpwcx);

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateWindowExW(
        uint dwExStyle,
        string lpClassName,
        string lpWindowName,
        uint dwStyle,
        int x, int y, int nWidth, int nHeight,
        nint hWndParent,
        nint hMenu,
        nint hInstance,
        nint lpParam);

    [LibraryImport("user32.dll")]
    public static partial int ShowWindow(nint hWnd, int nCmdShow);

    [LibraryImport("user32.dll")]
    public static partial int UpdateWindow(nint hWnd);

    [LibraryImport("user32.dll")]
    public static partial int GetMessageW(MSG* lpMsg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [LibraryImport("user32.dll")]
    public static partial int TranslateMessage(MSG* lpMsg);

    [LibraryImport("user32.dll")]
    public static partial nint DispatchMessageW(MSG* lpMsg);

    [LibraryImport("user32.dll")]
    public static partial nint DefWindowProcW(nint hWnd, uint msg, nuint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    public static partial void PostQuitMessage(int nExitCode);

    [LibraryImport("user32.dll")]
    public static partial nint SendMessageW(nint hWnd, uint msg, nuint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    public static partial int PostMessageW(nint hWnd, uint msg, nuint wParam, nint lParam);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int SetWindowTextW(nint hWnd, string lpString);

    [LibraryImport("user32.dll")]
    public static partial int MoveWindow(nint hWnd, int x, int y, int nWidth, int nHeight, int bRepaint);

    [LibraryImport("user32.dll")]
    public static partial int GetClientRect(nint hWnd, RECT* lpRect);

    [LibraryImport("user32.dll")]
    public static partial int GetWindowRect(nint hWnd, RECT* lpRect);

    [LibraryImport("user32.dll")]
    public static partial int InvalidateRect(nint hWnd, RECT* lpRect, int bErase);

    [LibraryImport("user32.dll")]
    public static partial nint BeginPaint(nint hWnd, PAINTSTRUCT* lpPaint);

    [LibraryImport("user32.dll")]
    public static partial int EndPaint(nint hWnd, PAINTSTRUCT* lpPaint);

    [LibraryImport("user32.dll")]
    public static partial int FillRect(nint hDC, RECT* lprc, nint hbr);

    [LibraryImport("user32.dll")]
    public static partial int DrawTextW(nint hdc, char* lpchText, int cchText, RECT* lprc, uint format);

    [LibraryImport("user32.dll")]
    public static partial nint GetDC(nint hWnd);

    [LibraryImport("user32.dll")]
    public static partial int ReleaseDC(nint hWnd, nint hDC);

    [LibraryImport("user32.dll")]
    public static partial nint GetSysColorBrush(int nIndex);

    [LibraryImport("user32.dll")]
    public static partial uint GetSysColor(int nIndex);

    [LibraryImport("user32.dll")]
    public static partial nint LoadCursorW(nint hInstance, nuint lpCursorName);

    [LibraryImport("user32.dll")]
    public static partial nint LoadIconW(nint hInstance, nuint lpIconName);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int MessageBoxW(nint hWnd, string lpText, string lpCaption, uint uType);

    [LibraryImport("user32.dll")]
    public static partial int OpenClipboard(nint hWndNewOwner);

    [LibraryImport("user32.dll")]
    public static partial int EmptyClipboard();

    [LibraryImport("user32.dll")]
    public static partial nint SetClipboardData(uint uFormat, nint hMem);

    [LibraryImport("user32.dll")]
    public static partial int CloseClipboard();

    [LibraryImport("user32.dll")]
    public static partial int EnableWindow(nint hWnd, int bEnable);

    [LibraryImport("user32.dll")]
    public static partial uint GetDpiForWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    public static partial int SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    // ── GDI32 ──

    [LibraryImport("gdi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateFontW(
        int cHeight, int cWidth, int cEscapement, int cOrientation, int cWeight,
        uint bItalic, uint bUnderline, uint bStrikeOut,
        uint iCharSet, uint iOutPrecision, uint iClipPrecision, uint iQuality, uint iPitchAndFamily,
        string pszFaceName);

    [LibraryImport("gdi32.dll")]
    public static partial int DeleteObject(nint ho);

    [LibraryImport("gdi32.dll")]
    public static partial nint SelectObject(nint hdc, nint h);

    [LibraryImport("gdi32.dll")]
    public static partial int SetBkMode(nint hdc, int mode);

    [LibraryImport("gdi32.dll")]
    public static partial uint SetTextColor(nint hdc, uint color);

    [LibraryImport("gdi32.dll")]
    public static partial int GetDeviceCaps(nint hdc, int index);

    [LibraryImport("gdi32.dll")]
    public static partial nint CreateSolidBrush(uint color);

    // ── COMCTL32 ──

    [LibraryImport("comctl32.dll")]
    public static partial int InitCommonControlsEx(INITCOMMONCONTROLSEX* picce);

    // ── KERNEL32 ──

    [LibraryImport("kernel32.dll")]
    public static partial nint GetModuleHandleW(char* lpModuleName);

    [LibraryImport("kernel32.dll")]
    public static partial nint GetCurrentProcess();

    [LibraryImport("kernel32.dll")]
    public static partial int CloseHandle(nint hObject);

    [LibraryImport("kernel32.dll")]
    public static partial nint GlobalAlloc(uint uFlags, nuint dwBytes);

    [LibraryImport("kernel32.dll")]
    public static partial nint GlobalLock(nint hMem);

    [LibraryImport("kernel32.dll")]
    public static partial int GlobalUnlock(nint hMem);

    [LibraryImport("kernel32.dll")]
    public static partial uint GetOEMCP();

    [LibraryImport("kernel32.dll")]
    public static partial int MultiByteToWideChar(
        uint codePage,
        uint dwFlags,
        byte* lpMultiByteStr,
        int cbMultiByte,
        char* lpWideCharStr,
        int cchWideChar);

    // ── ADVAPI32 ──

    [LibraryImport("advapi32.dll", SetLastError = true)]
    public static partial int OpenProcessToken(nint processHandle, uint desiredAccess, nint* tokenHandle);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial int LookupPrivilegeValueW(string? lpSystemName, string lpName, LUID* lpLuid);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    public static partial int AdjustTokenPrivileges(
        nint tokenHandle,
        int disableAllPrivileges,
        TOKEN_PRIVILEGES* newState,
        uint bufferLength,
        nint previousState,
        nint returnLength);

    [LibraryImport("advapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int RegLoadKeyW(nint hKey, string lpSubKey, string lpFile);

    [LibraryImport("advapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int RegUnLoadKeyW(nint hKey, string lpSubKey);

    [LibraryImport("advapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int RegOpenKeyExW(nint hKey, string lpSubKey, uint ulOptions, uint samDesired, nint* phkResult);

    [LibraryImport("advapi32.dll")]
    public static partial int RegCloseKey(nint hKey);

    [LibraryImport("advapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int RegQueryValueExW(
        nint hKey,
        string? lpValueName,
        nint lpReserved,
        uint* lpType,
        byte* lpData,
        uint* lpcbData);

    [LibraryImport("advapi32.dll")]
    public static partial int RegEnumKeyExW(
        nint hKey,
        uint dwIndex,
        char* lpName,
        uint* lpcchName,
        nint lpReserved,
        nint lpClass,
        nint lpcchClass,
        nint lpftLastWriteTime);

    // ── IPHLPAPI ──

    [LibraryImport("iphlpapi.dll")]
    public static partial uint GetAdaptersInfo(byte* adapterInfo, uint* sizePointer);

    [LibraryImport("iphlpapi.dll")]
    public static partial uint GetPerAdapterInfo(uint ifIndex, byte* pPerAdapterInfo, uint* pOutBufLen);

    // ── 辅助方法 ──

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int LOWORD(nint value) => unchecked((short)((long)value & 0xFFFF));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int HIWORD(nint value) => unchecked((short)(((long)value >> 16) & 0xFFFF));
}
