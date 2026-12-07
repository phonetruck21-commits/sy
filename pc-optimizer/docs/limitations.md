# Limitations and known issues – S.Y PC OPTIMIZER AI 1.0
# מגבלות ובעיות ידועות

## What has been verified (and how)
| Check | Status |
|---|---|
| All 8 projects compile (Release), 0 warnings | ✅ Built in a Linux container with `EnableWindowsTargeting` |
| 75 unit tests: score, rules, allow-list, path guard, redaction, startup classification, duplicates (hash-verified), plan runner (validation / restore point / stop on failure / undo), history DB, comparison, degradation alerts, HTML/JSON/CSV/PDF reports, offline advisor | ✅ Pass (Linux) |
| Hebrew PDF rendering (RTL, embedded font) | ✅ Rendered and inspected visually |
| Single-file EXEs for win-x64 and win-arm64 (GUI + CLI) | ✅ Produced (cross-compiled); **not executed** |
| Running the UI, collectors and actions on real Windows | ❌ **Not executed in the development environment** (no Windows available). Covered by the CI workflow on `windows-latest` (read-only scan + UI smoke screenshots), which must be run and reviewed |
| Real fixes (SFC, DISM, cleanup, startup changes…) on a real PC | ❌ **Not performed**, by design (no system changes during development). Must be tested manually on a disposable VM – see checklist below |
| ARM64 hardware, Surface, 4 GB RAM, Hebrew-language Windows, non-admin user, offline | ❌ Not executed – checklist below |
| Installer (Inno Setup) | ❌ Script written; compiled only on Windows (CI) |

## Manual QA checklist (on a test VM / spare PC, take a VM snapshot first)
1. **Offline:** disconnect the network and run a Quick scan. The network module should show "not reachable", and nothing else may fail.
2. **Non-admin user:** gaps such as TPM, BitLocker and temperatures should be reported as "data not available". Approving an admin action should show a UAC prompt; declining it should leave the action not run, with a clear message.
3. **Full disk** (< 1 GB free): the scan should complete, a High "low free space" finding should appear, and reports should still save (or report a write error).
4. **4 GB RAM machine:** Deep scan memory use stays reasonable, and the UI stays responsive (the scan runs off the UI thread).
5. **ARM64 (Surface Pro X / Snapdragon):** run the ARM64 build natively; battery and touch should work.
6. **Hebrew Windows UI:** command parsing should be locale-independent (DISM runs with `/English`; SFC output is read as Unicode). Verify both.
7. **Cancel:** stop a Deep scan mid-way, and stop a plan after the current action.
8. **Failure:** make an action fail (e.g. uninstall an already-removed program). The plan should stop and the journal should show the error.
9. **Crash recovery:** kill the process during a scan, then restart. The app should show the "did not close properly" notification.
10. **Undo:** disable a startup item, undo it, and confirm in Task Manager. Recycle a test file, undo it, and confirm the file is restored.
11. **Scheduled scan:** create a daily task, run it from Task Scheduler, and confirm a new history entry with "(scheduled)".
12. **High DPI / touch:** check 150–200% scaling and touch scrolling.

## Known limitations
- **Temperatures:** CPU temperature through ACPI (`MSAcpi_ThermalZoneTemperature`) is unavailable or inaccurate on many laptops, and needs admin rights. Disk temperature depends on driver support. When missing, the app shows "data not available" and does not estimate.
- **SSD wear / SMART:** this depends on `MSFT_StorageReliabilityCounter` support. Many NVMe/USB controllers do not report it.
- **Boot time** comes from the Diagnostics-Performance event 100. It requires that log to be enabled, which is the default, and it is reported only after a full boot (not after a Fast Startup resume).
- **Per-process bandwidth** is not measured (it would need ETW / admin rights). Per-process connection counts are shown instead.
- **Software "last used"** comes from UserAssist (current user only) and is approximate. Store apps and services may show no value.
- **Bloatware detection** is a curated list plus heuristics. It never removes anything by itself; removal always goes through the vendor's uninstaller.
- **Restore point creation** is limited by Windows to one every 24 h, and fails if System Protection is off. The plan continues but reports this.
- **Uninstall:** vendor uninstallers have their own UI. Their success can only be verified by re-scanning.
- **Undo** of permanent cleanup (temp files, caches) is not possible, and is labelled as such before approval. Files chosen by the user go to the Recycle Bin and can be restored.
- **Cloud AI** answers can be wrong. They are advisory only and cannot run commands.
- **Code signing:** builds are unsigned unless a certificate is supplied (`-SignCertThumbprint`), so SmartScreen may warn.
- **Single-file EXE** extracts native libraries (SQLite, Skia) to a temp folder on first run. Locked-down environments (AppLocker) may need to allow this.
- **Windows 10 1809+ / Windows 11 only.** Windows 7/8.1 and Windows Server are not supported.
