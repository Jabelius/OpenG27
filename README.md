# OpenG27

User-mode control panel and force feedback for the **Logitech G27** on
Windows 11 — with **Memory Integrity / Core Isolation left ON** and **no
Logitech driver installed**.

The old G27's force feedback normally comes from the 2010 WingMan kernel
drivers, which are HVCI-incompatible and block Windows Memory Integrity.
OpenG27 replaces them with a fully user-mode implementation (HidSharp +
the reverse-engineered lg4ff HID protocol), so you can keep Memory Integrity
on and still get calibration, app-generated force effects (autocenter spring,
damper, friction), rev LEDs and per-game profiles.

> **Important — game force feedback:** without a Logitech driver, Windows (and
> every game) sees the G27 as a plain joystick with **no force-feedback device**.
> Games therefore *cannot* send their FFB to it directly — FFB test tools show
> an all-zero FFB driver GUID. OpenG27 works around this per game by reading
> the game's **telemetry** and driving the wheel itself. Supported:
>
> | Game | Game FFB | Rev LEDs |
> |---|---|---|
> | **Wreckfest 2** | ✅ hardware-validated | ✅ |
> | **iRacing** | 🧪 experimental (needs testers) | — |
> | **Assetto Corsa / ACC** | 🧪 experimental (needs testers) | — |
> | **rFactor 2** (needs the free [rF2SharedMemoryMapPlugin](https://github.com/TheIronWolfModding/rF2SharedMemoryMapPlugin)) | 🧪 experimental (needs testers) | — |
> | **Le Mans Ultimate** | 🧪 experimental (needs testers) | — |
> | **Project CARS 2 / Automobilista 2** | 🧪 *synthetic* — estimated from cornering load (needs testers) | — |
> | **Forza Horizon / Motorsport, F1 23–25, DiRT Rally 2.0, BeamNG.drive** | 🧪 *synthetic* — estimated from cornering load (needs testers) | — |
> | Any other game | ❌ — only the app's spring/damper/friction | manual / pedal-driven |

For **Wreckfest 2** it reads the game's official UDP telemetry to deliver the
game's *own* force feedback (collisions, gravel, steering weight) and a rev/
shift-light bar driven by engine RPM. For **iRacing** it reads the steering
torque from iRacing's shared-memory telemetry. Steering rotation always follows
your own profile setting, never the game.

> Scope: built and hardware-validated for the **Logitech G27** on **Windows 11**.
> The rest of the control panel works for the wheel in any game.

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
4. **Add your game profile** — on the **Profiles** tab, click **Add preset ▾ →
   Wreckfest 2**. That's a ready-to-go profile (correct process match, telemetry
   on, Game-FFB, RPM LEDs). For other games, click **Add** and pick
   the game's process/exe with the picker.
5. **(Wreckfest 2 only)** enable the game's telemetry output — see
   [Enabling Wreckfest 2 telemetry](#enabling-wreckfest-2-telemetry) below.
   iRacing needs no setup — see [iRacing (experimental)](#iracing-experimental).

## Enabling Wreckfest 2 telemetry

OpenG27's Wreckfest 2 features (in-game force feedback, RPM shift-LEDs) read
Wreckfest 2's official UDP telemetry. You enable it once by
editing one config file:

1. **Find the config file.** Paste this into File Explorer's address bar:

   ```
   %USERPROFILE%\Documents\My Games\Wreckfest 2
   ```

   Open the numeric **Steam-ID folder** inside (e.g. `76561198…`). If there are
   several, pick the most recently modified one — that's your active profile.
   Then open:

   ```
   savegame\telemetry\config.json
   ```

   > If the `telemetry` folder or `config.json` isn't there yet, launch
   > Wreckfest 2 once (into a race, then quit) — the game creates it.

2. **Edit it.** Open `config.json` in Notepad. In the `udp` block, change
   `"enabled": 0` to `"enabled": 1` and leave the ip/port as the default
   `127.0.0.1` / `23123`:

   ```json
   "udp": [
       {
           "enabled": 1,
           "ip": "127.0.0.1",
           "port": "23123"
       }
   ],
   ```

   Save the file. (Port `23123` matches the Wreckfest 2 preset — don't change it
   unless you also change it on the profile.)

3. **Restart Wreckfest 2** — it only reads this config at launch.

4. **Verify.** With OpenG27 connected and Wreckfest 2 running a race (telemetry
   only streams in-race, not in menus), the **Monitor** tab's telemetry readout
   shows incoming packets and live RPM. Your rev-LEDs should track engine RPM.

## iRacing (experimental)

1. Profiles tab → **Add preset ▾ → iRacing**.
2. Start iRacing and drive. No iRacing-side setting is needed: OpenG27 reads the
   steering torque from iRacing's telemetry (shared memory) while your car is on
   track, and centers the wheel in menus and replays.
3. Strength follows iRacing's own **max force** setting plus the profile's
   Game-FFB gain. If the wheel pulls **away** from center instead of toward it,
   tick **Invert** on the profile.

Not yet tested on real hardware — please report results in the issues.

## Assetto Corsa, ACC, rFactor 2, Le Mans Ultimate (experimental)

These games publish the force they send to the wheel in shared memory; OpenG27
reads it and drives the wheel while you're on track (centered in menus, pause
and replays).

1. Profiles tab → **Add preset ▾** → pick the game.
2. In-game: set your usual FFB strength — OpenG27 follows the game's own output.
3. **rFactor 2 only:** install the
   [rF2SharedMemoryMapPlugin](https://github.com/TheIronWolfModding/rF2SharedMemoryMapPlugin)
   (copy the 64-bit DLL to `Bin64\Plugins`, enable it in
   `UserData\player\CustomPluginVariables.JSON`). If you set its
   `UnsubscribedBuffersMask`, don't include `16` (ForceFeedback).
4. If the wheel pulls **away** from center, tick **Invert** on the profile.

## Project CARS 2, Automobilista 2 (experimental, synthetic FFB)

These games don't publish their FFB force, so OpenG27 **estimates** it from
the car's cornering load (lateral acceleration, 2 g = full force) — you feel
the wheel weight up in corners and go light when the car slides, but not
kerbs, bumps or collisions like real game FFB. The preset adds a light
autocenter spring for centering on straights.

1. In-game: **Options → System → Shared Memory → Project CARS 2** (AMS2 uses
   the same setting).
2. Profiles tab → **Add preset ▾** → **Project CARS 2** or **Automobilista 2**.
3. If the wheel pulls **into** corners instead of resisting, tick **Invert**.
   Tune strength with Game FFB gain and the profile's autocenter.

## Forza, F1, DiRT Rally 2.0, BeamNG.drive (experimental, synthetic FFB)

Same estimated force as Project CARS 2 above, from each game's UDP telemetry.
Turn the game's telemetry on and send it to `127.0.0.1` on the port below,
then Profiles → **Add preset ▾** → the game. Tick **Invert** if the wheel pulls
into corners.

| Game | In-game setting | Port |
|---|---|---|
| Forza Horizon 4/5/6, Forza Motorsport | Settings → HUD and Gameplay → **Data Out** on, IP `127.0.0.1` | `5300` |
| F1 23 / 24 / 25 | Settings → Telemetry Settings → **UDP Telemetry** on, IP `127.0.0.1`, broadcast off, UDP format = game year | `20777` |
| DiRT Rally 2.0 | `Documents\My Games\DiRT Rally 2.0\hardwaresettings\hardware_settings_config.xml`: `<udp enabled="true" extradata="3" ip="127.0.0.1" port="20777" delay="1" />` | `20777` |
| BeamNG.drive | Options → Other → **MotionSim** on, IP `127.0.0.1` | `4444` |

Forza: some builds are known not to deliver Data Out to `127.0.0.1` on the
same PC (it differs between Steam and Microsoft Store versions). If OpenG27
shows no telemetry, that's the game side — please report which version you have.

## Help add your game: record telemetry

Not working right in a supported game, or want one added? While driving, click
**Profiles → Record 10 s of telemetry (for bug reports)**. OpenG27 saves a zip
under `%APPDATA%\OpenG27\captures` and opens its folder — attach it to a
[GitHub issue](https://github.com/Jabelius/OpenG27/issues). The recording holds
only force/RPM/state values and the raw bytes OpenG27 decodes — no driver
names or file paths.

## Using it

- **Settings** — everything applies to the wheel live: rotation range, master
  gain, steering + per-pedal deadzones, autocenter, damper, friction, pedal
  sensitivity, pedal-role remap (fix a swapped clutch/throttle), and manual
  rev-LED control. Every value can be typed exactly or nudged with the sliders,
  and each has a plain-language tooltip.
- **Profiles** — per-game settings applied automatically when the game is
  detected running. Click **Add preset ▾ → Wreckfest 2** for a ready-to-go
  profile: real in-game force feedback and RPM shift-LEDs, no configuration
  needed. Use the process picker to point a profile at a game
  by selecting a running process or browsing for its `.exe`.
- **Monitor** — live input decode, raw HID report, and (while a telemetry game
  runs) live telemetry status. A sticky bar shows what's currently applied to
  the wheel.

## FAQ

**The app says "G27 not found" / won't connect.**
OpenG27 needs the wheel on Windows' **generic HID driver**, but Logitech
software (LGS / G HUB) and its leftover drivers (`wm*`, `lgjoyhid`) often keep it
bound to a Logitech driver — even after you uninstall the app. Fix: uninstall the
Logitech software, then get the wheel onto the generic driver. The quickest route
that's worked for others: **Device Manager → Other devices → right-click the G27 →
Update driver → Search automatically** → it installs as a **"USB Input Device"** →
OpenG27 then detects it. If it stays stuck, see the full cleanup in
[`docs/ENV_SETUP.md`](docs/ENV_SETUP.md#troubleshooting-openg27-says-g27-not-found-leftover-logitech-drivers).

**Device Manager shows the wheel as PID_C294 / "Driving Force" — is that wrong?**
No, that's normal. A driverless G27 sits in that compatibility mode; OpenG27
switches it to native (C29B) automatically when you click **Connect**.

**Windows SmartScreen blocks the download / it won't open.**
The build is unsigned. Click **More info → Run anyway**, or right-click the
downloaded zip → **Properties → Unblock** before extracting.

**Do I have to turn Memory Integrity off?**
No — the whole point of OpenG27 is that it runs user-mode, so **Memory Integrity
stays on**. You just remove the old WingMan drivers (see the setup guide).

**Connected, FFB test panel works, but no force feedback in my game.**
Expected for games without telemetry support: the driverless G27 has no
force-feedback device in Windows, so the game can't send forces to it (FFB test
tools report an all-zero FFB GUID). Only the games in the table at the top get
game FFB, via telemetry (games marked *synthetic* get an estimated force —
they don't publish the real one). In other games you get OpenG27's
own autocenter/damper/friction (Settings tab). If you need full game FFB in
every game, the only option is Logitech's driver (LGS) — which requires turning
Memory Integrity **off**.

**No force feedback in Wreckfest 2.**
The game's own FFB reaches the wheel via telemetry. Enable WF2's UDP telemetry
and add the **Wreckfest 2** preset (Profiles tab) — see
[Enabling Wreckfest 2 telemetry](#enabling-wreckfest-2-telemetry).

**Throttle and clutch feel swapped.**
Fix it in **Settings → Pedal Assignment** (default: throttle = idx6, clutch =
idx8, brake = idx7). No code change needed.

**Does it support the G29 / G920 / G25?**
It's built and tested for the **Logitech G27** only.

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
- iRacing telemetry — iRacing's shared-memory SDK (`irsdk_defines.h`).
- Assetto Corsa / ACC shared memory — Kunos `SharedFileOut.h` (layout via
  [mdjarv/assettocorsasharedmemory](https://github.com/mdjarv/assettocorsasharedmemory)).
- rFactor 2 — [rF2SharedMemoryMapPlugin](https://github.com/TheIronWolfModding/rF2SharedMemoryMapPlugin) by The Iron Wolf.
- Le Mans Ultimate — S397's SharedMemoryInterface (layout via
  [TinyPedal/pyLMUSharedMemory](https://github.com/TinyPedal/pyLMUSharedMemory)).
- Project CARS 2 / Automobilista 2 — Slightly Mad Studios / Reiza `SharedMemory.h`.
- Forza "Data Out", EA F1 UDP specification, DiRT Rally 2.0 extradata, BeamNG MotionSim protocol — the publishers' telemetry formats.

## License

MIT — see [`LICENSE`](LICENSE).
