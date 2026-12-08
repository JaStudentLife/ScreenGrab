@echo off
setlocal
rem Installs ScreenGrab for the current user, adds a Start Menu shortcut,
rem starts it with Windows (in the notification area), and launches it.
set "src=%~dp0dist"
if not exist "%src%\ScreenGrab.exe" set "src=%~dp0"
if not exist "%src%\ScreenGrab.exe" ( echo ScreenGrab.exe not found. Run build.cmd first. & exit /b 1 )
if not exist "%src%\ScreenGrab.Video.dll" ( echo ScreenGrab.Video.dll not found next to ScreenGrab.exe. & exit /b 1 )
set "dest=%LOCALAPPDATA%\Programs\ScreenGrab"
taskkill /im ScreenGrab.exe /f >nul 2>&1
if not exist "%dest%" mkdir "%dest%"
copy /y "%src%\ScreenGrab.exe" "%dest%\" >nul || ( echo Could not copy ScreenGrab.exe. & exit /b 1 )
copy /y "%src%\ScreenGrab.Video.dll" "%dest%\" >nul || ( echo Could not copy ScreenGrab.Video.dll. & exit /b 1 )
powershell -NoProfile -ExecutionPolicy Bypass -Command "$s=(New-Object -ComObject WScript.Shell).CreateShortcut([Environment]::GetFolderPath('Programs')+'\ScreenGrab.lnk'); $s.TargetPath='%dest%\ScreenGrab.exe'; $s.WorkingDirectory='%dest%'; $s.Description='Screenshots and screen recording'; $s.Save()"
reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v ScreenGrab /t REG_SZ /d "\"%dest%\ScreenGrab.exe\" --background" /f >nul
start "" "%dest%\ScreenGrab.exe"
echo Installed to %dest%
echo ScreenGrab will start with Windows. Turn this off from the tray menu ("Start with Windows").
exit /b 0
