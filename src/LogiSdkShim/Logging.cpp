#include "Logging.h"

#include <windows.h>
#include <cstdio>
#include <cstdarg>

namespace Logging {

static CRITICAL_SECTION g_cs;
static bool g_csInit = false;

static const wchar_t* kLogPath = L"C:\\Users\\jarmo\\logi-sdk-shim.log";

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

    FILE* f = _wfopen(kLogPath, L"a");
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
