//
// Logitech Gaming Steering Wheel SDK — public ABI, reproduced verbatim from
// the official SDK header (LogitechSteeringWheelLib.h, Copyright (C)
// 2011-2015 Logitech) so that this shim's exports match byte-for-byte what a
// game linked against the real SDK expects: same names, same parameter
// types, same struct layout, same (default/__cdecl) calling convention.
//
// Source verified against: HARPLab/LogitechWheelPlugin
// (LogitechWheelPlugin/Source/LogitechWheelPlugin/Public/LogitechSteeringWheelLib.h),
// a widely used UE4 plugin that ships the SDK header unmodified, cross
// checked against the STARTHack / ztangent LogitechGSDK.cs C# wrappers
// (CallingConvention.Cdecl confirms __cdecl).
//
// Two extra exports not in the original header — LogiGetStateENGINES and
// LogiGetStateUnity — are appended at the end. They appear in some later
// "Unity-enabled" redistributions of the SDK; we export them defensively
// (harmless no-op if a game never calls them) per the shim spec.
//
#pragma once

const int LOGI_MAX_CONTROLLERS = 2;

// Force types
const int LOGI_FORCE_NONE = -1;
const int LOGI_FORCE_SPRING = 0;
const int LOGI_FORCE_CONSTANT = 1;
const int LOGI_FORCE_DAMPER = 2;
const int LOGI_FORCE_SIDE_COLLISION = 3;
const int LOGI_FORCE_FRONTAL_COLLISION = 4;
const int LOGI_FORCE_DIRT_ROAD = 5;
const int LOGI_FORCE_BUMPY_ROAD = 6;
const int LOGI_FORCE_SLIPPERY_ROAD = 7;
const int LOGI_FORCE_SURFACE_EFFECT = 8;
const int LOGI_NUMBER_FORCE_EFFECTS = 9;
const int LOGI_FORCE_SOFTSTOP = 10;
const int LOGI_FORCE_CAR_AIRBORNE = 11;

// Periodic types for surface effect
const int LOGI_PERIODICTYPE_NONE = -1;
const int LOGI_PERIODICTYPE_SINE = 0;
const int LOGI_PERIODICTYPE_SQUARE = 1;
const int LOGI_PERIODICTYPE_TRIANGLE = 2;

// Device types
const int LOGI_DEVICE_TYPE_NONE = -1;
const int LOGI_DEVICE_TYPE_WHEEL = 0;
const int LOGI_DEVICE_TYPE_JOYSTICK = 1;
const int LOGI_DEVICE_TYPE_GAMEPAD = 2;
const int LOGI_DEVICE_TYPE_OTHER = 3;
const int LOGI_NUMBER_DEVICE_TYPES = 4;

// Manufacturer types
const int LOGI_MANUFACTURER_NONE = -1;
const int LOGI_MANUFACTURER_LOGITECH = 0;
const int LOGI_MANUFACTURER_MICROSOFT = 1;
const int LOGI_MANUFACTURER_OTHER = 2;

// Model types
const int LOGI_MODEL_G27 = 0;
const int LOGI_MODEL_DRIVING_FORCE_GT = 1;
const int LOGI_MODEL_G25 = 2;
const int LOGI_MODEL_MOMO_RACING = 3;
const int LOGI_MODEL_MOMO_FORCE = 4;
const int LOGI_MODEL_DRIVING_FORCE_PRO = 5;
const int LOGI_MODEL_DRIVING_FORCE = 6;
const int LOGI_MODEL_NASCAR_RACING_WHEEL = 7;
const int LOGI_MODEL_FORMULA_FORCE = 8;
const int LOGI_MODEL_FORMULA_FORCE_GP = 9;
const int LOGI_MODEL_FORCE_3D_PRO = 10;
const int LOGI_MODEL_EXTREME_3D_PRO = 11;
const int LOGI_MODEL_FREEDOM_24 = 12;
const int LOGI_MODEL_ATTACK_3 = 13;
const int LOGI_MODEL_FORCE_3D = 14;
const int LOGI_MODEL_STRIKE_FORCE_3D = 15;
const int LOGI_MODEL_G940_JOYSTICK = 16;
const int LOGI_MODEL_G940_THROTTLE = 17;
const int LOGI_MODEL_G940_PEDALS = 18;
const int LOGI_MODEL_RUMBLEPAD = 19;
const int LOGI_MODEL_RUMBLEPAD_2 = 20;
const int LOGI_MODEL_CORDLESS_RUMBLEPAD_2 = 21;
const int LOGI_MODEL_CORDLESS_GAMEPAD = 22;
const int LOGI_MODEL_DUAL_ACTION_GAMEPAD = 23;
const int LOGI_MODEL_PRECISION_GAMEPAD_2 = 24;
const int LOGI_MODEL_CHILLSTREAM = 25;
const int LOGI_MODEL_G29 = 26;
const int LOGI_MODEL_G920 = 27;
const int LOGI_NUMBER_MODELS = 28;

typedef struct DIJOYSTATE2 {
    int          lX;
    int          lY;
    int          lZ;
    int          lRx;
    int          lRy;
    int          lRz;
    int          rglSlider[2];
    unsigned int rgdwPOV[4];
    unsigned char rgbButtons[128];
    int          lVX;
    int          lVY;
    int          lVZ;
    int          lVRx;
    int          lVRy;
    int          lVRz;
    int          rglVSlider[2];
    int          lAX;
    int          lAY;
    int          lAZ;
    int          lARx;
    int          lARy;
    int          lARz;
    int          rglASlider[2];
    int          lFX;
    int          lFY;
    int          lFZ;
    int          lFRx;
    int          lFRy;
    int          lFRz;
    int          rglFSlider[2];
} DIJOYSTATE2;

// Later "Engines" SDK variant reuses the exact same field layout as
// DIJOYSTATE2 (confirmed against the ztangent/logitech-wheel-debug
// LogitechGSDK.cs C# marshalling struct).
typedef DIJOYSTATE2 DIJOYSTATE2ENGINES;

typedef struct LogiControllerPropertiesData {
    bool forceEnable;
    int  overallGain;
    int  springGain;
    int  damperGain;
    bool defaultSpringEnabled;
    int  defaultSpringGain;
    bool combinePedals;
    int  wheelRange;
    bool gameSettingsEnabled;
    bool allowGameSettings;
} LogiControllerPropertiesData;

extern "C" {

bool LogiSteeringInitialize(bool ignoreXInputControllers);
bool LogiSteeringGetSdkVersion(int *majorNum, int *minorNum, int *buildNum);
bool LogiUpdate();
DIJOYSTATE2* LogiGetState(const int index);
bool LogiGetFriendlyProductName(const int index, wchar_t *buffer, int size);
bool LogiIsConnected(const int index);
bool LogiIsDeviceConnected(const int index, const int deviceType);
bool LogiIsManufacturerConnected(const int index, const int manufacturerName);
bool LogiIsModelConnected(const int index, const int modelName);
bool LogiButtonTriggered(const int index, const int buttonNbr);
bool LogiButtonReleased(const int index, const int buttonNbr);
bool LogiButtonIsPressed(const int index, const int buttonNbr);
bool LogiGenerateNonLinearValues(const int index, const int nonLinCoeff);
int  LogiGetNonLinearValue(const int index, const int inputValue);
bool LogiHasForceFeedback(const int index);
bool LogiIsPlaying(const int index, const int forceType);
bool LogiPlaySpringForce(const int index, const int offsetPercentage, const int saturationPercentage, const int coefficientPercentage);
bool LogiStopSpringForce(const int index);
bool LogiPlayConstantForce(const int index, const int magnitudePercentage);
bool LogiStopConstantForce(const int index);
bool LogiPlayDamperForce(const int index, const int coefficientPercentage);
bool LogiStopDamperForce(const int index);
bool LogiPlaySideCollisionForce(const int index, const int magnitudePercentage);
bool LogiPlayFrontalCollisionForce(const int index, const int magnitudePercentage);
bool LogiPlayDirtRoadEffect(const int index, const int magnitudePercentage);
bool LogiStopDirtRoadEffect(const int index);
bool LogiPlayBumpyRoadEffect(const int index, const int magnitudePercentage);
bool LogiStopBumpyRoadEffect(const int index);
bool LogiPlaySlipperyRoadEffect(const int index, const int magnitudePercentage);
bool LogiStopSlipperyRoadEffect(const int index);
bool LogiPlaySurfaceEffect(const int index, const int type, const int magnitudePercentage, const int period);
bool LogiStopSurfaceEffect(const int index);
bool LogiPlayCarAirborne(const int index);
bool LogiStopCarAirborne(const int index);
bool LogiPlaySoftstopForce(const int index, const int usableRangePercentage);
bool LogiStopSoftstopForce(const int index);
bool LogiSetPreferredControllerProperties(const LogiControllerPropertiesData properties);
bool LogiGetCurrentControllerProperties(const int index, LogiControllerPropertiesData& properties);
int  LogiGetShifterMode(const int index);
bool LogiSetOperatingRange(const int index, const int range);
bool LogiGetOperatingRange(const int index, int& range);
bool LogiPlayLeds(const int index, const float currentRPM, const float rpmFirstLedTurnsOn, const float rpmRedLine);
void LogiSteeringShutdown();

// Defensive extras (not in the canonical header, see file comment above).
DIJOYSTATE2ENGINES* LogiGetStateENGINES(const int index);
DIJOYSTATE2ENGINES* LogiGetStateUnity(const int index);

} // extern "C"
