# Environment Setup — Memory Integrity + user-mode G27 FFB

The G27's stock force feedback comes from the 2010 WingMan kernel drivers
(`WmBEnum.sys`, `WmXlCore.sys`, `WmFilter.sys`, `WmHidLo.sys`, `WmVirHid.sys`;
packages `oem64`/`oem65`/`oem66`), which are **HVCI-incompatible** and block
Windows Memory Integrity. OpenG27FFB replaces them with user-mode HID FFB, so
these drivers can be removed and Memory Integrity turned on.

**Validated:** user-mode FFB works on this G27 (Phase 0 gate passed) — even with
WingMan still present. Removing WingMan is required only to enable Memory Integrity.

## Steps (all reversible)

1. **Back up drivers** — run `scripts\backup-wingman.cmd` **as Administrator**.
   Confirm three package folders appear under `backup-drivers\`.
2. **(Optional) Verify oem numbers first** — in an admin prompt:
   `pnputil /enum-drivers` and confirm `oem64.inf`→`wmjoyhid.inf`,
   `oem65.inf`→`wmvirhid.inf`, `oem66.inf`→`wmbenum.inf` (Provider: Logitech).
   If they differ, edit the scripts to match.
3. **Remove drivers** — run `scripts\remove-wingman.cmd` **as Administrator**.
4. **Reboot.**
5. **Re-test FFB** on the now generic-HID G27: `dotnet run --project src\Poc`.
   Confirm the wheel still pushes L/R and self-centers.
6. **Enable Memory Integrity** — Settings → Privacy & security → Windows Security
   → Device security → Core isolation → Memory integrity → **On**. Reboot.
7. **Confirm** Memory Integrity is on AND FFB still works (re-run the PoC).

## Rollback (restore original FFB, Memory Integrity off)

1. Turn Memory Integrity **Off** (if on).
2. Re-add the backed-up drivers (admin):
   `pnputil /add-driver "backup-drivers\*\*.inf" /install`
3. Reboot. The G27 rebinds to WingMan and behaves exactly as before.

## Prerequisite for later phases

_Formerly this section asked you to install vJoy for the Wreckfest
(DirectInput) path. vJoy has been removed from the codebase in favor of
HIDMaestro (see `libs/hidmaestro/README.md`), which needs no kernel driver
install. No manual prerequisite is required for that path anymore._
