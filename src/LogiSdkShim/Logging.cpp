#include "Logging.h"

#include <windows.h>
#include <cstdio>
#include <cstdarg>

namespace Logging {

static CRITICAL_SECTION g_cs;
static bool g_csInit = false;

// Log to the current user's temp directory, resolved at runtime, so the path
// carries no hardcoded username (e.g. %TEMP%\logi-sdk-shim.log).
static const wchar_t* LogPath()
{
    static wchar_t path[MAX_PATH] = { 0 };
    if (path[0] == L'\0')
    {
        wchar_t tmp[MAX_PATH];
        DWORD n = GetTempPathW(MAX_PATH, tmp);
        if (n == 0 || n > MAX_PATH)
            wcscpy_s(path, MAX_PATH, L"logi-sdk-shim.log"); // fallback: working dir
        else
            swprintf_s(path, MAX_PATH, L"%slogi-sdk-shim.log", tmp); // GetTempPathW ends with '\\'
    }
    return path;
}

static void EnsureInit()
{
    if (!g_csInit)
    {
        InitializeCriticalSection(&g_cs);
        g_csInit = true;
    }
}

void Log(const char* fmt, ...)
{
    EnsureInit();
    EnterCriticalSection(&g_cs);

    FILE* f = _wfopen(LogPath(), L"a");
    if (f)
    {
        SYSTEMTIME st;
        GetLocalTime(&st);
        fprintf(f, "[%04u-%02u-%02u %02u:%02u:%02u.%03u] [pid=%lu tid=%lu] ",
                st.wYear, st.wMonth, st.wDay, st.wHour, st.wMinute, st.wSecond, st.wMilliseconds,
                GetCurrentProcessId(), GetCurrentThreadId());

        va_list args;
        va_start(args, fmt);
        vfprintf(f, fmt, args);
        va_end(args);

        fprintf(f, "\n");
        fclose(f);
    }

    LeaveCriticalSection(&g_cs);
}

} // namespace Logging
