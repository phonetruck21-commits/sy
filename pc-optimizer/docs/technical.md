# S.Y PC OPTIMIZER AI – Technical documentation

## 1. Technology choice
**C# / .NET 10 (LTS) / WPF.**
- **Native Windows access.** WMI/CIM, the registry, performance counters, Event Log, Task Scheduler, Authenticode (WinVerifyTrust), DPAPI, named pipes with ACLs and Shell COM are all first-class in .NET. No native helper is needed.
- **Hebrew RTL.** WPF's `FlowDirection` gives proper right-to-left layout, mirroring and bidi text with Hebrew fonts, without a browser engine.
- **Single file, offline.** A self-contained single-file EXE runs without installing .NET, on both x64 and ARM64 (native ARM64 build for Surface Pro X / Snapdragon). It needs no internet connection.
- **Why not Electron or WinUI 3?** Electron adds a ~150 MB runtime, and the system-access code would still need a native layer. WinUI 3 / Windows App SDK needs a runtime install or MSIX for an unpackaged portable EXE, and its RTL / DataGrid story is weaker. WPF on .NET 10 is supported for the full LTS lifetime.

## 2. Architecture (layers)

```
SY.Optimizer.App (WPF, MVVM)       SY.Optimizer.Cli (console, scheduled scans)
        │                                   │
        ├──────────── SY.Optimizer.Windows ─┤  collectors (read-only), executor, elevation, scheduler, DPAPI
        │                     │
SY.Optimizer.Reports   SY.Optimizer.Ai   SY.Optimizer.Data (SQLite: history, journal, notifications; settings JSON)
        └───────────── SY.Optimizer.Core ──────────────┘  models, rules, health score, action allow-list, path guard,
                                                          plan runner, redactor, comparison, knowledge bases
```

| Project | Responsibility | Platform |
|---------|----------------|----------|
| **Core** | Pure logic, no OS calls, fully unit-tested | `net10.0` |
| **Data** | SQLite (`Microsoft.Data.Sqlite`) and JSON settings. Schema-versioned | `net10.0` |
| **Reports** | HTML (self-contained, RTL), PDF (QuestPDF with an embedded DejaVu Sans font, so output does not depend on installed fonts), JSON, CSV (UTF-8 BOM for Excel) | `net10.0` |
| **Ai** | `LocalAdvisor` (offline); optional providers: Anthropic SDK, OpenAI HTTP, Ollama. `AiContextBuilder` always redacts | `net10.0` |
| **Windows** | Everything that touches the OS | `net10.0-windows` |
| **App** | WPF UI; `--elevated-worker` and `--ui-smoke` entry modes | `net10.0-windows` |
| **Cli** | `scan`, `history`, `report`, `actions`; used by Task Scheduler | `net10.0-windows` |

### 2.1 Scan pipeline
1. `ScanService` runs the collectors:
   - **Order:** Performance (a CPU/disk/memory sample of N seconds) runs in parallel with the other collectors. Each collector is wrapped in try/catch, and a failure becomes a `DataGap`.
   - **Collectors:** System, Performance, Startup, Services/Boot, Storage, Software, Security, Backup, Hardware, Network, Events.
2. The collectors fill a `SystemSnapshot`. Values that can't be read stay `null`, and the UI shows "נתון לא זמין". No value is ever invented.
3. `DiagnosticEngine` runs 11 rule sets over the snapshot. Each rule is pure: snapshot in, findings out. Findings are de-duplicated by `Id` and sorted.
4. `HealthScore.Compute` produces the score (see §3).
5. The result is saved as a `ScanRecord` (findings, metrics and gaps, serialized into SQLite). `DegradationDetector` compares it with the previous scan of the same computer and raises alerts.

### 2.2 Action pipeline (nothing changes without approval)
1. A finding may carry a `FixProposal(actionId, parameters)`. **Only ids from `ActionCatalog` exist.** There is no free-form command path.
2. The user reviews the plan in `PlanWindow`. For each action it shows the purpose, consequences, the exact command, whether admin rights or a reboot are needed, and whether it can be undone. Nothing runs until the user approves.
3. `RepairPlanRunner` executes the plan:
   - It validates **every** item first. Any invalid item blocks the whole plan.
   - If any action is `Significant`, it creates a restore point first.
   - It runs the actions sequentially, with a timeout per action.
   - It journals each step: command, output, result and undo state.
   - It stops at the first failure. Cancel and stop-after-current are supported.
4. `WindowsActionExecutor` hardens each action:
   - It **re-validates** the request against the catalog.
   - It **re-reads** the target from the system. Parameters coming from the UI or from a scan are never trusted as-is.
   - It refuses protected services, `\Microsoft\` scheduled tasks, personal cleanup categories, and paths rejected by `PathGuard`.
   - Cleanup never follows reparse points.
   - User-selected files go to the Recycle Bin, never permanent delete.
5. **Elevation:**
   - Admin-only actions are sent to an elevated copy of the same EXE (`--elevated-worker <pipe> <parentPid>`, started with the `runas` verb so the user gets a UAC prompt).
   - **Pipe security:** ACL limited to Authenticated Users; `FirstPipeInstance`; both sides verify the peer PID (`GetNamedPipeClientProcessId` / `GetNamedPipeServerProcessId`). The worker exits when the parent process exits.
   - **Protocol:** the worker accepts only `ActionRequest` / undo messages and runs them through the same catalog validation.
6. **Undo:** `UndoAsync(actionId, undoState)`. Security-enabling actions (`firewall.enable`, `restore.enableProtection`) are deliberately **not reversible**, so that an undo can never switch protection off.

### 2.3 PowerShell usage
PowerShell is used only for read-only queries (scheduled tasks, Appx, reliability counters, update history) and for specific catalog actions (`Checkpoint-Computer`, `Remove-AppxPackage`, `Delete-DeliveryOptimizationCache`).
- **Fixed scripts:** every script is a constant in the source code.
- **Parameters:** values are first validated by the catalog regexes and then inserted as single-quoted, escaped literals (`PowerShell.Quote`). They are never concatenated as raw user input.
- **Invocation:** always `-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand`, with a timeout.

### 2.4 Security principles implemented
- **Read-only scans:** no collector writes to the system.
- **Allow-list only:** the action catalog is the only route to a change, and AI output can only *suggest* action ids.
- **No security weakening:** there is no action that disables Defender, the firewall, UAC, SmartScreen, updates or Secure Boot, and no "registry cleaner".
- **Personal data is never auto-deleted:** browser cleanup touches only cache folders (never `Login Data`, `Cookies`, `History`, `Web Data`, `key4.db`, `logins.json`, `places.sqlite`), and `PathGuard` blocks credential stores.
- **Untrusted input:** log and file contents, program names and event messages are treated as data. They are HTML-escaped in reports and passed to AI only inside the redacted context, with a system prompt that forbids following embedded instructions.
- **Secrets:** API keys are stored with DPAPI (CurrentUser, extra entropy) and never logged.
- **Scheduled scans:** `schtasks /RL LIMITED` running the CLI `scan --scheduled`. Scans only, never fixes.

## 3. Health score formula
```
deduction(f) = SeverityWeight(f) × ConfidenceFactor(f)
SeverityWeight:   Critical 25 · High 12 · Medium 6 · Low 2 · Info 0
ConfidenceFactor: High 1.0 · Medium 0.7 · Low 0.4
moduleDeduction = min(35, Σ deductions in module)
score = round(clamp(100 − Σ moduleDeduction, 0, 100))
if any Critical finding with confidence ≥ Medium: score = min(score, 59)
module sub-score = clamp(100 − 2 × Σ deductions in module, 0, 100)
grades: ≥90 Excellent · ≥75 Good · ≥60 Fair · ≥40 Needs attention · <40 Critical
```
Covered by `tests/SY.Optimizer.Tests/HealthScoreTests.cs`.

## 4. Data
- **Database:** SQLite `history.db`. Tables: `scans` (JSON payload per scan plus indexed metrics), `journal`, `notifications`, `settings`, `meta` (schema version).
- **Settings:** `settings.json`.
- **Logs:** `Logs/sy-yyyyMMdd.log` (14 files kept).
- **Crash marker:** `session.lock`. It is created at start and deleted on clean exit; if it is present at the next start, the app shows a "previous session did not close cleanly – check the restore center" notification.

## 5. Build, test, package
| Command | Where | What |
|---------|-------|------|
| `build/build.sh` | Linux / macOS / Git-Bash | build, unit tests, publish `win-x64` + `win-arm64` single-file EXEs, portable zips |
| `build/build.ps1` | Windows | same + Inno Setup installer + optional signing (`-SignCertThumbprint`) |
| `build/build.ps1 -Smoke` | Windows | + read-only CLI scan (all report formats) + UI smoke test |
| `.github/workflows/pc-optimizer.yml` | CI | runs `build.ps1 -Smoke` on `windows-latest`, uploads EXEs/installers/screenshots |

**UI smoke test:** `SYOptimizer.exe --ui-smoke <dir> [--with-scan]`.
- Uses an isolated temp data folder.
- Optionally runs one Quick scan, which is read-only.
- Renders all 10 pages in he/en × dark/light to PNG (40 screenshots).
- Writes `result.txt`, and `errors.txt` if a UI exception occurred. Exit code 0/1.

**Requirements:** .NET SDK 10.0.x; Inno Setup 6 for the installer; Windows 10 1809+ / Windows 11 to run.
