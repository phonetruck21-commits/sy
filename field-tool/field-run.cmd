@echo off
chcp 65001 >nul
cd /d "%~dp0"
echo.
echo   ====================================
echo    PhoneTruck - הרצת שטח
echo   ====================================
echo.
echo   מוודא ש-Claude Code מותקן...
where claude >nul 2>nul
if errorlevel 1 (
  echo.
  echo   [!] Claude Code לא מותקן על המחשב.
  echo       פתח את README.md בתיקייה הזו - יש שם התקנה חד-פעמית.
  echo.
  pause
  exit /b 1
)
echo   מתחבר... Claude Code ייפתח ויתחיל את הסבב.
echo   לאחר שייפתח, אפשר גם פשוט להקליד:  /field
echo.
claude "התחל הרצת שטח עכשיו לפי ההוראות ב-CLAUDE.md ובפקודה field"
