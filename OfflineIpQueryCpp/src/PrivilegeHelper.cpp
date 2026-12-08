#include "PrivilegeHelper.hpp"

#include <windows.h>

namespace
{
    bool EnablePrivilege(HANDLE hToken, const wchar_t* privilegeName)
    {
        LUID luid{};
        if (!LookupPrivilegeValueW(nullptr, privilegeName, &luid))
        {
            return false;
        }

        TOKEN_PRIVILEGES tp{};
        tp.PrivilegeCount = 1;
        tp.Privileges[0].Luid = luid;
        tp.Privileges[0].Attributes = SE_PRIVILEGE_ENABLED;

        if (!AdjustTokenPrivileges(hToken, FALSE, &tp, sizeof(tp), nullptr, nullptr))
        {
            return false;
        }

        return GetLastError() == ERROR_SUCCESS;
    }
}

namespace PrivilegeHelper
{
    bool EnableRegistryHivePrivileges()
    {
        HANDLE hToken = nullptr;
        if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, &hToken))
        {
            return false;
        }

        const bool ok1 = EnablePrivilege(hToken, SE_BACKUP_NAME);
        const bool ok2 = EnablePrivilege(hToken, SE_RESTORE_NAME);
        CloseHandle(hToken);
        return ok1 && ok2;
    }
}
