@echo off
setlocal
rem Removes the installed ScreenGrab app, shortcut and startup entry.
rem Captures in %LOCALAPPDATA%\ScreenGrab are kept.
set "dest=%LOCALAPPDATA%\Programs\ScreenGrab"
taskkill /im ScreenGrab.exe /f >nul 2>&1
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v ScreenGrab /f >nul 2>&1
powershell -NoProfile -Command "Remove-Item -LiteralPath ([Environment]::GetFolderPath('Programs')+'\ScreenGrab.lnk') -ErrorAction SilentlyContinue"
if exist "%dest%" rmdir /s /q "%dest%"
echo ScreenGrab was uninstalled. Your captures remain in %LOCALAPPDATA%\ScreenGrab.
exit /b 0
