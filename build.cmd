@echo off
rem Builds FTFVR.dll into dist\ep1 or dist\ep2\BepInEx\plugins\FTFVR\
rem Usage:  build.cmd ["path\to\Fears to Fathom - Episode N"] [install]   (default: Episode 1)
rem Needs: the game with BepInEx 5 installed (reference assemblies) and the .NET Framework 4 compiler (part of Windows).
setlocal

set "GAME=%~1"
if "%GAME%"=="" set "GAME=D:\SteamLibrary\steamapps\common\Fears to Fathom - Episode 1"
set "M="
for /d %%D in ("%GAME%\*_Data") do set "M=%%D\Managed"
set "B=%GAME%\BepInEx\core"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
rem Unity 2019.3+ (Episode 2): XR SDK (OpenVR XR plugin), legacy input in its own module
set "EXTRA="
set "DEF="
set "TAG=ep1"
if exist "%M%\UnityEngine.SubsystemsModule.dll" (
  set "EXTRA=-r:"%M%\UnityEngine.SubsystemsModule.dll" -r:"%M%\UnityEngine.InputLegacyModule.dll""
  set "DEF=-define:XRSDK"
  set "TAG=ep2"
)
set "OUT=%~dp0dist\%TAG%\BepInEx\plugins\FTFVR"

if not exist "%M%\Assembly-CSharp.dll" (
  echo Game not found: "%GAME%"
  exit /b 1
)
if not exist "%B%\BepInEx.dll" (
  echo BepInEx 5 is not installed in "%GAME%"
  exit /b 1
)
if not exist "%OUT%" mkdir "%OUT%"

"%CSC%" -nologo -target:library -optimize -nostdlib -noconfig -warn:1 %DEF% ^
  -out:"%OUT%\FTFVR.dll" ^
  -r:"%M%\mscorlib.dll" -r:"%M%\System.dll" -r:"%M%\System.Core.dll" -r:"%M%\netstandard.dll" ^
  -r:"%M%\UnityEngine.dll" -r:"%M%\UnityEngine.CoreModule.dll" -r:"%M%\UnityEngine.PhysicsModule.dll" ^
  -r:"%M%\UnityEngine.VRModule.dll" -r:"%M%\UnityEngine.XRModule.dll" ^
  -r:"%M%\UnityEngine.UI.dll" -r:"%M%\UnityEngine.UIModule.dll" -r:"%M%\UnityEngine.TextRenderingModule.dll" ^
  -r:"%M%\Assembly-CSharp.dll" -r:"%M%\Unity.Postprocessing.Runtime.dll" %EXTRA% ^
  -r:"%B%\BepInEx.dll" -r:"%B%\0Harmony.dll" -r:"%B%\Mono.Cecil.dll" ^
  "%~dp0src\FTFVR\*.cs"
if errorlevel 1 exit /b 1
echo Built: %OUT%\FTFVR.dll

if /i "%~2"=="install" (
  if not exist "%GAME%\BepInEx\plugins\FTFVR" mkdir "%GAME%\BepInEx\plugins\FTFVR"
  copy /y "%OUT%\FTFVR.dll" "%GAME%\BepInEx\plugins\FTFVR\" >nul
  echo Installed to %GAME%\BepInEx\plugins\FTFVR
)
endlocal
