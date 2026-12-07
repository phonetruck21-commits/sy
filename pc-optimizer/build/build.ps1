<#
  Builds, tests and packages S.Y PC OPTIMIZER AI on Windows.
    .\build\build.ps1                 # build + tests + publish (x64, ARM64) + portable zips + installer
    .\build\build.ps1 -SkipInstaller  # without Inno Setup
    .\build\build.ps1 -Smoke          # also runs a READ-ONLY CLI scan and the UI smoke test (renders every page to PNG)
  Requirements: .NET SDK 10 (LTS). Optional: Inno Setup 6 (ISCC.exe) for the installer, signtool for code signing.
  The smoke test never applies fixes: it runs a Quick scan (read-only) with an isolated temp data folder.
#>
param(
  [string]$Configuration = "Release",
  [string[]]$Runtimes = @("win-x64", "win-arm64"),
  [switch]$SkipInstaller,
  [switch]$Smoke,
  [string]$SignCertThumbprint = ""
)
$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
$Out = Join-Path $Root "artifacts"
[xml]$props = Get-Content (Join-Path $Root "Directory.Build.props")
$Version = $props.Project.PropertyGroup.Version

function Step($t) { Write-Host "`n== $t ==" -ForegroundColor Yellow }
function Run($exe, [string[]]$a) { & $exe @a; if ($LASTEXITCODE -ne 0) { throw "$exe $($a -join ' ') failed ($LASTEXITCODE)" } }

Step "build"
Run dotnet @("build", "$Root\SYOptimizer.slnx", "-c", $Configuration)
Step "unit tests"
Run dotnet @("test", "$Root\tests\SY.Optimizer.Tests", "-c", $Configuration, "--no-build", "--logger", "trx;LogFileName=tests.trx", "--results-directory", "$Out\test-results")

foreach ($rid in $Runtimes) {
  Step "publish $rid"
  $stage = Join-Path $Out "publish\$rid"
  if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
  foreach ($p in @("SY.Optimizer.App", "SY.Optimizer.Cli")) {
    Run dotnet @("publish", "$Root\src\$p\$p.csproj", "-c", $Configuration, "-r", $rid, "--self-contained", "true",
      "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true", "-p:EnableCompressionInSingleFile=true", "-p:DebugType=embedded", "-o", $stage)
  }
  Copy-Item "$Root\docs\he\user-guide.md", "$Root\docs\privacy-policy.md", "$Root\docs\limitations.md", "$Root\THIRD-PARTY-NOTICES.md" $stage
  if ($SignCertThumbprint) {
    Step "sign $rid"
    Run signtool @("sign", "/sha1", $SignCertThumbprint, "/fd", "SHA256", "/tr", "http://timestamp.digicert.com", "/td", "SHA256", "$stage\SYOptimizer.exe", "$stage\SYOptimizerCli.exe")
  }

  Step "portable zip $rid"
  $portName = "SYOptimizer-$Version-$rid-portable"
  $port = Join-Path $Out "portable\$portName"
  if (Test-Path $port) { Remove-Item $port -Recurse -Force }
  New-Item -ItemType Directory $port | Out-Null
  Copy-Item "$stage\*" $port -Recurse
  Set-Content "$port\portable.txt" "Portable mode: history, settings and reports are stored next to the EXE in SYOptimizerData." -Encoding UTF8
  Compress-Archive -Path $port -DestinationPath "$Out\portable\$portName.zip" -Force

  if (-not $SkipInstaller) {
    Step "installer $rid"
    $iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) { $iscc = (Get-Command iscc -ErrorAction SilentlyContinue).Source }
    if (-not $iscc) { Write-Warning "Inno Setup 6 not found – installer skipped (choco install innosetup)." }
    else {
      $arch = if ($rid -eq "win-arm64") { "arm64" } else { "x64compatible" }
      Run $iscc @("/DAppVersion=$Version", "/DSourceDir=$stage", "/DOutputDir=$Out\installer", "/DArch=$arch", "/DRid=$rid", "$Root\installer\SYOptimizer.iss")
    }
  }
}

if ($Smoke) {
  $native = if ($env:PROCESSOR_ARCHITECTURE -eq "ARM64") { "win-arm64" } else { "win-x64" }
  $stage = Join-Path $Out "publish\$native"
  $smokeDir = Join-Path $Out "smoke"
  New-Item -ItemType Directory $smokeDir -Force | Out-Null
  Step "CLI read-only scan ($native)"
  & "$stage\SYOptimizerCli.exe" scan --mode quick --no-save --out "$smokeDir\cli" --format html,pdf,json,csv --lang he
  # Exit 0 = OK, 1 = critical findings exist (still a successful scan). Anything else is a failure.
  if ($LASTEXITCODE -gt 1) { throw "CLI scan failed ($LASTEXITCODE)" }
  $global:LASTEXITCODE = 0
  Step "UI smoke test ($native)"
  $p = Start-Process "$stage\SYOptimizer.exe" -ArgumentList @("--ui-smoke", "`"$smokeDir\ui`"", "--with-scan") -PassThru -Wait
  # Print results into the CI log so they can be reviewed without downloading artifacts.
  Write-Host "UI smoke result: $(Get-Content "$smokeDir\ui\result.txt" -ErrorAction SilentlyContinue) (exit $($p.ExitCode))"
  Get-Content "$smokeDir\ui\scan-summary.txt" -ErrorAction SilentlyContinue
  Write-Host "Screenshots: $((Get-ChildItem "$smokeDir\ui\*.png" -ErrorAction SilentlyContinue).Count)"
  Get-ChildItem "$smokeDir\ui\*.png" -ErrorAction SilentlyContinue | ForEach-Object { "{0,10:N0}  {1}" -f $_.Length, $_.Name }
  Get-ChildItem "$smokeDir\cli" | ForEach-Object { "{0,10:N0}  {1}" -f $_.Length, $_.Name }
  Get-Content "$smokeDir\ui\errors.txt" -ErrorAction SilentlyContinue
  $log = Get-ChildItem "$env:TEMP\SYOptimizerSmoke-*\Logs\*.log" -ErrorAction SilentlyContinue | Select-Object -First 1
  if ($log) { Write-Host "--- app log ---"; Get-Content $log.FullName | Select-Object -Last 80 }
  if ($p.ExitCode -ne 0) { throw "UI smoke test failed ($($p.ExitCode))" }
  Write-Host "Smoke screenshots: $smokeDir\ui"
}

Step "SHA-256"
@(Get-ChildItem "$Out\portable\*.zip") + @(Get-ChildItem "$Out\installer\*.exe" -ErrorAction SilentlyContinue) |
  ForEach-Object { "{0}  {1}" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower(), $_.Name } | Tee-Object "$Out\SHA256SUMS.txt"
exit 0
