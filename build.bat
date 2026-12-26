@echo off
setlocal
set CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo Error: .NET Framework 4.x csc.exe was not found.
    exit /b 1
)

if not exist "%~dp0dist" mkdir "%~dp0dist"

set MANIFEST_OPT=
set MANIFEST_RES=
if exist "%~dp0src\app.manifest" (
    set MANIFEST_OPT=/win32manifest:"%~dp0src\app.manifest"
    set MANIFEST_RES=/resource:"%~dp0src\app.manifest",ClassroomWallpaperReset.Source.app.manifest
)

set ICON_OPT=
set ICON_RES=
if exist "%~dp0src\app.ico" (
    set ICON_OPT=/win32icon:"%~dp0src\app.ico"
    set ICON_RES=/resource:"%~dp0src\app.ico",ClassroomWallpaperReset.Source.app.ico
)

"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ ^
    %MANIFEST_OPT% ^
    %ICON_OPT% ^
    /out:"%~dp0dist\ClassroomWallpaperReset.exe" ^
    /reference:System.dll ^
    /reference:System.Drawing.dll ^
    /reference:System.Windows.Forms.dll ^
    /resource:"%~dp0src\Program.cs",ClassroomWallpaperReset.Source.Program.cs ^
    %MANIFEST_RES% ^
    %ICON_RES% ^
    "%~dp0src\Program.cs"

if errorlevel 1 (
    echo Build failed.
    exit /b 1
)

echo Build succeeded: %~dp0dist\ClassroomWallpaperReset.exe
endlocal
