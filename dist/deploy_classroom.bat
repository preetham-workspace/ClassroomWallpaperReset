@echo off
setlocal
REM Copy ClassroomWallpaperReset.exe and optionally a wallpaper.jpg into the same folder as this script.
REM Right-click this script and choose "Run as administrator" on each classroom PC.

set EXE=%~dp0ClassroomWallpaperReset.exe
if not exist "%EXE%" (
    echo ClassroomWallpaperReset.exe not found next to this script!
    pause
    exit /b 1
)

set IMG_ARG=
if exist "%~dp0wallpaper.jpg" set IMG_ARG=--image "%~dp0wallpaper.jpg"
if exist "%~dp0wallpaper.png" set IMG_ARG=--image "%~dp0wallpaper.png"

echo Installing Classroom Wallpaper Reset for All Users...
"%EXE%" --install --all-users %IMG_ARG% --style Fill --silent-success

if errorlevel 1 (
    echo Installation failed. Try right-clicking this script and selecting "Run as administrator".
    pause
    exit /b 1
)

echo Done! Default wallpaper will be restored on every startup/logon.
pause
endlocal
