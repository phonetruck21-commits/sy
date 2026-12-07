@echo off
chcp 65001 >nul
title PhoneTruck - התקנה
echo.
echo   ======================================
echo    PhoneTruck - התקנה חד-פעמית
echo   ======================================
echo.
echo   זה מתקין לבד את כל מה שצריך. שב בנחת.
echo.

where winget >nul 2>nul
if errorlevel 1 (
  echo   [!] חסר "App Installer" של Windows.
  echo       התקן אותו מחנות Microsoft ^(חפש "App Installer"^) והרץ שוב.
  echo.
  pause
  exit /b 1
)

echo   [1/4] מתקין Node.js...
winget install -e --id OpenJS.NodeJS.LTS --accept-source-agreements --accept-package-agreements

echo   [2/4] מתקין ADB ^(platform-tools^)...
winget install -e --id Google.PlatformTools --accept-source-agreements --accept-package-agreements

echo   [3/4] מתקין nmap ^(סריקת רשת^)...
winget install -e --id Insecure.Nmap --accept-source-agreements --accept-package-agreements

echo   [4/4] מתקין Claude Code...
set "NPMC=%ProgramFiles%\nodejs\npm.cmd"
if not exist "%NPMC%" set "NPMC=npm"
call "%NPMC%" install -g @anthropic-ai/claude-code

echo.
echo   ======================================
echo    ההתקנה הסתיימה!
echo   ======================================
echo.
echo   עכשיו: לחיצה כפולה על  field-run
echo   בפעם הראשונה יבקש התחברות - מתחברים עם חשבון Claude שלך.
echo.
pause
