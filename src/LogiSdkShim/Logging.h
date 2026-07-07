//
// Tiny append-only, timestamped logger for the Logitech SDK shim. Every
// exported SDK call is logged here so we can tell, after the fact, whether
// a game actually loaded and called into the shim.
//
#pragma once

namespace Logging {

// Logs to %TEMP%\logi-sdk-shim.log (user temp dir, resolved at runtime).
void Log(const char* fmt, ...);

} // namespace Logging
