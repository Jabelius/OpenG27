# OpenG27

User-mode control panel and force-feedback driver for the **Logitech G27** on
Windows 11 — with **Memory Integrity / Core Isolation left ON** and **no
Logitech driver installed**.

The old G27's force feedback normally comes from the 2010 WingMan kernel
drivers, which are HVCI-incompatible and block Windows Memory Integrity.
OpenG27 replaces them with a fully user-mode implementation (HidSharp +
the reverse-engineered lg4ff HID protocol), so you can keep Memory Integrity
on and still get calibration, force feedback, rev LEDs and per-game profiles.

For **Wreckfest 2** it also reads the game's official UDP telemetry to deliver
the game's *own* force feedback (collisions, gravel, steering weight), a rev/
shift-light bar driven by engine RPM, and automatic steering-range matching per
car — none of which the driverless wheel can receive through DirectInput.

> Scope: built and hardware-validated for the **Logitech G27** on **Windows 11**.
> The live force-feedback-from-telemetry, RPM LEDs and auto-range features are
> **Wreckfest 2**-specific (they use WF2's "Pino" telemetry format). The rest of
> the control panel works for the wheel in any game.

## Requirements

- Windows 11, a Logitech G27 wheel.
- Nothing else — release builds are **self-contained** (no .NET install needed).
- For the Wreckfest 2 telemetry features: Wreckfest 2, with UDP telemetry enabled
  (see below).

## First-time setup

1. **Remove the WingMan kernel drivers and enable Memory Integrity** — follow
   [`docs/ENV_SETUP.md`](docs/ENV_SETUP.md). All steps are reversible.
2. Launch **OpenG27**, click **Connect**. The wheel is opened directly in
   its native mode — no re-enumeration, so games keep their bindings.
3. **Calibrate** steering and pedals once on the Calibration tab.
4. (Wreckfest 2) enable telemetry: in
   `Documents\My Games\Wreckfest 2\<id>\savegame\telemetry\config.json` set the
   UDP block's `"enabled": 1` (ip `127.0.0.1`, port `23123`), then restart the
   game so it re-reads the file.

## Using it

- **Settings** — everything applies to the wheel live: rotation range, master
  gain, steering + per-pedal deadzones, autocenter, damper, friction, pedal
  sensitivity, pedal-role remap (fix a swapped clutch/throttle), and manual
  rev-LED control. Every value can be typed exactly or nudged with the sliders,
  and each has a plain-language tooltip.
- **Profiles** — per-game settings applied automatically when the game is
  detected running. Click **Add preset ▾ → Wreckfest 2** for a ready-to-go
  profile: real in-game force feedback, RPM shift-LEDs and per-car auto-range,
  no configuration needed. Use the process picker to point a profile at a game
  by selecting a running process or browsing for its `.exe`.
- **Monitor** — live input decode, raw HID report, and (while a telemetry game
  runs) live telemetry status. A sticky bar shows what's currently applied to
  the wheel.

## Building from source

```
dotnet build OpenG27.sln -c Release
dotnet test  OpenG27.sln -c Release
```

Self-contained release build (a folder, shipped as a zip):

```
dotnet publish src/App -c Release -r win-x64 --self-contained
```

The `publish/` folder under `src/App/bin/Release/net9.0-windows/win-x64/`
contains `OpenG27.App.exe` plus its runtime — zip the folder for distribution.

> **Not single-file:** a self-contained *single-file* exe unpacks ~120 MB to a
> temp folder on first launch, which antivirus then real-time-scans — making the
> first start take minutes. The folder build starts instantly, so releases ship
> as a zipped folder, not one exe.
>
> **SmartScreen:** builds are unsigned, so the first run may warn — click
> **More info → Run anyway** (or Unblock the downloaded zip in Properties first).

## Credits

- lg4ff HID force-feedback protocol — the [berarma/new-lg4ff](https://github.com/berarma/new-lg4ff)
  Linux driver was the reference for the wheel command bytes.
- [HidSharp](https://www.zer7.com/software/hidsharp) for USB HID I/O.
- Wreckfest 2 telemetry format ("Pino") — documented by Bugbear Entertainment in
  the game's own `telemetry/TelemetryDataFormatPino.h`.

## License

MIT — see [`LICENSE`](LICENSE).
