# Environment setup — remove WingMan & turn on Memory Integrity

The Logitech G27's stock force feedback is driven by the 2010 **WingMan** kernel
drivers (`WmBEnum.sys`, `WmXlCore.sys`, `WmFilter.sys`, `WmHidLo.sys`,
`WmVirHid.sys`). Those drivers are **not HVCI-compatible**, so Windows will not
let you turn on **Memory Integrity** (Core Isolation) while they're installed.

OpenG27 provides the wheel's force feedback entirely in user mode (no kernel
driver), so you can **remove WingMan** and **turn Memory Integrity on** while
keeping full force feedback. Everything below is reversible (see
[Rollback](#rollback)).

> You do **not** need any Logitech software (LGS/G HUB) installed. Windows'
> built-in generic HID driver handles the wheel as an input device; OpenG27
> handles force feedback, calibration, LEDs, etc.

---

## 1. Open an Administrator Command Prompt

Press **Start**, type `cmd`, right-click **Command Prompt**, choose **Run as
administrator**. All the `pnputil` commands below must run here.

## 2. Find the WingMan driver packages

List the installed drivers:

```
pnputil /enum-drivers
```

Scroll through the output and find the entries whose **Provider Name** is
`Logitech` and whose **Original Name** is a `wm*.inf` (usually `wmjoyhid.inf`,
`wmvirhid.inf`, and `wmbenum.inf`). Each has a **Published Name** like `oemNN.inf`.
An entry looks like this:

```
Published Name:     oem64.inf
Original Name:      wmjoyhid.inf
Provider Name:      Logitech
Class Name:         ...
```

Note the three `oemNN.inf` numbers. On the reference machine they were
`oem64` / `oem65` / `oem66` — **yours may differ**, so use the numbers you see in
the commands below.

## 3. Back up the packages (so removal is reversible)

From the admin prompt (creates a `backup-drivers` folder in the current directory):

```
pnputil /export-driver oem64.inf backup-drivers
pnputil /export-driver oem65.inf backup-drivers
pnputil /export-driver oem66.inf backup-drivers
```

Confirm three package folders appear under `backup-drivers\`.

## 4. Remove the WingMan drivers

```
pnputil /delete-driver oem64.inf /uninstall /force
pnputil /delete-driver oem65.inf /uninstall /force
pnputil /delete-driver oem66.inf /uninstall /force
```

## 5. Reboot.

## 6. Confirm force feedback still works

Launch **OpenG27**, click **Connect**, open the **Monitor** tab's **FFB test
panel**, and drag the constant-force slider. The wheel should push left/right and
self-center. (The wheel now runs on Windows' generic HID driver + OpenG27's
user-mode force feedback.)

## 7. Turn on Memory Integrity

**Settings → Privacy & security → Windows Security → Device security →
Core isolation → Memory integrity → On**, then **reboot**.

> If Memory Integrity won't turn on and shows an **"incompatible drivers"**
> warning, click it to see the list. If any `Wm*.sys` (WingMan) driver is still
> listed, step 4 didn't fully remove it — re-check the oem numbers and repeat.
> Other unrelated drivers may also block it; those are separate from WingMan.

## 8. Final check

After the reboot, confirm Memory Integrity shows **On** *and* force feedback
still works (repeat step 6).

---

## Rollback

To restore the original WingMan force feedback and turn Memory Integrity off:

1. Turn **Memory Integrity → Off** (Core isolation), reboot if prompted.
2. Re-add the backed-up drivers from an admin prompt (point it at the
   `backup-drivers` folder from step 3):
   ```
   pnputil /add-driver "backup-drivers\*\*.inf" /install
   ```
3. Reboot. The G27 rebinds to WingMan and behaves exactly as before.

---

## No virtual-device prerequisite

Games read the real G27 directly once it's connected, and OpenG27 commands the
wheel (rotation, force feedback, LEDs) over the same connection at the same time.
There's no virtual joystick to install — earlier experiments with vJoy and a
HIDMaestro virtual device were both dropped in favor of this direct approach. The
only thing the driverless wheel can't receive is a game's *own* DirectInput force
feedback; OpenG27's autocenter/damper/friction (and, for Wreckfest 2, telemetry-
driven force) stand in for that.

---

## Troubleshooting: OpenG27 says "G27 not found" (leftover Logitech drivers)

By far the most common problem on a machine that has (or ever had) **Logitech
Gaming Software (LGS)** or **G HUB**: their driver stack (WingMan `wm*.inf` —
`wmbenum`/`wmjoyhid`/`wmvirhid` — and/or LGS `lgjoyhid.inf`) stays bound to the
wheel and prevents Windows' generic HID driver from taking over. OpenG27 talks
to the wheel over generic HID, so until the wheel is a plain **"HID-compliant
game controller"**, it can't connect. Symptoms: "G27 not found", or in Device
Manager the wheel appears under **Other devices**, or with a ⚠ / **Code 18**
("reinstall the drivers"), or under a Logitech-specific driver.

**Goal:** get the wheel to show in Device Manager as **Human Interface Devices →
HID-compliant game controller** with no warning. Then OpenG27 connects (and a
`PID_C294` / "Driving Force" listing is *normal* — the app switches it to native
`C29B` on Connect).

1. **Uninstalling the LGS/G HUB *app* is not enough** — its drivers linger. In an
   admin Command Prompt, list them: `pnputil /enum-drivers`, and note every
   **Published Name** (`oemNN.inf`) whose **Provider** is `Logitech`.
2. Remove each. Try `pnputil /delete-driver oemNN.inf /uninstall`; if it refuses
   ("in use"), use `pnputil /delete-driver oemNN.inf /force` (without
   `/uninstall`). If a package won't budge, don't fight it — the Device Manager
   step below (uninstall the device with "delete driver software") clears the
   binding that matters.
3. In Device Manager (**View → Show hidden devices**), for the wheel *and* any
   hidden Logitech / WingMan Virtual HID entries: right-click → **Uninstall
   device**, tick **"Delete the driver software"**. Then **reboot**.
4. Plug the wheel back in. If it lands in **Other devices** or won't start,
   force the generic driver: right-click the device → **Update driver → Browse →
   Let me pick from a list → (Show All Devices) → USB Input Device** /
   **HID-compliant game controller**. Repeat / reboot until it shows cleanly as
   **HID-compliant game controller**.
5. Open OpenG27 → the wheel should auto-select in the **Device** dropdown →
   **Connect**. If auto-detect misses it, pick the `VID_046D` entry manually and
   Connect.

The wheel hardware is fine throughout — this model connects driverless on a
clean PC; the fight is purely removing the old Logitech driver binding.
