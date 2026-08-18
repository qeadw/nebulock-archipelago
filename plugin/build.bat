@echo off
REM build.bat -- compile NebulockAP.dll with the Roslyn compiler that ships in
REM MSBuild Build Tools. No .NET SDK is installed on this machine (dotnet has
REM runtimes only), so csc is invoked directly rather than via a csproj.
REM
REM References come from plugin\lib\:
REM   BepInEx.dll, 0Harmony.dll        -- mod loader + patching
REM   Archipelago.MultiClient.Net.dll  -- AP protocol
REM   Assembly-CSharp.dll              -- the game itself
REM   UnityEngine*.dll, netstandard    -- engine + BCL (taken from the game)

setlocal
set HERE=%~dp0
set LIB=%HERE%lib
set CSC="C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe"

if not exist %CSC% (
    echo ERROR: Roslyn csc.exe not found.
    exit /b 1
)
if not exist "%HERE%build" mkdir "%HERE%build"

%CSC% /nologo /target:library /optimize+ /unsafe- /langversion:latest ^
  /out:"%HERE%build\NebulockAP.dll" ^
  /nostdlib+ ^
  /reference:"%LIB%\mscorlib.dll" ^
  /reference:"%LIB%\netstandard.dll" ^
  /reference:"%LIB%\BepInEx.dll" ^
  /reference:"%LIB%\0Harmony.dll" ^
  /reference:"%LIB%\Archipelago.MultiClient.Net.dll" ^
  /reference:"%LIB%\Newtonsoft.Json.dll" ^
  /reference:"%LIB%\Assembly-CSharp.dll" ^
  /reference:"%LIB%\UnityEngine.dll" ^
  /reference:"%LIB%\UnityEngine.CoreModule.dll" ^
  /reference:"%LIB%\UnityEngine.IMGUIModule.dll" ^
  /reference:"%LIB%\UnityEngine.InputLegacyModule.dll" ^
  "%HERE%NebulockAP.cs"

if errorlevel 1 (
    echo BUILD FAILED
    exit /b 1
)
echo.
echo built: %HERE%build\NebulockAP.dll
exit /b 0
