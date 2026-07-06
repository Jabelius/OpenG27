#include "HidG27.h"
#include "Logging.h"

#include <windows.h>
#include <setupapi.h>
extern "C" {
#include <hidsdi.h>
}
#include <cstdio>

namespace HidG27 {

static HANDLE g_handle = INVALID_HANDLE_VALUE;
static unsigned short g_openedPid = 0;

// Enumerates HID device interfaces and returns the device path of the first
// one matching (VID, PID), or an empty string if none found.
static bool FindDevicePath(unsigned short vid, unsigned short pid, wchar_t* outPath, DWORD outPathLen)
{
    GUID hidGuid;
    HidD_GetHidGuid(&hidGuid);

    HDEVINFO devInfo = SetupDiGetClassDevsW(&hidGuid, nullptr, nullptr, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
    if (devInfo == INVALID_HANDLE_VALUE)
        return false;

    bool found = false;
    SP_DEVICE_INTERFACE_DATA ifData{};
    ifData.cbSize = sizeof(ifData);

    for (DWORD i = 0; !found && SetupDiEnumDeviceInterfaces(devInfo, nullptr, &hidGuid, i, &ifData); ++i)
    {
        DWORD requiredSize = 0;
        SetupDiGetDeviceInterfaceDetailW(devInfo, &ifData, nullptr, 0, &requiredSize, nullptr);
        if (requiredSize == 0)
            continue;

        auto* detail = reinterpret_cast<SP_DEVICE_INTERFACE_DETAIL_DATA_W*>(new BYTE[requiredSize]);
        detail->cbSize = sizeof(SP_DEVICE_INTERFACE_DETAIL_DATA_W);

        if (SetupDiGetDeviceInterfaceDetailW(devInfo, &ifData, detail, requiredSize, nullptr, nullptr))
        {
            HANDLE h = CreateFileW(detail->DevicePath, GENERIC_READ | GENERIC_WRITE,
                                    FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr,
                                    OPEN_EXISTING, FILE_FLAG_OVERLAPPED, nullptr);
            if (h != INVALID_HANDLE_VALUE)
            {
                HIDD_ATTRIBUTES attrs{};
                attrs.Size = sizeof(attrs);
                if (HidD_GetAttributes(h, &attrs) && attrs.VendorID == vid && attrs.ProductID == pid)
                {
                    wcsncpy(outPath, detail->DevicePath, outPathLen - 1);
                    outPath[outPathLen - 1] = L'\0';
                    found = true;
                }
                CloseHandle(h);
            }
        }
        delete[] reinterpret_cast<BYTE*>(detail);
    }

    SetupDiDestroyDeviceInfoList(devInfo);
    return found;
}

static HANDLE OpenByPid(unsigned short pid, wchar_t* pathOut, DWORD pathOutLen)
{
    if (!FindDevicePath(VID, pid, pathOut, pathOutLen))
        return INVALID_HANDLE_VALUE;

    return CreateFileW(pathOut, GENERIC_READ | GENERIC_WRITE,
                        FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr,
                        OPEN_EXISTING, FILE_FLAG_OVERLAPPED, nullptr);
}

bool Connect()
{
    Disconnect();

    wchar_t path[512] = {0};

    // Try native mode first.
    HANDLE h = OpenByPid(PID_NATIVE, path, 512);
    if (h != INVALID_HANDLE_VALUE)
    {
        g_handle = h;
        g_openedPid = PID_NATIVE;
        Logging::Log("HidG27: found G27 already in native mode (PID_C29B), path=%ls", path);
        return true;
    }

    // Fall back to compat mode ("Driving Force GT") -- send the native
    // switch, wait for USB re-enumeration, then reopen as native.
    h = OpenByPid(PID_COMPAT, path, 512);
    if (h == INVALID_HANDLE_VALUE)
    {
        Logging::Log("HidG27: G27 not found (checked PID_C29B native and PID_C294 compat). No wheel attached?");
        return false;
    }

    Logging::Log("HidG27: found G27 in compat mode (PID_C294), path=%ls -- sending native-mode switch", path);

    unsigned char nativeSwitch[7] = {0xF8, 0x09, 0x04, 0x01, 0x00, 0x00, 0x00};
    unsigned char buf[8] = {0};
    memcpy(buf + 1, nativeSwitch, 7);
    DWORD written = 0;
    OVERLAPPED ov{};
    ov.hEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    BOOL ok = WriteFile(h, buf, 8, &written, &ov);
    if (!ok && GetLastError() == ERROR_IO_PENDING)
        GetOverlappedResult(h, &ov, &written, TRUE);
    CloseHandle(ov.hEvent);
    CloseHandle(h);

    // The device performs a USB reset after the native switch; give Windows
    // time to re-enumerate it before we look for the native PID (mirrors
    // OpenG27FFB.Core.G27Device.Connect()'s 3s wait).
    Logging::Log("HidG27: native-mode switch sent, waiting for USB re-enumeration...");
    Sleep(3000);

    h = OpenByPid(PID_NATIVE, path, 512);
    if (h == INVALID_HANDLE_VALUE)
    {
        Logging::Log("HidG27: G27 did not re-enumerate as native (PID_C29B) after switch.");
        return false;
    }

    g_handle = h;
    g_openedPid = PID_NATIVE;
    Logging::Log("HidG27: connected in native mode after switch, path=%ls", path);
    return true;
}

void Disconnect()
{
    if (g_handle != INVALID_HANDLE_VALUE)
    {
        CloseHandle(g_handle);
        g_handle = INVALID_HANDLE_VALUE;
        g_openedPid = 0;
    }
}

bool IsOpen()
{
    return g_handle != INVALID_HANDLE_VALUE;
}

bool SendReport(const unsigned char cmd[7])
{
    if (g_handle == INVALID_HANDLE_VALUE)
    {
        Logging::Log("HidG27: SendReport skipped, no device open");
        return false;
    }

    unsigned char buf[8] = {0};
    memcpy(buf + 1, cmd, 7);

    OVERLAPPED ov{};
    ov.hEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    DWORD written = 0;
    BOOL ok = WriteFile(g_handle, buf, 8, &written, &ov);
    if (!ok && GetLastError() == ERROR_IO_PENDING)
        ok = GetOverlappedResult(g_handle, &ov, &written, TRUE);
    CloseHandle(ov.hEvent);

    if (!ok)
    {
        Logging::Log("HidG27: WriteFile failed, GetLastError=%lu -- closing handle", GetLastError());
        Disconnect();
        return false;
    }
    return true;
}

} // namespace HidG27
