#pragma once

#include <string>
#include <vector>

struct AdapterRecord
{
    int index = 0;
    std::wstring location;
    std::wstring connectionName;
    std::wstring adapterName;
    std::wstring mode;
    std::wstring ipAddress;
    std::wstring subnetMask;
    std::wstring defaultGateway;
    std::wstring primaryDns;
    std::wstring secondaryDns;
    std::wstring macAddress;
    std::wstring serviceGuid;
    bool isOnline = false;
    wchar_t offlineDrive = L'\0';
    bool isDhcp = true;

    std::vector<std::wstring> rawIpList;
    std::vector<std::wstring> rawMaskList;
    std::vector<std::wstring> rawGatewayList;
    std::wstring rawPrimaryDns;
    std::wstring rawSecondaryDns;
};

struct SystemSummaryInfo
{
    std::wstring location;
    std::wstring hostName;
    std::wstring domain;
    std::wstring productName;
    std::wstring displayVersion;
    std::wstring buildNumber;
    std::wstring installDate;
    std::wstring lastLoggedOnUser;
};

struct QueryAllResult
{
    std::vector<AdapterRecord> adapters;
    std::vector<SystemSummaryInfo> systems;
    std::wstring diagnosticNote;
};
