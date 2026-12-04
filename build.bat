@echo off
setlocal
set CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo Error: .NET Framework 4.x csc.exe was not found.
    exit /b 1
)

if not exist "%~dp0dist" mkdir "%~dp0dist"

"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ ^
    /out:"%~dp0dist\ClassroomWallpaperReset.exe" ^
    /reference:System.dll ^
    /reference:System.Drawing.dll ^
    /reference:System.Windows.Forms.dll ^
    /resource:"%~dp0src\Program.cs",ClassroomWallpaperReset.Source.Program.cs ^
    "%~dp0src\Program.cs"

if errorlevel 1 (
    echo Build failed.
    exit /b 1
)

echo Build succeeded: %~dp0dist\ClassroomWallpaperReset.exe
endlocal
