# S.Y PC OPTIMIZER AI

**S.Y Phone Truck – פתרונות טכנולוגיים חכמים** · https://phonetruck.co.il · 052-546-6304

S.Y PC OPTIMIZER AI diagnoses and maintains Windows 10/11 PCs (x64 and ARM64, desktops, laptops and Surface). The UI is fully in Hebrew (RTL) with English available.

- **Diagnosis:** read-only scans with a documented health score and honest "data not available" gaps.
- **Fixes:** allow-listed only, applied after the user approves them, journaled, and undoable where possible.
- **Reports:** PDF / HTML / JSON / CSV.
- **History:** comparison between scans, plus scheduled scan-only checks.
- **Advice:** an offline local advisor, plus optional cloud AI (Claude / OpenAI / Ollama) behind consent and redaction.

| | |
|---|---|
| User guide (Hebrew) | [docs/he/user-guide.md](docs/he/user-guide.md) |
| Technical documentation | [docs/technical.md](docs/technical.md) |
| Privacy policy | [docs/privacy-policy.md](docs/privacy-policy.md) |
| Limitations, QA status & manual test checklist | [docs/limitations.md](docs/limitations.md) |
| Third-party notices | [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) |

## Build
```powershell
# Windows (full: tests, EXEs for x64+ARM64, portable zips, installer, read-only smoke test)
.\build\build.ps1 -Smoke
```
```bash
# Linux/macOS (cross-compile + unit tests; cannot run the Windows app)
./build/build.sh
```
Outputs are written to `artifacts/`:
- `portable/*.zip`
- `installer/*-setup.exe`
- `smoke/` (screenshots + sample reports)
- `SHA256SUMS.txt`

CI: `.github/workflows/pc-optimizer.yml` runs the same on `windows-latest`.
