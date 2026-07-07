# Environment Setup — Memory Integrity + user-mode G27 FFB

The G27's stock force feedback comes from the 2010 WingMan kernel drivers
(`WmBEnum.sys`, `WmXlCore.sys`, `WmFilter.sys`, `WmHidLo.sys`, `WmVirHid.sys`;
packages `oem64`/`oem65`/`oem66`), which are **HVCI-incompatible** and block
Windows Memory Integrity. OpenG27FFB replaces them with user-mode HID FFB, so
these drivers can be removed and Memory Integrity turned on.

**Validated:** user-mode FFB works on this G27 (Phase 0 gate passed) — even with
WingMan still present. Removing WingMan is required only to enable Memory Integrity.

## Steps (all reversible)

Run these in an **Administrator** command prompt.

1. **Find the WingMan oem numbers** — `pnputil /enum-drivers` and note the
   `oemNN.inf` names whose Provider is Logitech and Original Name is a `wm*.inf`
   (typically `wmjoyhid.inf`, `wmvirhid.inf`, `wmbenum.inf`). On this machine they
   were `oem64/oem65/oem66`; substitute whatever yours are below.
2. **Back up the driver packages** (so removal is reversible):
   ```
   pnputil /export-driver oem64.inf backup-drivers
   pnputil /export-driver oem65.inf backup-drivers
   pnputil /export-driver oem66.inf backup-drivers
   ```
3. **Remove the drivers:**
   ```
   pnputil /delete-driver oem64.inf /uninstall /force
   pnputil /delete-driver oem65.inf /uninstall /force
   pnputil /delete-driver oem66.inf /uninstall /force
   ```
4. **Reboot.**
5. **Re-test FFB** on the now generic-HID G27: launch the app
   (`dotnet run --project src\App`), Connect, and use the Monitor tab's FFB
   test panel. Confirm the wheel still pushes L/R and self-centers.
6. **Enable Memory Integrity** — Settings → Privacy & security → Windows Security
   → Device security → Core isolation → Memory integrity → **On**. Reboot.
7. **Confirm** Memory Integrity is on AND FFB still works (re-run the app's FFB test).

## Rollback (restore original FFB, Memory Integrity off)

1. Turn Memory Integrity **Off** (if on).
2. Re-add the backed-up drivers (admin):
   `pnputil /add-driver "backup-drivers\*\*.inf" /install`
   (points at the `backup-drivers` folder created in step 2 above)
3. Reboot. The G27 rebinds to WingMan and behaves exactly as before.

## No virtual-device prerequisite

Games read the real G27 directly once it is in native mode, and the app
commands the wheel (rotation, force feedback, LEDs) over the same HID
connection at the same time. There is no virtual joystick to install: earlier
experiments with vJoy and a HIDMaestro virtual device were both dropped in
favor of this direct-wheel approach. The only thing the driverless real wheel
cannot receive is a game's own DirectInput force feedback — the app's
autocenter/damper/friction stand in for that.
