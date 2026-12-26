@echo off
setlocal
REM Copy ClassroomWallpaperReset.exe and optionally a wallpaper image
REM (wallpaper.jpg, wallpaper.jpeg, wallpaper.png, or wallpaper.bmp) into the same folder.
REM Right-click this script and choose "Run as administrator" on each classroom PC.
REM Optional: Set LOCK_SETTINGS=1 below (or pass --lock) to lock Windows Settings on install.

set LOCK_SETTINGS=0
set STYLE=Fill
set EXTRA_ARGS=

:parse_args
if "%~1"=="" goto after_args
if /i "%~1"=="--lock" (
    set LOCK_SETTINGS=1
) else if /i "%~1"=="--unlock" (
    set LOCK_SETTINGS=0
) else if /i "%~1"=="--lock-screen" (
    set EXTRA_ARGS=%EXTRA_ARGS% --lock-screen
) else if /i "%~1"=="--enforce-policy" (
    set EXTRA_ARGS=%EXTRA_ARGS% --enforce-policy
) else if /i "%~1"=="--task-scheduler" (
    set EXTRA_ARGS=%EXTRA_ARGS% --task-scheduler
) else (
    echo Unknown option: %~1
    echo Usage: deploy_classroom.bat [--lock^|--unlock] [--lock-screen] [--enforce-policy] [--task-scheduler]
    exit /b 2
)
shift
goto parse_args
:after_args

net session >nul 2>&1
if errorlevel 1 (
    echo Error: Administrator privileges are required.
    echo Please right-click deploy_classroom.bat and choose "Run as administrator".
    pause
    exit /b 1
)

set "EXE=%~dp0ClassroomWallpaperReset.exe"
if not exist "%EXE%" (
    echo Error: ClassroomWallpaperReset.exe not found next to this script!
    pause
    exit /b 1
)

set "IMG_PATH="
for %%E in (jpg jpeg png bmp) do (
    if not defined IMG_PATH (
        if exist "%~dp0wallpaper.%%E" set "IMG_PATH=%~dp0wallpaper.%%E"
    )
)

set "IMG_ARG="
if defined IMG_PATH (
    echo Using wallpaper image: "%IMG_PATH%"
    set IMG_ARG=--image "%IMG_PATH%"
) else (
    echo No wallpaper.* file found next to script; using built-in Windows default wallpaper.
)

set "LOCK_ARG=--unlock"
if "%LOCK_SETTINGS%"=="1" set "LOCK_ARG=--lock"

echo Installing Classroom Wallpaper Reset for All Users...
"%EXE%" --install --all-users %IMG_ARG% --style %STYLE% %LOCK_ARG% %EXTRA_ARGS% --silent-success

if errorlevel 1 (
    echo Installation failed (exit code %errorlevel%).
    pause
    exit /b 1
)

echo Done! Default wallpaper will be restored on every startup/logon.
pause
endlocal
