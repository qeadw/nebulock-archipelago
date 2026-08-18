@echo off
REM install.bat -- put BepInEx and the Archipelago plugin into Nebulock.
REM
REM Everything this writes lives inside the Nebulock folder. To uninstall
REM completely, delete these and the game is untouched:
REM     BepInEx\   winhttp.dll   doorstop_config.ini   .doorstop_version
REM     changelog.txt (BepInEx's, if present)

setlocal
set GAME=D:\SteamLibrary\steamapps\common\Nebulock
set HERE=%~dp0

if not exist "%GAME%\Nebulock.exe" (
    echo ERROR: Nebulock not found at %GAME%
    echo Edit GAME= at the top of this script.
    exit /b 1
)
if not exist "%HERE%plugin\build\NebulockAP.dll" (
    echo ERROR: plugin not built. Run plugin\build.bat first.
    exit /b 1
)

echo Installing BepInEx into %GAME% ...
powershell -NoProfile -Command ^
  "Expand-Archive -Path '%HERE%plugin\lib\bepinex.zip' -DestinationPath '%GAME%' -Force"
if errorlevel 1 (
    echo ERROR: failed to extract BepInEx
    exit /b 1
)

if not exist "%GAME%\BepInEx\plugins" mkdir "%GAME%\BepInEx\plugins"
copy /Y "%HERE%plugin\build\NebulockAP.dll" "%GAME%\BepInEx\plugins\" >nul
copy /Y "%HERE%plugin\lib\Archipelago.MultiClient.Net.dll" "%GAME%\BepInEx\plugins\" >nul

echo.
echo Installed:
echo   %GAME%\BepInEx\
echo   %GAME%\BepInEx\plugins\NebulockAP.dll
echo   %GAME%\BepInEx\plugins\Archipelago.MultiClient.Net.dll
echo.
echo Launch Nebulock. A connection panel appears top-left (F5 toggles).
exit /b 0
