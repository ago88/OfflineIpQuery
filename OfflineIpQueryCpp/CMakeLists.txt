cmake_minimum_required(VERSION 3.20)
project(OfflineIpQueryCpp VERSION 1.0.0 LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

# 静态链接 MSVC 运行时 (/MT)，确保在精简 WinPE 上零运行库依赖
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

add_executable(OfflineIPQuery WIN32
    src/main.cpp
    src/PrivilegeHelper.cpp
    src/RegistryQueryService.cpp
    src/NetworkToolsService.cpp
    src/MainWindow.cpp
    src/resource.rc
    src/app.manifest
)

target_compile_definitions(OfflineIPQuery PRIVATE
    UNICODE
    _UNICODE
    WIN32_LEAN_AND_MEAN
    NOMINMAX
)

if(MSVC)
    target_compile_options(OfflineIPQuery PRIVATE
        /utf-8
        /W4
        /EHsc
        $<$<CONFIG:Release>:/O1>
    )
    target_link_options(OfflineIPQuery PRIVATE
        "/MANIFESTUAC:level='requireAdministrator' uiAccess='false'"
        $<$<CONFIG:Release>:/OPT:REF /OPT:ICF>
    )
endif()

target_link_libraries(OfflineIPQuery PRIVATE
    user32
    gdi32
    comctl32
    advapi32
    shell32
    iphlpapi
)
