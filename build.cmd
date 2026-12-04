@echo off
setlocal
pushd "%~dp0"
set "vswhere=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%vswhere%" goto :missing
for /f "usebackq tokens=*" %%i in (`"%vswhere%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "vsroot=%%i"
if not defined vsroot goto :missing
set "PATH=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer;%PATH%"
call "%vsroot%\VC\Auxiliary\Build\vcvars64.bat" >nul
if errorlevel 1 exit /b 1
if not exist build mkdir build
if not exist dist mkdir dist
cl /nologo /W4 /WX /EHsc /std:c++17 /O2 /MT /LD native\Video.cpp /Fo:build\Video.obj /link /out:dist\ScreenGrab.Video.dll /implib:build\Video.lib mfplat.lib mfreadwrite.lib mfuuid.lib ole32.lib
if errorlevel 1 exit /b 1
set "fw=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "refs=/r:%fw%\WPF\PresentationCore.dll /r:%fw%\WPF\PresentationFramework.dll /r:%fw%\WPF\WindowsBase.dll /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll"
"%fw%\csc.exe" /nologo /warnaserror+ /optimize+ /codepage:65001 /target:winexe /platform:x64 /win32manifest:src\app.manifest /win32icon:src\ScreenGrab.ico /out:dist\ScreenGrab.exe %refs% /resource:src\Theme.xaml,Theme.xaml /resource:src\ScreenGrab.ico,ScreenGrab.ico src\*.cs
if errorlevel 1 exit /b 1
if /i "%~1"=="test" (
  cl /nologo /W4 /WX /EHsc /std:c++17 /O2 /MT tests\Probe.cpp /Fo:build\Probe.obj /link /out:build\Probe.exe mfplat.lib mfreadwrite.lib mfuuid.lib ole32.lib
  if errorlevel 1 exit /b 1
  "%fw%\csc.exe" /nologo /warnaserror+ /codepage:65001 /target:exe /platform:x64 /main:ScreenGrab.Checks /win32manifest:src\app.manifest /out:build\Checks.exe %refs% /resource:src\Theme.xaml,Theme.xaml /resource:src\ScreenGrab.ico,ScreenGrab.ico src\*.cs tests\Checks.cs
  if errorlevel 1 exit /b 1
  copy /y dist\ScreenGrab.Video.dll build\ScreenGrab.Video.dll >nul
  build\Checks.exe
  if errorlevel 1 exit /b 1
)
echo Built dist\ScreenGrab.exe
popd
exit /b 0
:missing
echo Building requires Visual Studio C++ x64 build tools and the Windows SDK.
exit /b 1
