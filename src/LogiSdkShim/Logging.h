//
// Tiny append-only, timestamped logger for the Logitech SDK shim. Every
// exported SDK call is logged here so we can tell, after the fact, whether
// a game actually loaded and called into the shim.
//
#pragma once

namespace Logging {

// Fixed path per the shim spec: C:\Users\jarmo\logi-sdk-shim.log
void Log(const char* fmt, ...);

} // namespace Logging
