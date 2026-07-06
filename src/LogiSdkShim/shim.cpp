//
// LogitechSteeringWheel.dll drop-in replacement shim.
//
// Exports the real Logitech Steering Wheel SDK ABI (see
// LogitechSteeringWheelLib.h) so a game that links/loads the real SDK works
// unmodified against a real G27 wheel over raw HID (lg4ff protocol),
// without the Logitech driver/SDK installed. Every call is logged to
// C:\Users\jarmo\logi-sdk-shim.log so we can confirm whether a given game
// actually calls the SDK, and see with what arguments.
//
#include "LogitechSteeringWheelLib.h"
#include "HidG27.h"
#include "Logging.h"

#include <windows.h>
#include <cstdio>
#include <cmath>
#include <cstring>
#include <algorithm>

namespace {

int g_lastRange = 900; // degrees; SDK default reported when never set.

unsigned char ClampByte(double v)
{
    if (v < 0.0) return 0;
    if (v > 255.0) return 255;
    return static_cast<unsigned char>(v + 0.5);
}

// percent in [-100, 100] -> lg4ff constant-force byte, 0x80 = neutral.
unsigned char ForceByteFromPercent(int percent)
{
    double v = 0x80 + (percent / 100.0) * 0x7F;
    if (v < 0.0) v = 0.0;
    if (v > 255.0) v = 255.0;
    return static_cast<unsigned char>(std::lround(v));
}

DIJOYSTATE2 g_neutralState;
bool g_neutralStateInit = false;

DIJOYSTATE2* NeutralState()
{
    if (!g_neutralStateInit)
    {
        memset(&g_neutralState, 0, sizeof(g_neutralState));
        for (auto& pov : g_neutralState.rgdwPOV)
            pov = 0xFFFFFFFFu; // DirectInput "centered / not pressed"
        g_neutralStateInit = true;
    }
    return &g_neutralState;
}

} // namespace

extern "C" {

bool LogiSteeringInitialize(bool ignoreXInputControllers)
{
    Logging::Log("LogiSteeringInitialize(ignoreXInputControllers=%d)", (int)ignoreXInputControllers);
    bool connected = HidG27::Connect();
    Logging::Log("LogiSteeringInitialize: HidG27::Connect() -> %s (returning true regardless, per SDK contract)",
                 connected ? "true" : "false");
    return true;
}

bool LogiSteeringGetSdkVersion(int* majorNum, int* minorNum, int* buildNum)
{
    Logging::Log("LogiSteeringGetSdkVersion(majorNum=%p, minorNum=%p, buildNum=%p)", (void*)majorNum, (void*)minorNum, (void*)buildNum);
    if (majorNum) *majorNum = 8;
    if (minorNum) *minorNum = 75;
    if (buildNum) *buildNum = 30;
    return true;
}

bool LogiUpdate()
{
    Logging::Log("LogiUpdate()");
    return true;
}

DIJOYSTATE2* LogiGetState(const int index)
{
    Logging::Log("LogiGetState(index=%d)", index);
    return NeutralState();
}

DIJOYSTATE2ENGINES* LogiGetStateENGINES(const int index)
{
    Logging::Log("LogiGetStateENGINES(index=%d)", index);
    return NeutralState();
}

DIJOYSTATE2ENGINES* LogiGetStateUnity(const int index)
{
    Logging::Log("LogiGetStateUnity(index=%d)", index);
    return NeutralState();
}

bool LogiGetFriendlyProductName(const int index, wchar_t* buffer, int size)
{
    Logging::Log("LogiGetFriendlyProductName(index=%d, size=%d)", index, size);
    if (!buffer || size <= 0)
        return false;
    const wchar_t* name = L"Logitech G27 Racing Wheel";
    wcsncpy(buffer, name, size - 1);
    buffer[size - 1] = L'\0';
    return true;
}

bool LogiIsConnected(const int index)
{
    Logging::Log("LogiIsConnected(index=%d) -- hardware open=%s", index, HidG27::IsOpen() ? "true" : "false");
    return true;
}

bool LogiIsDeviceConnected(const int index, const int deviceType)
{
    Logging::Log("LogiIsDeviceConnected(index=%d, deviceType=%d)", index, deviceType);
    return deviceType == LOGI_DEVICE_TYPE_WHEEL || deviceType == LOGI_DEVICE_TYPE_NONE;
}

bool LogiIsManufacturerConnected(const int index, const int manufacturerName)
{
    Logging::Log("LogiIsManufacturerConnected(index=%d, manufacturerName=%d)", index, manufacturerName);
    return manufacturerName == LOGI_MANUFACTURER_LOGITECH;
}

bool LogiIsModelConnected(const int index, const int modelName)
{
    Logging::Log("LogiIsModelConnected(index=%d, modelName=%d)", index, modelName);
    return modelName == LOGI_MODEL_G27;
}

bool LogiButtonTriggered(const int index, const int buttonNbr)
{
    Logging::Log("LogiButtonTriggered(index=%d, buttonNbr=%d)", index, buttonNbr);
    return false;
}

bool LogiButtonReleased(const int index, const int buttonNbr)
{
    Logging::Log("LogiButtonReleased(index=%d, buttonNbr=%d)", index, buttonNbr);
    return false;
}

bool LogiButtonIsPressed(const int index, const int buttonNbr)
{
    Logging::Log("LogiButtonIsPressed(index=%d, buttonNbr=%d)", index, buttonNbr);
    return false;
}

bool LogiGenerateNonLinearValues(const int index, const int nonLinCoeff)
{
    Logging::Log("LogiGenerateNonLinearValues(index=%d, nonLinCoeff=%d)", index, nonLinCoeff);
    return true;
}

int LogiGetNonLinearValue(const int index, const int inputValue)
{
    Logging::Log("LogiGetNonLinearValue(index=%d, inputValue=%d)", index, inputValue);
    return inputValue;
}

bool LogiHasForceFeedback(const int index)
{
    Logging::Log("LogiHasForceFeedback(index=%d)", index);
    return true;
}

bool LogiIsPlaying(const int index, const int forceType)
{
    Logging::Log("LogiIsPlaying(index=%d, forceType=%d)", index, forceType);
    return false;
}

bool LogiPlaySpringForce(const int index, const int offsetPercentage, const int saturationPercentage, const int coefficientPercentage)
{
    Logging::Log("LogiPlaySpringForce(index=%d, offset=%d, saturation=%d, coefficient=%d)",
                 index, offsetPercentage, saturationPercentage, coefficientPercentage);

    unsigned char slope = ClampByte((coefficientPercentage / 100.0) * 255.0);
    unsigned char clip = ClampByte((saturationPercentage / 100.0) * 255.0);
    unsigned char setReport[7] = {0xFE, 0x0D, slope, slope, clip, 0x00, 0x00};
    unsigned char enableReport[7] = {0x14, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00};
    bool ok = HidG27::SendReport(setReport);
    ok = HidG27::SendReport(enableReport) && ok;
    return ok;
}

bool LogiStopSpringForce(const int index)
{
    Logging::Log("LogiStopSpringForce(index=%d)", index);
    unsigned char off[7] = {0xF5, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00};
    return HidG27::SendReport(off);
}

bool LogiPlayConstantForce(const int index, const int magnitudePercentage)
{
    Logging::Log("LogiPlayConstantForce(index=%d, magnitudePercentage=%d)", index, magnitudePercentage);
    unsigned char force = ForceByteFromPercent(magnitudePercentage);
    unsigned char cmd[7] = {0x11, 0x08, force, 0x80, 0x00, 0x00, 0x00};
    return HidG27::SendReport(cmd);
}

bool LogiStopConstantForce(const int index)
{
    Logging::Log("LogiStopConstantForce(index=%d)", index);
    unsigned char stop[7] = {0xF3, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00};
    return HidG27::SendReport(stop);
}

bool LogiPlayDamperForce(const int index, const int coefficientPercentage)
{
    Logging::Log("LogiPlayDamperForce(index=%d, coefficientPercentage=%d)", index, coefficientPercentage);
    unsigned char coeff = ClampByte((coefficientPercentage / 100.0) * 15.0);
    if (coeff > 15) coeff = 15;
    unsigned char clip = 0xFF;
    unsigned char cmd[7] = {0x21, 0x0C, coeff, 0x00, coeff, 0x00, clip};
    return HidG27::SendReport(cmd);
}

bool LogiStopDamperForce(const int index)
{
    Logging::Log("LogiStopDamperForce(index=%d)", index);
    unsigned char off[7] = {0x23, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00};
    return HidG27::SendReport(off);
}

bool LogiPlaySideCollisionForce(const int index, const int magnitudePercentage)
{
    Logging::Log("LogiPlaySideCollisionForce(index=%d, magnitudePercentage=%d)", index, magnitudePercentage);
    return true;
}

bool LogiPlayFrontalCollisionForce(const int index, const int magnitudePercentage)
{
    Logging::Log("LogiPlayFrontalCollisionForce(index=%d, magnitudePercentage=%d)", index, magnitudePercentage);
    return true;
}

bool LogiPlayDirtRoadEffect(const int index, const int magnitudePercentage)
{
    Logging::Log("LogiPlayDirtRoadEffect(index=%d, magnitudePercentage=%d)", index, magnitudePercentage);
    return true;
}

bool LogiStopDirtRoadEffect(const int index)
{
    Logging::Log("LogiStopDirtRoadEffect(index=%d)", index);
    return true;
}

bool LogiPlayBumpyRoadEffect(const int index, const int magnitudePercentage)
{
    Logging::Log("LogiPlayBumpyRoadEffect(index=%d, magnitudePercentage=%d)", index, magnitudePercentage);
    return true;
}

bool LogiStopBumpyRoadEffect(const int index)
{
    Logging::Log("LogiStopBumpyRoadEffect(index=%d)", index);
    return true;
}

bool LogiPlaySlipperyRoadEffect(const int index, const int magnitudePercentage)
{
    Logging::Log("LogiPlaySlipperyRoadEffect(index=%d, magnitudePercentage=%d)", index, magnitudePercentage);
    return true;
}

bool LogiStopSlipperyRoadEffect(const int index)
{
    Logging::Log("LogiStopSlipperyRoadEffect(index=%d)", index);
    return true;
}

bool LogiPlaySurfaceEffect(const int index, const int type, const int magnitudePercentage, const int period)
{
    Logging::Log("LogiPlaySurfaceEffect(index=%d, type=%d, magnitudePercentage=%d, period=%d)", index, type, magnitudePercentage, period);
    return true;
}

bool LogiStopSurfaceEffect(const int index)
{
    Logging::Log("LogiStopSurfaceEffect(index=%d)", index);
    return true;
}

bool LogiPlayCarAirborne(const int index)
{
    Logging::Log("LogiPlayCarAirborne(index=%d)", index);
    return true;
}

bool LogiStopCarAirborne(const int index)
{
    Logging::Log("LogiStopCarAirborne(index=%d)", index);
    return true;
}

bool LogiPlaySoftstopForce(const int index, const int usableRangePercentage)
{
    Logging::Log("LogiPlaySoftstopForce(index=%d, usableRangePercentage=%d)", index, usableRangePercentage);
    return true;
}

bool LogiStopSoftstopForce(const int index)
{
    Logging::Log("LogiStopSoftstopForce(index=%d)", index);
    return true;
}

bool LogiSetPreferredControllerProperties(const LogiControllerPropertiesData properties)
{
    Logging::Log("LogiSetPreferredControllerProperties(forceEnable=%d, overallGain=%d, springGain=%d, damperGain=%d, "
                 "defaultSpringEnabled=%d, defaultSpringGain=%d, combinePedals=%d, wheelRange=%d, "
                 "gameSettingsEnabled=%d, allowGameSettings=%d)",
                 (int)properties.forceEnable, properties.overallGain, properties.springGain, properties.damperGain,
                 (int)properties.defaultSpringEnabled, properties.defaultSpringGain, (int)properties.combinePedals,
                 properties.wheelRange, (int)properties.gameSettingsEnabled, (int)properties.allowGameSettings);
    if (properties.wheelRange > 0)
        g_lastRange = properties.wheelRange;
    return true;
}

bool LogiGetCurrentControllerProperties(const int index, LogiControllerPropertiesData& properties)
{
    Logging::Log("LogiGetCurrentControllerProperties(index=%d)", index);
    properties.forceEnable = true;
    properties.overallGain = 100;
    properties.springGain = 100;
    properties.damperGain = 100;
    properties.defaultSpringEnabled = true;
    properties.defaultSpringGain = 100;
    properties.combinePedals = false;
    properties.wheelRange = g_lastRange;
    properties.gameSettingsEnabled = true;
    properties.allowGameSettings = true;
    return true;
}

int LogiGetShifterMode(const int index)
{
    Logging::Log("LogiGetShifterMode(index=%d)", index);
    return 0;
}

bool LogiSetOperatingRange(const int index, const int range)
{
    Logging::Log("LogiSetOperatingRange(index=%d, range=%d)", index, range);
    g_lastRange = range;
    unsigned char cmd[7] = {0xF8, 0x81, (unsigned char)(range & 0xFF), (unsigned char)((range >> 8) & 0xFF), 0x00, 0x00, 0x00};
    return HidG27::SendReport(cmd);
}

bool LogiGetOperatingRange(const int index, int& range)
{
    Logging::Log("LogiGetOperatingRange(index=%d) -> %d", index, g_lastRange);
    range = g_lastRange;
    return true;
}

bool LogiPlayLeds(const int index, const float currentRPM, const float rpmFirstLedTurnsOn, const float rpmRedLine)
{
    Logging::Log("LogiPlayLeds(index=%d, currentRPM=%.2f, rpmFirstLedTurnsOn=%.2f, rpmRedLine=%.2f)",
                 index, currentRPM, rpmFirstLedTurnsOn, rpmRedLine);
    return true;
}

void LogiSteeringShutdown()
{
    Logging::Log("LogiSteeringShutdown()");
    HidG27::Disconnect();
}

} // extern "C"

BOOL APIENTRY DllMain(HMODULE, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        Logging::Log("---- LogitechSteeringWheel.dll (OpenG27FFB shim) loaded ----");
    }
    else if (reason == DLL_PROCESS_DETACH)
    {
        Logging::Log("---- LogitechSteeringWheel.dll (OpenG27FFB shim) unloading ----");
        HidG27::Disconnect();
    }
    return TRUE;
}
