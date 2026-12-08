#pragma once

#include "Models.hpp"

#include <string>
#include <vector>

namespace NetworkToolsService
{
    std::wstring QueryWifiPasswords();
    std::wstring RestoreOfflineIpToOnline(const std::vector<AdapterRecord>& allAdapters);
    std::wstring FormatSystemsSummary(const std::vector<SystemSummaryInfo>& systems);
}
