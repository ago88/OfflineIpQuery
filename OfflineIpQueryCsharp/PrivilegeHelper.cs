using System.Runtime.InteropServices;

namespace OfflineIpQuery;

/// <summary>
/// 权限工具：启用离线注册表挂载所需的 SeBackupPrivilege / SeRestorePrivilege。
/// </summary>
internal static unsafe class PrivilegeHelper
{
    public static bool EnableRegistryHivePrivileges()
    {
        nint hToken = 0;
        if (Win32.OpenProcessToken(Win32.GetCurrentProcess(), Win32.TOKEN_ADJUST_PRIVILEGES | Win32.TOKEN_QUERY, &hToken) == 0)
        {
            return false;
        }

        try
        {
            bool ok1 = EnablePrivilege(hToken, "SeBackupPrivilege");
            bool ok2 = EnablePrivilege(hToken, "SeRestorePrivilege");
            return ok1 && ok2;
        }
        finally
        {
            Win32.CloseHandle(hToken);
        }
    }

    private static bool EnablePrivilege(nint hToken, string privilegeName)
    {
        Win32.LUID luid;
        if (Win32.LookupPrivilegeValueW(null, privilegeName, &luid) == 0)
        {
            return false;
        }

        var tp = new Win32.TOKEN_PRIVILEGES
        {
            PrivilegeCount = 1,
            Privileges = new Win32.LUID_AND_ATTRIBUTES
            {
                Luid = luid,
                Attributes = Win32.SE_PRIVILEGE_ENABLED
            }
        };

        if (Win32.AdjustTokenPrivileges(hToken, 0, &tp, (uint)sizeof(Win32.TOKEN_PRIVILEGES), 0, 0) == 0)
        {
            return false;
        }

        return Marshal.GetLastWin32Error() == Win32.ERROR_SUCCESS;
    }
}
