//
// Minimal Windows HID transport for the real G27, used to forward the
// SDK-shim calls onto the wheel using the lg4ff protocol. Deliberately
// small and defensive: every entry point is safe to call with no wheel
// attached (logs and returns false/no-ops instead of throwing/crashing the
// host game).
//
#pragma once

#include <windows.h>

namespace HidG27 {

constexpr unsigned short VID = 0x046D;
constexpr unsigned short PID_NATIVE = 0xC29B; // G27 in native ("Logitech G27") mode
constexpr unsigned short PID_COMPAT = 0xC294; // G27 default "Driving Force GT" compat mode

// Opens the G27 if present. If only the compat-mode PID is found, sends the
// lg4ff native-mode switch report, waits for the USB re-enumeration, and
// reopens as the native PID. Safe to call with no device attached: returns
// false, logs, does not throw.
bool Connect();

// Closes the currently open handle, if any.
void Disconnect();

// True if a HID handle to the wheel is currently open.
bool IsOpen();

// Sends a 7-byte lg4ff command as an 8-byte HID output report (report ID 0
// prepended). No-ops (and logs) if no device is open.
bool SendReport(const unsigned char cmd[7]);

} // namespace HidG27
