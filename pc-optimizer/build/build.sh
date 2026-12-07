#!/usr/bin/env bash
# Builds, tests and publishes S.Y PC OPTIMIZER AI.
# Works on Linux/macOS (cross-compiles the Windows EXEs) and in Git-Bash on Windows.
# NOTE: the UI and the system collectors can only be *run* on Windows; this script only builds them.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="${OUT:-$ROOT/artifacts}"
CONFIG="${CONFIG:-Release}"
RIDS="${RIDS:-win-x64 win-arm64}"
VERSION="$(grep -oP '(?<=<Version>)[^<]+' "$ROOT/Directory.Build.props")"

echo "== restore/build =="
dotnet build "$ROOT/SYOptimizer.slnx" -c "$CONFIG"

echo "== unit tests =="
dotnet test "$ROOT/tests/SY.Optimizer.Tests" -c "$CONFIG" --no-build --logger "trx;LogFileName=tests.trx" --results-directory "$OUT/test-results"

for RID in $RIDS; do
  echo "== publish $RID =="
  STAGE="$OUT/publish/$RID"
  rm -rf "$STAGE"; mkdir -p "$STAGE"
  for P in SY.Optimizer.App SY.Optimizer.Cli; do
    dotnet publish "$ROOT/src/$P/$P.csproj" -c "$CONFIG" -r "$RID" --self-contained true \
      -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true \
      -p:DebugType=embedded -o "$STAGE"
  done
  cp "$ROOT/docs/he/user-guide.md" "$ROOT/docs/privacy-policy.md" "$ROOT/docs/limitations.md" "$ROOT/THIRD-PARTY-NOTICES.md" "$STAGE/" 2>/dev/null || true

  echo "== portable zip $RID =="
  PORT="$OUT/portable/SYOptimizer-$VERSION-$RID-portable"
  rm -rf "$PORT"; mkdir -p "$PORT"; cp -r "$STAGE"/. "$PORT/"
  echo "Portable mode: history, settings and reports are stored next to the EXE in SYOptimizerData." > "$PORT/portable.txt"
  (cd "$OUT/portable" && rm -f "$(basename "$PORT").zip" && (command -v zip >/dev/null && zip -qr "$(basename "$PORT").zip" "$(basename "$PORT")" || python3 -m zipfile -c "$(basename "$PORT").zip" "$(basename "$PORT")"))
done

echo "== SHA-256 =="
(cd "$OUT" && find portable -name '*.zip' -exec sha256sum {} \; | tee SHA256SUMS.txt)
echo "Done. Installer: run build/build.ps1 on Windows (requires Inno Setup 6)."
